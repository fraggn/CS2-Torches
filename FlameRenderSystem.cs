using System;
using System.Collections.Generic;
using System.Diagnostics;
using Game;
using Game.Common;
using Game.Modding;
using Game.Prefabs;
using Game.SceneFlow;
using Colossal.Collections;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Colossal.Logging;
using GTransform = Game.Objects.Transform;
using UObject = UnityEngine.Object;

namespace FraggnAUT.Torches
{
    public sealed class Mod : IMod
    {
        internal static readonly ILog Log = LogManager.GetLogger("FraggnAUT.Torches").SetShowsErrorsInUI(false);
        public void OnLoad(UpdateSystem u)
        {
            Log.Info("Torches R7 HD: shared flame renderer, native color and per-instance lighting modes");
            u.UpdateAt<FlameRenderSystem>(SystemUpdatePhase.Rendering);
            u.UpdateBefore<NativeLightRefreshSystem, Game.Rendering.EffectTransformSystem>(SystemUpdatePhase.Rendering);
            u.UpdateBefore<TorchModeLightSystem, Game.Effects.LightCullingSystem>(SystemUpdatePhase.Rendering);
            u.UpdateAt<TorchModeUISystem>(SystemUpdatePhase.UIUpdate);
        }

        public void OnDispose()
        {
            Log.Info("Torches R7 disposed");
        }
    }

    public sealed partial class FlameRenderSystem : GameSystemBase
    {
        const int Limit = 1024, DetailLimit = 256, SearchLimit = 1024, Frames = 32, W = 64, H = 112, Gutter = 2, AtlasCols = 8, AtlasRows = 4;
        const float MaxDistance = 75f, FadeStart = 55f, SearchRadius = 85f, ScanPeriod = .5f, UpdatePeriod = 1f / 15f;
        const int AtlasW = AtlasCols * (W + 2 * Gutter), AtlasH = AtlasRows * (H + 2 * Gutter);
        static readonly string[] Names =
        {
            "TorchWood01",
            "TorchBamboo01",
            "TorchWallWood01",
            "TorchWallForged01"
        };
        static readonly string[] Cids =
        {
            "f01d5f953c0641ad7be5a421127911cc",
            "9444df38e98548b3037e112e06c5d421",
            "3e572f84db94388e61f796db26127bb0",
            "316560b2a78e6b8dbd2ddebceda46416"
        };
        static readonly float3[] Offsets =
        {
            new float3(0, 1.97f, 0),
            new float3(0, 1.96f, 0),
            new float3(0, .7735f, .3669f),
            new float3(0, .577f, .214f)
        };
        readonly Entity[] ids = new Entity[4];
        readonly List<Candidate> candidates = new List<Candidate>(SearchLimit);
        readonly List<Candidate> selected = new List<Candidate>(Limit);
        const int VertexBudget = DetailLimit * 72 + (Limit - DetailLimit) * 16;
        readonly List<Vector3> verts = new List<Vector3>(VertexBudget), normals = new List<Vector3>(VertexBudget);
        readonly List<Vector2> uvs = new List<Vector2>(VertexBudget);
        readonly List<int> tris = new List<int>(VertexBudget * 3);
        readonly Frame[] frames = new Frame[Frames];
        readonly Frame[] lowFrames = new Frame[Frames];
        const int PaletteSide = 4, PaletteLimit = 16;
        readonly uint[] palette = new uint[PaletteLimit];
        readonly List<uint> requestedColors = new List<uint>(Limit);
        readonly Dictionary<Entity, uint> previousColors = new Dictionary<Entity, uint>(Limit);
        readonly Dictionary<Entity, uint> scanColors = new Dictionary<Entity, uint>(Limit);
        internal readonly Dictionary<Entity, uint> PendingLightColors = new Dictionary<Entity, uint>(Limit);
        internal bool IsOwnColorTorch(Entity e)
        {
            if (e == Entity.Null || !matchingReady || !EntityManager.Exists(e) || !EntityManager.HasComponent<PrefabRef>(e))
                return false;
            Entity id = EntityManager.GetComponentData<PrefabRef>(e).m_Prefab;
            return id != Entity.Null && Kind(id) >= 0;
        }

