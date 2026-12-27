using System;
using Colossal.Logging;
using Colossal.Serialization.Entities;
using Colossal.UI.Binding;
using Game;
using Game.Common;
using Game.Effects;
using Game.Prefabs;
using Game.SceneFlow;
using Game.Tools;
using Game.UI;
using Game.UI.InGame;
using Unity.Collections;
using Unity.Entities;

namespace FraggnAUT.Torches
{
    // Zero is deliberately the legacy default. A missing component is always on.
    public enum TorchMode : int { AlwaysOn = 0, AlwaysOff = 1, Automatic = 2 }

    public struct TorchModeData : IComponentData, ISerializable
    {
        public int Value;
        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter => writer.Write(Value);
        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out int value);
            Value = TorchModeRules.IsValid(value) ? value : 0;
        }
    }

    public static class TorchModeRules
    {
        public static bool IsValid(int value) => value >= 0 && value <= 2;
        public static bool IsLit(int value, bool night) =>
            value != (int)TorchMode.AlwaysOff && (value != (int)TorchMode.Automatic || night);
    }

    public sealed partial class TorchModeUISystem : UISystemBase
    {
        const string Group = "FraggnAUT.Torches";
        ToolSystem tools;
        SelectedInfoUISystem selection;
        FlameRenderSystem flames;
        ValueBinding<int> mode;
        ValueBinding<int> token;
        Entity current;
        int selectionToken;

        protected override void OnCreate()
        {
            base.OnCreate();
            tools = World.GetOrCreateSystemManaged<ToolSystem>();
            selection = World.GetOrCreateSystemManaged<SelectedInfoUISystem>();
            flames = World.GetOrCreateSystemManaged<FlameRenderSystem>();
            AddBinding(mode = new ValueBinding<int>(Group, "mode", -1));
            AddBinding(token = new ValueBinding<int>(Group, "selectionToken", 0));
            AddBinding(new TriggerBinding<int, int>(Group, "setMode", SetSelectedMode));
        }

        bool Active => GameManager.instance.gameMode == GameMode.Game && !GameManager.instance.isGameLoading;

        Entity GetSelectedTorch()
        {
            if (!Active) return Entity.Null;
            Entity e = selection.selectedEntity;
            if (!flames.IsOwnColorTorch(e)) e = tools.selected;
            return flames.IsOwnColorTorch(e) && !EntityManager.HasComponent<Deleted>(e)
                && !EntityManager.HasComponent<Temp>(e) ? e : Entity.Null;
        }

        protected override void OnUpdate()
        {
            base.OnUpdate();
            Entity next = GetSelectedTorch();
            if (next != current)
            {
                current = next;
                selectionToken = unchecked(selectionToken + 1);
                token.Update(selectionToken);
            }
            mode.Update(current == Entity.Null ? -1 : flames.GetMode(current));
        }

        void SetSelectedMode(int requested, int expectedToken)
        {
            // Reject stale clicks (selection changed since the panel was drawn).
            if (!Active || expectedToken != selectionToken || current == Entity.Null
                || current != GetSelectedTorch() || !TorchModeRules.IsValid(requested)) return;
            if (flames.GetMode(current) == requested) return;
            var data = new TorchModeData { Value = requested };
            if (EntityManager.HasComponent<TorchModeData>(current))
                EntityManager.SetComponentData(current, data);
            else
                EntityManager.AddComponentData(current, data);
            mode.Update(requested);
            flames.InvalidateModes();
            Mod.Log.Info("Torch mode changed: " + current + " " + (TorchMode)requested);
        }
    }

    // The vanilla transform job writes its native light intensity. Apply the per-object
    // mode after that job and before vanilla LightCulling reads the intensity.
    public sealed partial class TorchModeLightSystem : GameSystemBase
    {
        EffectControlSystem effects;
        EffectFlagSystem flags;
        FlameRenderSystem flames;
        PrefabSystem prefabs;
        Entity lightPrefab;
        EntityQuery configured;
        bool failed;

        protected override void OnCreate()
        {
            base.OnCreate();
            effects = World.GetOrCreateSystemManaged<EffectControlSystem>();
            flags = World.GetOrCreateSystemManaged<EffectFlagSystem>();
            flames = World.GetOrCreateSystemManaged<FlameRenderSystem>();
            prefabs = World.GetOrCreateSystemManaged<PrefabSystem>();
            configured = GetEntityQuery(ComponentType.ReadOnly<TorchModeData>(),
                ComponentType.ReadOnly<PrefabRef>(), ComponentType.ReadOnly<EnabledEffect>(),
                ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Temp>());
        }

        protected override void OnUpdate()
        {
            if (failed) return;
            if (GameManager.instance.gameMode != GameMode.Game || GameManager.instance.isGameLoading)
            {
                lightPrefab = Entity.Null;
                return;
            }
            if (configured.IsEmptyIgnoreFilter) return;
            try
            {
                if (lightPrefab == Entity.Null || !EntityManager.Exists(lightPrefab))
                {
                    var id = new PrefabID("EffectPrefab", "fraggntorchrecolorlight",
                        Colossal.Hash128.Parse("087bcc3af6d15e67be1f90c45e75f001"));
                    if (!prefabs.TryGetPrefab(id, out PrefabBase p) || !prefabs.TryGetEntity(p, out lightPrefab)) return;
                }
                bool night = flags.GetData().m_IsNightTime;
                using (var entities = configured.ToEntityArray(Allocator.Temp))
                {
                    var list = effects.GetEnabledData(false, out var dependencies);
                    dependencies.Complete();
                    if (!list.IsCreated) return;
                    foreach (Entity e in entities)
                    {
                        if (!flames.IsOwnColorTorch(e)) continue;
                        var source = EntityManager.GetComponentData<PrefabRef>(e).m_Prefab;
                        if (!EntityManager.HasBuffer<Effect>(source)) continue;
                        var native = EntityManager.GetBuffer<Effect>(source, true);
                        if (native.Length != 1 || native[0].m_Effect != lightPrefab) continue;
                        float desired = TorchModeRules.IsLit(flames.GetMode(e), night) ? native[0].m_Intensity : 0f;
                        var entries = EntityManager.GetBuffer<EnabledEffect>(e, true);
                        for (int i = 0; i < entries.Length; i++)
                        {
                            var entry = entries[i];
                            int index = entry.m_EnabledIndex;
                            if (entry.m_EffectIndex != 0 || index < 0 || index >= list.Length) continue;
                            var state = list[index];
                            const EnabledEffectFlags required = EnabledEffectFlags.IsLight | EnabledEffectFlags.IsEnabled;
                            const EnabledEffectFlags excluded = EnabledEffectFlags.Deleted | EnabledEffectFlags.TempOwner |
                                EnabledEffectFlags.WrongPrefab | EnabledEffectFlags.OwnerCollapsed;
                            if (state.m_Owner != e || state.m_Prefab != lightPrefab || state.m_EffectIndex != 0
                                || (state.m_Flags & required) != required || (state.m_Flags & excluded) != 0) continue;
                            if (state.m_Intensity == desired) continue;
                            // Only our selected light's intensity; preserve native color and all flags.
                            state.m_Intensity = desired;
                            list[index] = state;
                        }
                    }
                    effects.AddEnabledDataWriter(default);
                }
            }
            catch (Exception ex)
            {
                failed = true;
                Mod.Log.Error("Torch mode light system disabled safely: " + ex);
            }
        }
    }
}
