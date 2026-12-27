using System;
using System.Collections.Generic;
using System.Diagnostics;
using Game;
using Game.Common;
using Game.Prefabs;
using Game.SceneFlow;
using Colossal.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using GTransform = Game.Objects.Transform;
using UObject = UnityEngine.Object;

namespace FraggnAUT.Torches
{
    public sealed partial class FlameRenderSystem : GameSystemBase
    {
        const int Limit = 1024, DetailLimit = 256;
        const float MaxDistance = 75f, FadeStart = 55f, SearchRadius = 85f, ScanPeriod = .5f, UpdatePeriod = 1f / 15f;
        readonly Nearest<Candidate> candidates = new Nearest<Candidate>(Limit);
        readonly List<Candidate> selected = new List<Candidate>(Limit);
        const int VertexBudget = DetailLimit * 72 + (Limit - DetailLimit) * 16;
        readonly List<Vector3> verts = new List<Vector3>(VertexBudget), normals = new List<Vector3>(VertexBudget);
        readonly List<Vector2> uvs = new List<Vector2>(VertexBudget);
        readonly List<int> tris = new List<int>(VertexBudget * 3);
        internal readonly LightColors<Entity> Colors = new LightColors<Entity>(Limit);
        internal TorchPrefabs Torches { get; private set; }

        internal bool IsOwnColorTorch(Entity e)
        {
            if (e == Entity.Null || !Torches.Ready || !EntityManager.Exists(e) || !EntityManager.HasComponent<PrefabRef>(e))
                return false;
            Entity id = EntityManager.GetComponentData<PrefabRef>(e).m_Prefab;
            return id != Entity.Null && Torches.Kind(id) >= 0;
        }

        Game.Effects.EffectFlagSystem modeFlags;
        bool lastNight;
        internal int GetMode(Entity e) => EntityManager.HasComponent<TorchModeData>(e)
            ? EntityManager.GetComponentData<TorchModeData>(e).Value : 0;
        internal int GetColorSetting(Entity e) => EntityManager.HasComponent<TorchColorData>(e)
            ? EntityManager.GetComponentData<TorchColorData>(e).Value : 0;
        internal void InvalidateModes() => nextScan = nextBuild = 0;

        const uint Warm = FlamePalette.Warm;
        static uint Encode(Color c)
        {
            if (float.IsNaN(c.r) || float.IsNaN(c.g) || float.IsNaN(c.b) || float.IsInfinity(c.r) || float.IsInfinity(c.g) || float.IsInfinity(c.b))
                return Warm;
            return ((uint)Mathf.RoundToInt(Mathf.Clamp01(c.r) * 255) << 16) | ((uint)Mathf.RoundToInt(Mathf.Clamp01(c.g) * 255) << 8) | (uint)Mathf.RoundToInt(Mathf.Clamp01(c.b) * 255);
        }

        uint ReadColor(Entity e, int kind)
        {
            if (EntityManager.HasComponent<TorchColorData>(e))
            {
                var setting = EntityManager.GetComponentData<TorchColorData>(e);
                if (setting.Value != 0) return setting.Rgb;
            }
            // Default follows the original material, including optional Recolor changes.
            if (kind < 0 || !EntityManager.HasBuffer<Game.Rendering.MeshColor>(e))
                return Warm;
            var colors = EntityManager.GetBuffer<Game.Rendering.MeshColor>(e, true);
            return colors.Length == 0 ? Warm : Encode(colors[0].m_ColorSet.m_Channel2);
        }

        PrefabSystem prefabs;
        Game.Objects.SearchSystem search;
        Material material;
        Mesh mesh;
        GameObject visual;
        MeshRenderer renderer;
        bool initialized, attempted, inCity, renderEnabled = true, failed;
        float nextScan, nextBuild, nextResolve;
        bool warned;
        Vector3 lastCamera;
        public int VisibleCount { get; private set; }
        public int DetailedCount { get; private set; }
        public int SimplifiedCount => VisibleCount - DetailedCount;
        public int LocalCandidates { get; private set; }
        public int SearchOverflow { get; private set; }
        public double ScanMilliseconds { get; private set; }
        public double BuildMilliseconds { get; private set; }
        public long ScanCount { get; private set; }
        public long BuildCount { get; private set; }
        public double ScanTotalMilliseconds { get; private set; }
        public double BuildTotalMilliseconds { get; private set; }
        public int OwnPrefabCount { get; private set; }
        public bool RenderingEnabled => renderEnabled;