        Game.Effects.EffectFlagSystem modeFlags;
        bool lastNight;
        internal int GetMode(Entity e) => EntityManager.HasComponent<TorchModeData>(e)
            ? EntityManager.GetComponentData<TorchModeData>(e).Value : 0;
        internal void InvalidateModes() => nextScan = nextBuild = 0;

        Color32[] originalPixels, scratchPixels;
        static readonly uint Warm = 0xff520f;
        static uint Encode(Color c)
        {
            if (float.IsNaN(c.r) || float.IsNaN(c.g) || float.IsNaN(c.b) || float.IsInfinity(c.r) || float.IsInfinity(c.g) || float.IsInfinity(c.b))
                return Warm;
            return ((uint)Mathf.RoundToInt(Mathf.Clamp01(c.r) * 255) << 16) | ((uint)Mathf.RoundToInt(Mathf.Clamp01(c.g) * 255) << 8) | (uint)Mathf.RoundToInt(Mathf.Clamp01(c.b) * 255);
        }

        static bool NearWarm(uint c) => Mathf.Abs((int)(c >> 16) - 255) <= 2 && Mathf.Abs((int)((c >> 8) & 255) - 82) <= 2 && Mathf.Abs((int)(c & 255) - 15) <= 2;
        public int PaletteColors { get; private set; }
        public int PaletteUpdates { get; private set; }

        uint ReadColor(Entity e, int kind)
        {
            // Read the same rendered color buffer used by the game and Recolor.
            if (kind < 0 || !EntityManager.HasBuffer<Game.Rendering.MeshColor>(e))
                return Warm;
            var colors = EntityManager.GetBuffer<Game.Rendering.MeshColor>(e, true);
            return colors.Length == 0 ? Warm : Encode(colors[0].m_ColorSet.m_Channel2);
        }

        static int Delta(uint a, uint b)
        {
            int r = (int)(a >> 16) - (int)(b >> 16), g = (int)((a >> 8) & 255) - (int)((b >> 8) & 255), v = (int)(a & 255) - (int)(b & 255);
            return r * r + g * g + v * v;
        }

        void UpdatePalette(int take)
        {
            requestedColors.Clear();
            for (int i = 0; i < take; i++)
            {
                uint c = candidates[i].Color;
                if (!NearWarm(c) && !requestedColors.Contains(c))
                    requestedColors.Add(c);
            }

            requestedColors.Sort();
            int count = Math.Min(PaletteLimit - 1, requestedColors.Count);
            PaletteColors = count;
            bool changed = false;
            for (int i = 1; i <= count; i++)
            {
                uint c = requestedColors[i - 1];
                if (palette[i] == c)
                    continue;
                palette[i] = c;
                float r = (c >> 16) / 255f, g = ((c >> 8) & 255) / 255f, b = (c & 255) / 255f;
                for (int j = 0; j < originalPixels.Length; j++)
                {
                    var src = originalPixels[j];
                    float core = Mathf.Clamp01((src.g / 255f - .19f) / .75f) * .38f;
                    scratchPixels[j] = new Color(Mathf.Lerp(r, 1, core), Mathf.Lerp(g, 1, core), Mathf.Lerp(b, 1, core), src.a / 255f);
                }

                atlas.SetPixels32((i % PaletteSide) * AtlasW, (i / PaletteSide) * AtlasH, AtlasW, AtlasH, scratchPixels);
                changed = true;
            }

            if (changed)
            {
                atlas.Apply(false, false);
                PaletteUpdates++;
                Mod.Log.Info("Torch color palette updated: slots=" + count + " colors=" + requestedColors.Count);
            }
        }

