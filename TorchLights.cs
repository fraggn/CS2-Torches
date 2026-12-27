using System;
using Game;
using Game.Common;
using Game.Effects;
using Game.Prefabs;
using Game.SceneFlow;
using Game.Tools;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;

namespace FraggnAUT.Torches
{
    internal static class LightTarget
    {
        const EnabledEffectFlags Required = EnabledEffectFlags.IsLight | EnabledEffectFlags.IsEnabled;
        const EnabledEffectFlags Excluded = EnabledEffectFlags.Deleted | EnabledEffectFlags.TempOwner |
            EnabledEffectFlags.WrongPrefab | EnabledEffectFlags.OwnerCollapsed;

        public static bool Matches(in EnabledEffectData state, Entity owner, Entity light) =>
            state.m_Owner == owner && state.m_Prefab == light && state.m_EffectIndex == 0
            && (state.m_Flags & Required) == Required && (state.m_Flags & Excluded) == 0;

        public static bool ValidIndex(EnabledEffect entry, int length) =>
            entry.m_EffectIndex == 0 && (uint)entry.m_EnabledIndex < (uint)length;
    }

    // Static objects cache their native effect transform. Ask the game to
    // reread MeshChannel2 once per new color, including one-step RGB changes.
    public sealed partial class NativeLightRefreshSystem : GameSystemBase
    {
        EffectControlSystem effects;
        FlameRenderSystem flames;
        bool failed;

        protected override void OnCreate()
        {
            base.OnCreate();
            effects = World.GetOrCreateSystemManaged<EffectControlSystem>();
            flames = World.GetOrCreateSystemManaged<FlameRenderSystem>();
        }

        protected override void OnUpdate()
        {
            if (failed || flames.Colors.Pending.Count == 0 || !flames.Torches.Ready) return;
            try
            {
                if (GameManager.instance.gameMode != GameMode.Game || GameManager.instance.isGameLoading) return;
                Entity light = flames.Torches.Light;
                if (!EntityManager.Exists(light) || !EntityManager.HasComponent<EffectColorData>(light)) return;
                var list = effects.GetEnabledData(false, out var dependencies);
                dependencies.Complete();
                if (!list.IsCreated) return;

                foreach (var request in flames.Colors.Pending)
                {
                    Entity e = request.Key;
                    if (!flames.IsOwnColorTorch(e) || EntityManager.HasComponent<Deleted>(e)
                        || EntityManager.HasComponent<Temp>(e) || !EntityManager.HasBuffer<EnabledEffect>(e)) continue;
                    var entries = EntityManager.GetBuffer<EnabledEffect>(e, true);
                    for (int i = 0; i < entries.Length; i++)
                    {
                        var entry = entries[i];
                        if (!LightTarget.ValidIndex(entry, list.Length)) continue;
                        int index = entry.m_EnabledIndex;
                        var state = list[index];
                        if (!LightTarget.Matches(state, e, light)) continue;
                        state.m_Flags |= EnabledEffectFlags.OwnerUpdated;
                        list[index] = state;
                        flames.Colors.Acknowledge(e, request.Value);
                        break;
                    }
                }
                effects.AddEnabledDataWriter(default);
            }
            catch (Exception ex)
            {
                failed = true;
                Mod.Log.Error("Native light refresh disabled: " + ex);
            }
            finally
            {
                // Skipped requests are still unacknowledged. Re-evaluate only on the next scan.
                flames.Colors.Pending.Clear();
            }
        }
    }

    // Vanilla can rewrite the intensity on any frame. Chain one serial job to
    // its writer so culling sees the override even after a native effect rebuild.
    public sealed partial class TorchModeLightSystem : GameSystemBase
    {
        EffectControlSystem effects;
        EffectFlagSystem flags;
        FlameRenderSystem flames;
        EntityQuery configured;
        bool failed;

        protected override void OnCreate()
        {
            base.OnCreate();
            effects = World.GetOrCreateSystemManaged<EffectControlSystem>();
            flags = World.GetOrCreateSystemManaged<EffectFlagSystem>();
            flames = World.GetOrCreateSystemManaged<FlameRenderSystem>();
            configured = GetEntityQuery(ComponentType.ReadOnly<TorchModeData>(),
                ComponentType.ReadOnly<PrefabRef>(), ComponentType.ReadOnly<EnabledEffect>(),
                ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>());
        }

        protected override void OnUpdate()
        {
            if (failed || !flames.Torches.Ready || configured.IsEmptyIgnoreFilter) return;
            try
            {
                if (GameManager.instance.gameMode != GameMode.Game || GameManager.instance.isGameLoading) return;
                var list = effects.GetEnabledData(false, out var dependencies);
                if (!list.IsCreated) return;
                var job = new ApplyModes
                {
                    Torches = flames.Torches,
                    Night = flags.GetData().m_IsNightTime,
                    Entities = GetEntityTypeHandle(),
                    Modes = GetComponentTypeHandle<TorchModeData>(true),
                    Prefabs = GetComponentTypeHandle<PrefabRef>(true),
                    Entries = GetBufferTypeHandle<EnabledEffect>(true),
                    Sources = GetBufferLookup<Effect>(true),
                    Lights = list
                };
                Dependency = job.Schedule(configured, JobHandle.CombineDependencies(Dependency, dependencies));
                effects.AddEnabledDataWriter(Dependency);
            }
            catch (Exception ex)
            {
                failed = true;
                Mod.Log.Error("Torch lighting update could not be scheduled: " + ex);
            }
        }

        struct ApplyModes : IJobChunk
        {
            public TorchPrefabs Torches;
            public bool Night;
            [ReadOnly] public EntityTypeHandle Entities;
            [ReadOnly] public ComponentTypeHandle<TorchModeData> Modes;
            [ReadOnly] public ComponentTypeHandle<PrefabRef> Prefabs;
            [ReadOnly] public BufferTypeHandle<EnabledEffect> Entries;
            [ReadOnly] public BufferLookup<Effect> Sources;
            public NativeList<EnabledEffectData> Lights;

            public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex,
                bool useEnabledMask, in v128 chunkEnabledMask)
            {
                var entities = chunk.GetNativeArray(Entities);
                var modes = chunk.GetNativeArray(ref Modes);
                var prefabs = chunk.GetNativeArray(ref Prefabs);
                var entries = chunk.GetBufferAccessor(ref Entries);
                var indices = new ChunkEntityEnumerator(useEnabledMask, chunkEnabledMask, chunk.Count);
                while (indices.NextEntityIndex(out int i))
                {
                    var source = prefabs[i].m_Prefab;
                    if (Torches.Kind(source) < 0 || !Sources.TryGetBuffer(source, out var native)
                        || native.Length != 1 || native[0].m_Effect != Torches.Light) continue;
                    float desired = TorchModeRules.IsLit(modes[i].Value, Night) ? native[0].m_Intensity : 0f;
                    var buffer = entries[i];
                    for (int j = 0; j < buffer.Length; j++)
                    {
                        var entry = buffer[j];
                        if (!LightTarget.ValidIndex(entry, Lights.Length)) continue;
                        int index = entry.m_EnabledIndex;
                        var state = Lights[index];
                        if (!LightTarget.Matches(state, entities[i], Torches.Light)
                            || state.m_Intensity == desired) continue;
                        state.m_Intensity = desired;
                        Lights[index] = state;
                    }
                }
            }
        }
    }
}