        // Intended for local benchmark or accessibility tools; off suppresses rendering and search, never changes save or prefabs.
        public void SetRenderingEnabled(bool enabled)
        {
            renderEnabled = enabled;
            nextScan = nextBuild = 0;
            if (!enabled)
            {
                Hide();
                Colors.Clear();
            }
        }

        struct Candidate : IComparable<Candidate>
        {
            public Entity Entity;
            public Vector3 Anchor;
            public int Kind;
            public float Distance;
            public bool Detailed;
            public uint Color;
            public int PaletteSlot;

            public int CompareTo(Candidate other)
            {
                int order = Distance.CompareTo(other.Distance);
                return order != 0 ? order : Entity.Index.CompareTo(other.Entity.Index);
            }
        }

        // Iterate synchronously on the main thread. The search tree can return arbitrarily
        // many hits. Only eligible, visible torches compete for the bounded render slots.
        struct Nearby : INativeQuadTreeIterator<Entity, QuadTreeBoundsXZ>
        {
            public float2 min, max;
            public Camera camera;
            public Vector3 position;
            public TorchPrefabs torches;
            public ComponentLookup<PrefabRef> refs;
            public ComponentLookup<GTransform> transforms;
            public ComponentLookup<Deleted> deleted;
            public ComponentLookup<Game.Tools.Temp> temporary;
            public ComponentLookup<TorchModeData> modes;
            public bool night;
            public Nearest<Candidate> nearest;

            public bool Intersect(QuadTreeBoundsXZ b)
            {
                var v = b.m_Bounds;
                return v.min.x <= max.x && v.max.x >= min.x && v.min.z <= max.y && v.max.z >= min.y;
            }

            public void Iterate(QuadTreeBoundsXZ bounds, Entity e)
            {
                if (!Intersect(bounds) || !refs.TryGetComponent(e, out var reference)) return;
                int kind = torches.Kind(reference.m_Prefab);
                if (kind < 0 || deleted.HasComponent(e) || temporary.HasComponent(e)
                    || !transforms.TryGetComponent(e, out var transform)) return;
                if (modes.TryGetComponent(e, out var mode) && !TorchModeRules.IsLit(mode.Value, night)) return;

                float3 a = transform.m_Position + math.rotate(transform.m_Rotation, TorchPrefabs.Offset(kind));
                Vector3 anchor = new Vector3(a.x, a.y, a.z);
                float distance = (anchor - position).sqrMagnitude;
                if (!(distance < MaxDistance * MaxDistance)) return;
                Vector3 v = camera.WorldToViewportPoint(anchor);
                if (v.z <= 0 || v.x < -.08f || v.x > 1.08f || v.y < -.08f || v.y > 1.08f) return;
                nearest.Add(new Candidate { Entity = e, Anchor = anchor, Kind = kind, Distance = distance });
            }
        }

        protected override void OnCreate()
        {
            base.OnCreate();
            prefabs = World.GetOrCreateSystemManaged<PrefabSystem>();
            search = World.GetOrCreateSystemManaged<Game.Objects.SearchSystem>();
            modeFlags = World.GetOrCreateSystemManaged<Game.Effects.EffectFlagSystem>();
        }

        protected override void OnDestroy()
        {
            ReleaseVisual();
            if (mesh != null)
                UObject.Destroy(mesh);
            if (material != null)
                UObject.Destroy(material);
            if (atlas != null)
                UObject.Destroy(atlas);
            if (uploadTile != null)
                UObject.Destroy(uploadTile);
            base.OnDestroy();
        }

        void ReleaseVisual()
        {
            if (visual != null)
                UObject.Destroy(visual);
            visual = null;
            renderer = null;
        }