        int Slot(uint c)
        {
            if (NearWarm(c) || PaletteColors == 0)
                return 0;
            int best = 0, d = Delta(c, Warm);
            for (int i = 1; i <= PaletteColors; i++)
            {
                int x = Delta(c, palette[i]);
                if (x < d)
                {
                    best = i;
                    d = x;
                }

                if (d == 0)
                    break;
            }

            return best;
        }

        PrefabSystem prefabs;
        Game.Objects.SearchSystem search;
        Material material;
        Mesh mesh;
        Texture2D atlas;
        GameObject visual;
        MeshRenderer renderer;
        NativeList<Entity> hitBuffer;
        bool initialized, attempted, matchingReady, inCity, renderEnabled = true, failed;
        float nextScan, nextBuild, nextResolve;
        int lastLogged = -1;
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
                if (visual != null)
                    visual.SetActive(false);
            }
        }

        struct Candidate
        {
            public Entity Entity;
            public Vector3 Anchor;
            public int Kind;
            public float Distance;
            public bool Detailed;
            public uint Color;
            public int PaletteSlot;
        }

        sealed class Frame
        {
            public Vector3[] V;
            public Vector2[] UV;
            public int[] T;
        }

        struct Nearby : INativeQuadTreeIterator<Entity, QuadTreeBoundsXZ>
        {
            public float2 min, max;
            public NativeList<Entity> hits;
            public ComponentLookup<PrefabRef> refs;
            public Entity id0, id1, id2, id3;
            public int overflow;
            public bool Intersect(QuadTreeBoundsXZ b)
            {
                var v = b.m_Bounds;
                return v.min.x <= max.x && v.max.x >= min.x && v.min.z <= max.y && v.max.z >= min.y;
            }

            public void Iterate(QuadTreeBoundsXZ b, Entity e)
            {
                if (!Intersect(b) || !refs.HasComponent(e))
                    return;
                var p = refs[e].m_Prefab;
                if (p == Entity.Null || (p != id0 && p != id1 && p != id2 && p != id3))
                    return;
                if (hits.Length < SearchLimit)
                    hits.AddNoResize(e);
                else
                    overflow++;
            }
        }

        protected override void OnCreate()
        {
            base.OnCreate();
            prefabs = World.GetOrCreateSystemManaged<PrefabSystem>();
            search = World.GetOrCreateSystemManaged<Game.Objects.SearchSystem>();
            modeFlags = World.GetOrCreateSystemManaged<Game.Effects.EffectFlagSystem>();
            hitBuffer = new NativeList<Entity>(SearchLimit, Allocator.Persistent);
        }

        protected override void OnDestroy()
        {
            ReleaseVisual();
            if (hitBuffer.IsCreated)
                hitBuffer.Dispose();
            if (mesh != null)
                UObject.Destroy(mesh);
            if (material != null)
                UObject.Destroy(material);
            if (atlas != null)
                UObject.Destroy(atlas);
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
        static float Step(float lo, float hi, float x)
        {
            float u = Mathf.Clamp01((x - lo) / (hi - lo));
            return u * u * (3 - 2 * u);
        }

        void Init()
        {
            attempted = true;
            var shader = Shader.Find("HDRP/Unlit");
            if (shader == null || !shader.isSupported)
                throw new InvalidOperationException("HDRP/Unlit unavailable");
            material = new Material(shader)
            {
                name = "FraggnAUT torch shared flame",
                renderQueue = (int)RenderQueue.Transparent
            };
            HDMaterial.SetSurfaceType(material, true);
            material.SetFloat("_BlendMode", 0);
            material.SetColor("_UnlitColor", new Color(2.4f, 2.4f, 2.4f, 1));
            if (material.HasProperty("_AlphaCutoffEnable"))
                material.SetFloat("_AlphaCutoffEnable", 0);
            if (material.HasProperty("_DoubleSidedEnable"))
                material.SetFloat("_DoubleSidedEnable", 1);
            if (material.HasProperty("_ZWrite"))
                material.SetFloat("_ZWrite", 0);
            HDMaterial.ValidateMaterial(material);
            atlas = new Texture2D(AtlasW * PaletteSide, AtlasH * PaletteSide, TextureFormat.RGBA32, false, false)
            {
                name = "Torches 32-frame atlas",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[AtlasW * AtlasH];
            for (int i = 0; i < Frames; i++)
            {
                frames[i] = MakeFrame(i, pixels);
                lowFrames[i] = MakeLowFrame(frames[i]);
            }

            originalPixels = pixels;
            scratchPixels = new Color32[pixels.Length];
            for (int i = 1; i < PaletteLimit; i++)
                palette[i] = uint.MaxValue;
            palette[0] = Warm;
            atlas.SetPixels32(0, 0, AtlasW, AtlasH, pixels);
            atlas.Apply(false, false);
            material.SetTexture("_UnlitColorMap", atlas);
            mesh = new Mesh
            {
                name = "FraggnAUT batched torch flames"
            };
            mesh.MarkDynamic();
            initialized = true;
            Mod.Log.Info("Atlas and 32 nonempty silhouettes created; one mesh and material, max=" + Limit + " detailed=" + DetailLimit);
        }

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

        Frame MakeFrame(int n, Color32[] atlasPixels)
        {
            var a = new Color32[W * H];
            float ph = n * 2 * Mathf.PI / Frames;
            int ox = (n % AtlasCols) * (W + 2 * Gutter) + Gutter, oy = (n / AtlasCols) * (H + 2 * Gutter) + Gutter;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float v = (y + .5f) / H, u = 2 * (x + .5f) / W - 1, center = (.105f * Mathf.Sin(ph + v * 5) + .055f * Mathf.Sin(2 * ph - v * 9)) * v * v, height = .83f + .09f * Mathf.Sin(ph) + .025f * Mathf.Sin(3 * ph), q = v / height, envelope = .72f * Mathf.Pow(Mathf.Max(0, 1 - q), .8f) * Step(0, 1, q * 8), wobble = 1 + .13f * Mathf.Sin(2 * ph + q * 12) + .07f * Mathf.Sin(3 * ph - q * 19), z = Mathf.Abs(u - center) / Mathf.Max(.001f, envelope * wobble), alpha = (1 - Step(.58f, 1, z)) * Step(0, 1, v * 18) * (1 - Step(.94f, 1, q)), core = (1 - Step(.05f, .77f, z)) * Mathf.Clamp01(1 - q * .90f);
                    // Subtle internal filaments, without additional silhouette vertices.
                    float detail = .045f * Mathf.Sin(u * 19f + q * 14f - ph * 2f) * Mathf.Sin(q * 24f + ph);
                    core = Mathf.Clamp01(core + detail * Mathf.Sin(Mathf.PI * Mathf.Clamp01(q)));
                    Color c = Color.Lerp(new Color(1f, .19f, .018f, 1), new Color(1f, .94f, .60f, 1), core);
                    a[y * W + x] = new Color(c.r, c.g, c.b, alpha);
                    atlasPixels[(oy + y) * AtlasW + ox + x] = a[y * W + x];
                }

            var vtx = new List<Vector3>(72);
            var uv = new List<Vector2>(72);
            var indices = new List<int>(216);
            for (int row = 0; row < 36; row++)
            {
                int y = Mathf.RoundToInt(row * (H - 1) / 35f);
                int lo = W, hi = -1;
                for (int x = 0; x < W; x++)
                {
                    if (a[y * W + x].a >= 36)
                    {
                        lo = Math.Min(lo, x);
                        hi = Math.Max(hi, x);
                    }
                }

                if (hi < lo)
                    continue;
                float v = (y + .5f) / H, l = (lo + .5f) / W, r = (hi + .5f) / W;
                if (r - l < .012f)
                {
                    l -= .006f;
                    r += .006f;
                }

                int k = vtx.Count;
                vtx.Add(new Vector3(l - .5f, v, 0));
                vtx.Add(new Vector3(r - .5f, v, 0));
                uv.Add(new Vector2((ox + l * W) / AtlasW, (oy + v * H) / AtlasH));
                uv.Add(new Vector2((ox + r * W) / AtlasW, (oy + v * H) / AtlasH));
                if (k > 0)
                    indices.AddRange(new[] { k - 2, k, k - 1, k - 1, k, k + 1 });
            }

            if (vtx.Count < 6 || indices.Count < 6 || vtx.Count > 72)
                throw new InvalidOperationException("Empty flame frame " + n);
            return new Frame
            {
                V = vtx.ToArray(),
                UV = uv.ToArray(),
                T = indices.ToArray()
            };
        }

        // Preserve the contour using six cross-sections; sample original atlas UVs. Maximum twelve vertices, ten triangles.
        Frame MakeLowFrame(Frame source)
        {
            int rows = source.V.Length / 2;
            const int sections = 6;
            var v = new Vector3[sections * 2];
            var uv = new Vector2[sections * 2];
            var t = new int[(sections - 1) * 6];
            for (int i = 0; i < sections; i++)
            {
                int j = (int)Math.Round((rows - 1) * i / (double)(sections - 1)) * 2;
                v[i * 2] = source.V[j];
                v[i * 2 + 1] = source.V[j + 1];
                uv[i * 2] = source.UV[j];
                uv[i * 2 + 1] = source.UV[j + 1];
                if (i > 0)
                {
                    int k = i * 2, b = (i - 1) * 6;
                    t[b] = k - 2;
                    t[b + 1] = k;
                    t[b + 2] = k - 1;
                    t[b + 3] = k - 1;
                    t[b + 4] = k;
                    t[b + 5] = k + 1;
                }
            }

            return new Frame
            {
                V = v,
                UV = uv,
                T = t
            };
        }

        void Resolve()
        {
            Array.Clear(ids, 0, ids.Length);
            OwnPrefabCount = 0;
            for (int i = 0; i < Names.Length; i++)
            {
                var id = new PrefabID("StaticObjectPrefab", Names[i], Colossal.Hash128.Parse(Cids[i]));
                if (!prefabs.TryGetPrefab(id, out PrefabBase p) || p == null || p.asset == null)
                    continue;
                string cid = p.asset.id.guid.ToString();
                if (!String.Equals(cid, Cids[i], StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!p.TryGet<EffectSource>(out var effect) || effect.m_Effects == null || effect.m_Effects.Count != 1 || effect.m_Effects[0].m_Effect == null || (effect.m_Effects[0].m_Effect.name != "fraggntorchrecolorlight" || effect.m_Effects[0].m_Effect.asset == null || !String.Equals(effect.m_Effects[0].m_Effect.asset.id.guid.ToString(), "087bcc3af6d15e67be1f90c45e75f001", StringComparison.OrdinalIgnoreCase)))
                    continue;
                if (prefabs.TryGetEntity(p, out Entity e))
                {
                    ids[i] = e;
                    OwnPrefabCount++;
                    Mod.Log.Info("Own prefab verified: " + Names[i] + " CID=" + cid + " native color light only");
                }
            }

            matchingReady = OwnPrefabCount == 4;
            if (!matchingReady)
                Mod.Log.Warn("Expected all four compatible torch prefabs, found " + OwnPrefabCount + "; fail closed, no custom flame shown");
        }

        static Camera GetCamera()
        {
            var c = Camera.main;
            if (c != null && c.isActiveAndEnabled)
                return c;
            foreach (var a in Camera.allCameras)
                if (a != null && a.isActiveAndEnabled && (a.cullingMask & 1) != 0 && (c == null || a.depth > c.depth))
                    c = a;
            return c;
        }

        int Kind(Entity p)
        {
            for (int i = 0; i < ids.Length; i++)
                if (ids[i] == p)
                    return i;
            return -1;
        }

        void Scan(Camera camera)
        {
            long start = Stopwatch.GetTimestamp();
            hitBuffer.Clear();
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
                    hits = hitBuffer,
                    refs = GetComponentLookup<PrefabRef>(true),
                    id0 = ids[0],
                    id1 = ids[1],
                    id2 = ids[2],
                    id3 = ids[3]
                };
                tree.Iterate(ref it);
                SearchOverflow = it.overflow;
                for (int j = 0; j < hitBuffer.Length; j++)
                {
                    Entity e = hitBuffer[j];
                    if (!EntityManager.Exists(e) || !EntityManager.HasComponent<GTransform>(e) || !EntityManager.HasComponent<PrefabRef>(e) || EntityManager.HasComponent<Deleted>(e) || EntityManager.HasComponent<Game.Tools.Temp>(e))
                        continue;
                    int kind = Kind(EntityManager.GetComponentData<PrefabRef>(e).m_Prefab);
                    if (kind < 0 || !TorchModeRules.IsLit(GetMode(e), lastNight))
                        continue;
                    var t = EntityManager.GetComponentData<GTransform>(e);
                    float3 a = t.m_Position + math.rotate(t.m_Rotation, Offsets[kind]);
                    Vector3 anchor = new Vector3(a.x, a.y, a.z);
                    float d = (anchor - pos).sqrMagnitude;
                    if (d > MaxDistance * MaxDistance)
                        continue;
                    Vector3 v = camera.WorldToViewportPoint(anchor);
                    if (v.z <= 0 || v.x < -.08f || v.x > 1.08f || v.y < -.08f || v.y > 1.08f)
                        continue;
                    candidates.Add(new Candidate { Entity = e, Anchor = anchor, Kind = kind, Distance = d, Color = ReadColor(e, kind) });
                }
            }

            candidates.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            LocalCandidates = candidates.Count;
            int take = Math.Min(Limit, candidates.Count);
            UpdatePalette(take);
            scanColors.Clear();
            PendingLightColors.Clear();
            for (int i = 0; i < take; i++)
            {
                var c = candidates[i];
                scanColors[c.Entity] = c.Color;
                if (!previousColors.TryGetValue(c.Entity, out uint old) || old != c.Color)
                    PendingLightColors[c.Entity] = c.Color;
            }

            previousColors.Clear();
            foreach (var pair in scanColors)
                previousColors[pair.Key] = pair.Value;
            for (int i = take - 1; i >= 0; i--)
            {
                var c = candidates[i];
                c.Detailed = i < DetailLimit;
                c.PaletteSlot = Slot(c.Color);
                selected.Add(c);
            }

            VisibleCount = take;
            DetailedCount = Math.Min(take, DetailLimit);
            lastCamera = pos;
            ScanMilliseconds = Ms(start);
            ScanCount++;
            ScanTotalMilliseconds += ScanMilliseconds;
            if (lastLogged != VisibleCount)
            {
                lastLogged = VisibleCount;
                Mod.Log.Info("Torch selection: visible=" + VisibleCount + " detailed=" + DetailedCount + " simplified=" + SimplifiedCount + " candidates=" + LocalCandidates + " overflow=" + SearchOverflow + " scan_ms=" + ScanMilliseconds.ToString("F3"));
            }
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
                float w = (c.Kind < 2 ? .185f : .115f) * fade * (1 + .07f * Mathf.Sin(time * 8.7f + phase)), h = (c.Kind < 2 ? .30f : .19f) * fade * (1 + .11f * Mathf.Sin(time * 7.3f + phase) + .05f * Mathf.Sin(time * 12.1f + phase));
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
                        Array.Clear(ids, 0, 4);
                        PendingLightColors.Clear();
                        previousColors.Clear();
                        scanColors.Clear();
                        matchingReady = false;
                        OwnPrefabCount = VisibleCount = LocalCandidates = DetailedCount = 0;
                        nextScan = nextBuild = nextResolve = 0;
                        lastLogged = -1;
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
                if (!matchingReady && time >= nextResolve)
                {
                    nextResolve = time + 10;
                    Resolve();
                }

                if (!matchingReady)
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
                Mod.Log.Error("Torch renderer stopped safely after exception: " + e);
            }
        }
    }

    // Native point lights already know how to consume MeshChannel2. Static objects cache their
    // effect transform, so request the native refresh only when an own instance's color changes.
    public sealed partial class NativeLightRefreshSystem : GameSystemBase
    {
        Game.Effects.EffectControlSystem effects;
        PrefabSystem prefabs;
        Entity lightPrefab;
        bool failed;
        protected override void OnCreate()
        {
            base.OnCreate();
            effects = World.GetOrCreateSystemManaged<Game.Effects.EffectControlSystem>();
            prefabs = World.GetOrCreateSystemManaged<PrefabSystem>();
        }

        protected override void OnUpdate()
        {
            if (failed)
                return;
            try
            {
                Refresh();
            }
            catch (Exception ex)
            {
                failed = true;
                Mod.Log.Error("Native light refresh disabled safely: " + ex);
            }
        }

        void Refresh()
        {
            if (GameManager.instance.gameMode != GameMode.Game || GameManager.instance.isGameLoading)
            {
                lightPrefab = Entity.Null;
                return;
            }

            var flames = World.GetExistingSystemManaged<FlameRenderSystem>();
            if (flames == null || flames.PendingLightColors.Count == 0)
                return;
            if (lightPrefab == Entity.Null)
            {
                var id = new PrefabID("EffectPrefab", "fraggntorchrecolorlight", Colossal.Hash128.Parse("087bcc3af6d15e67be1f90c45e75f001"));
                if (!prefabs.TryGetPrefab(id, out PrefabBase p) || !prefabs.TryGetEntity(p, out lightPrefab))
                    return;
            }

            if (!EntityManager.HasComponent<EffectColorData>(lightPrefab))
                return;
            float nativeScale = EntityManager.GetComponentData<EffectColorData>(lightPrefab).m_Color.a;
            var list = effects.GetEnabledData(false, out var dependencies);
            dependencies.Complete();
            if (!list.IsCreated)
                return;
            int changed = 0, matched = 0;
            foreach (var pair in flames.PendingLightColors)
            {
                Entity e = pair.Key;
                if (!flames.IsOwnColorTorch(e) || !EntityManager.HasBuffer<Game.Effects.EnabledEffect>(e))
                    continue;
                var entries = EntityManager.GetBuffer<Game.Effects.EnabledEffect>(e, true);
                for (int i = 0; i < entries.Length; i++)
                {
                    var entry = entries[i];
                    int index = entry.m_EnabledIndex;
                    if (entry.m_EffectIndex != 0 || index < 0 || index >= list.Length)
                        continue;
                    var state = list[index];
                    if (state.m_Owner != e || state.m_Prefab != lightPrefab || state.m_EffectIndex != 0 || (state.m_Flags & Game.Effects.EnabledEffectFlags.IsLight) == 0)
                        continue;
                    matched++;
                    var target = new float3((pair.Value >> 16) / 255f, ((pair.Value >> 8) & 255) / 255f, (pair.Value & 255) / 255f) * nativeScale;
                    if (math.lengthsq(state.m_Scale - target) < .25f)
                        continue;
                    // Do not write RGB, intensity, transform, ECS buffers or unrelated effects.
                    // The native EffectTransformSystem recomputes its own color in this frame.
                    state.m_Flags |= Game.Effects.EnabledEffectFlags.OwnerUpdated;
                    list[index] = state;
                    changed++;
                }
            }

            effects.AddEnabledDataWriter(default);
            flames.PendingLightColors.Clear();
            if (changed > 0)
                Mod.Log.Info("Native light refresh requested: changed=" + changed + " matched=" + matched);
        }
    }
}