        void Hide()
        {
            if (visual != null)
                visual.SetActive(false);
        }

        static double Ms(long begin) => (Stopwatch.GetTimestamp() - begin) * 1000.0 / Stopwatch.Frequency;

        void EnsureVisual()
        {
            if (visual != null)
                return;
            visual = new GameObject("FraggnAUT Torches: shared renderer");
            visual.hideFlags = HideFlags.DontSave;
            visual.SetActive(false);
            visual.AddComponent<MeshFilter>().sharedMesh = mesh;
            renderer = visual.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
        }

        internal static Camera GetCamera()
        {
            var c = Camera.main;
            if (c != null && c.isActiveAndEnabled)
                return c;
            foreach (var a in Camera.allCameras)
                if (a != null && a.isActiveAndEnabled && (a.cullingMask & 1) != 0 && (c == null || a.depth > c.depth))
                    c = a;
            return c;
        }

        ComponentLookup<T> ReadLookup<T>() where T : unmanaged, IComponentData
        {
            EntityManager.CompleteDependencyBeforeRO<T>();
            return GetComponentLookup<T>(true);
        }

        void Scan(Camera camera)
        {
            long start = Stopwatch.GetTimestamp();
            candidates.Clear();
            selected.Clear();
            Vector3 pos = camera.transform.position;
            var tree = search.GetStaticSearchTree(true, out var deps);
            deps.Complete();
            if (tree.IsCreated)
            {
                var it = new Nearby
                {
                    min = new float2(pos.x - SearchRadius, pos.z - SearchRadius),
                    max = new float2(pos.x + SearchRadius, pos.z + SearchRadius),
                    camera = camera,
                    position = pos,
                    torches = Torches,
                    refs = ReadLookup<PrefabRef>(),
                    transforms = ReadLookup<GTransform>(),
                    deleted = ReadLookup<Deleted>(),
                    temporary = ReadLookup<Game.Tools.Temp>(),
                    modes = ReadLookup<TorchModeData>(),
                    night = lastNight,
                    nearest = candidates
                };
                tree.Iterate(ref it);
            }

            candidates.Sort();
            LocalCandidates = candidates.Total;
            int take = candidates.Count;
            SearchOverflow = LocalCandidates - take;

            Colors.BeginScan();
            palette.BeginScan();
            for (int i = 0; i < take; i++)
            {
                var c = candidates[i];
                c.Color = ReadColor(c.Entity, c.Kind);
                Colors.Observe(c.Entity, c.Color);
                palette.Request(c.Color);
                c.Detailed = i < DetailLimit;
                selected.Add(c);
            }
            Colors.EndScan();
            UpdatePalette();

            // Transparent flames are drawn back to front.
            selected.Reverse();
            for (int i = 0; i < take; i++)
            {
                var c = selected[i];
                c.PaletteSlot = palette.Slot(c.Color);
                selected[i] = c;
            }

            VisibleCount = take;
            DetailedCount = Math.Min(take, DetailLimit);
            lastCamera = pos;
            ScanMilliseconds = Ms(start);
            ScanCount++;
            ScanTotalMilliseconds += ScanMilliseconds;
        }

        void Build(Camera camera, float time)
        {
            long start = Stopwatch.GetTimestamp();
            verts.Clear();
            normals.Clear();
            uvs.Clear();
            tris.Clear();
            Vector3 cam = camera.transform.position;
            Vector3 origin = new Vector3(Mathf.Floor(cam.x), Mathf.Floor(cam.y), Mathf.Floor(cam.z));
            int shown = 0;
            foreach (var c in selected)
            {
                if (!EntityManager.Exists(c.Entity) || EntityManager.HasComponent<Deleted>(c.Entity) || EntityManager.HasComponent<Game.Tools.Temp>(c.Entity))
                    continue;
                Vector3 d = cam - c.Anchor;
                float dist = d.magnitude;
                if (dist >= MaxDistance)
                    continue;
                float fade = 1 - Step(FadeStart, MaxDistance, dist);
                d.y = 0;
                if (d.sqrMagnitude < .0001f)
                    continue;
                Vector3 normal = d.normalized, right = Vector3.Cross(Vector3.up, -normal);
                int phase = (int)((uint)c.Entity.Index * 2654435761u % Frames);
                int f = ((int)(time * (selected.Count <= 128 ? 18 : 14)) + phase) % Frames;
                Frame frame = c.Detailed ? frames[f] : lowFrames[f];
                float w = (TorchPrefabs.IsWall(c.Kind) ? .115f : .185f) * fade * (1 + .07f * Mathf.Sin(time * 8.7f + phase));
                float h = (TorchPrefabs.IsWall(c.Kind) ? .19f : .30f) * fade
                    * (1 + .11f * Mathf.Sin(time * 7.3f + phase) + .05f * Mathf.Sin(time * 12.1f + phase));
                Vector3 b = c.Anchor - origin;
                int k = verts.Count;
                Vector2 tile = new Vector2(c.PaletteSlot % PaletteSide, c.PaletteSlot / PaletteSide);
                for (int j = 0; j < frame.V.Length; j++)
                {
                    Vector3 v = frame.V[j];
                    verts.Add(b + right * (v.x * w) + Vector3.up * (v.y * h));
                    normals.Add(normal);
                    uvs.Add((frame.UV[j] + tile) / PaletteSide);
                }

                for (int j = 0; j < frame.T.Length; j++)
                    tris.Add(k + frame.T[j]);
                shown++;
            }

            if (shown == 0)
            {
                Hide();
            }
            else
            {
                EnsureVisual();
                visual.transform.position = origin;
                mesh.Clear(false);
                mesh.SetVertices(verts);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(tris, 0, true);
                visual.SetActive(true);
            }

            BuildMilliseconds = Ms(start);
            BuildCount++;
            BuildTotalMilliseconds += BuildMilliseconds;
        }

        protected override void OnUpdate()
        {
            if (failed)
                return;
            try
            {
                bool active = GameManager.instance.gameMode == GameMode.Game && !GameManager.instance.isGameLoading;
                if (!active)
                {
                    if (inCity)
                    {
                        Hide();
                        selected.Clear();
                        candidates.Clear();
                        Torches = default;
                        Colors.Clear();
                        SearchOverflow = 0;
                        warned = false;
                        OwnPrefabCount = VisibleCount = LocalCandidates = DetailedCount = 0;
                        nextScan = nextBuild = nextResolve = 0;
                    }

                    inCity = false;
                    return;
                }

                inCity = true;
                if (!renderEnabled)
                {
                    Hide();
                    return;
                }

                if (!attempted)
                    Init();
                if (!initialized)
                    return;
                float time = UnityEngine.Time.unscaledTime;
                if (!Torches.Ready && time >= nextResolve)
                {
                    nextResolve = time + 10;
                    Torches = TorchPrefabs.Resolve(prefabs, out int count);
                    if (!Torches.Ready && (count != OwnPrefabCount || !warned))
                    {
                        Mod.Log.Warn("Compatible torch prefabs found: " + count + "/" + TorchPrefabs.Count + ". Flames hidden.");
                        warned = true;
                    }
                    OwnPrefabCount = count;
                }

                if (!Torches.Ready)
                {
                    Hide();
                    return;
                }

                Camera camera = GetCamera();
                if (camera == null)
                {
                    Hide();
                    return;
                }

                bool night = modeFlags.GetData().m_IsNightTime;
                if (night != lastNight)
                {
                    lastNight = night;
                    InvalidateModes();
                }
                if (time >= nextScan || (camera.transform.position - lastCamera).sqrMagnitude > 64)
                {
                    nextScan = time + ScanPeriod;
                    Scan(camera);
                }

                if (time >= nextBuild)
                {
                    nextBuild = time + (selected.Count <= 128 ? 1f / 20f : UpdatePeriod);
                    Build(camera, time);
                }
            }
            catch (Exception e)
            {
                failed = true;
                Hide();
                Colors.Clear();
                Mod.Log.Error("Torch renderer stopped after exception: " + e);
            }
        }
    }
}
