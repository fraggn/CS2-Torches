using Colossal.Serialization.Entities;
using Colossal.UI.Binding;
using Game;
using Game.Common;
using Game.SceneFlow;
using Game.Tools;
using Game.UI;
using Game.UI.InGame;
using Unity.Entities;

namespace FraggnAUT.Torches
{
    public struct TorchModeData : IComponentData, ISerializable
    {
        public int Value;
        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter => writer.Write(Value);
        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out int value);
            Value = TorchModeRules.Normalize(value);
        }
    }

    public struct TorchColorData : IComponentData, ISerializable
    {
        public int Value { get; private set; }
        public uint Rgb { get; private set; }

        public TorchColorData(int value)
        {
            Value = TorchColors.Normalize(value);
            Rgb = TorchColors.Rgb(Value);
        }

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter => writer.Write(Value);
        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out int value);
            this = new TorchColorData(value);
        }
    }

    // Separate data keeps both existing save components unchanged.
    // The absence of this component means the native light level.
    public struct TorchBrightnessData : IComponentData, ISerializable
    {
        public int Percent { get; private set; }

        public TorchBrightnessData(int percent) => Percent = TorchBrightness.Normalize(percent);
        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter => writer.Write(Percent);
        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            reader.Read(out int percent);
            Percent = TorchBrightness.Normalize(percent);
        }
    }

    public sealed partial class TorchModeUISystem : UISystemBase
    {
        const string Group = "FraggnAUT.Torches";
        ToolSystem tools;
        SelectedInfoUISystem selection;
        FlameRenderSystem flames;
        ValueBinding<int> mode;
        ValueBinding<int> color;
        ValueBinding<int> brightness;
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
            AddBinding(color = new ValueBinding<int>(Group, "color", 0));
            AddBinding(new TriggerBinding<int, int>(Group, "setColor", SetSelectedColor));
            AddBinding(brightness = new ValueBinding<int>(Group, "brightness", TorchBrightness.Default));
            AddBinding(new TriggerBinding<int, int>(Group, "setBrightness", SetSelectedBrightness));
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
            color.Update(current == Entity.Null ? 0 : flames.GetColorSetting(current));
            brightness.Update(CurrentBrightness);
        }

        int CurrentBrightness => current != Entity.Null && EntityManager.HasComponent<TorchBrightnessData>(current)
            ? EntityManager.GetComponentData<TorchBrightnessData>(current).Percent : TorchBrightness.Default;

        // The native lighting job also needs to see torches that only have a
        // brightness or color setting. Leave their original mode untouched.
        void EnsureMode()
        {
            if (!EntityManager.HasComponent<TorchModeData>(current))
                EntityManager.AddComponentData(current, new TorchModeData());
        }

        void SetSelectedBrightness(int requested, int expectedToken)
        {
            if (!Active || !TorchBrightness.AcceptClick(requested, expectedToken, selectionToken)
                || current == Entity.Null || current != GetSelectedTorch()
                || CurrentBrightness == requested) return;
            if (requested == TorchBrightness.Default)
                EntityManager.RemoveComponent<TorchBrightnessData>(current);
            else
            {
                EnsureMode();
                var data = new TorchBrightnessData(requested);
                if (EntityManager.HasComponent<TorchBrightnessData>(current))
                    EntityManager.SetComponentData(current, data);
                else
                    EntityManager.AddComponentData(current, data);
            }
            brightness.Update(requested);
        }

        void SetSelectedColor(int requested, int expectedToken)
        {
            if (!Active || !TorchColors.AcceptClick(requested, expectedToken, selectionToken)
                || current == Entity.Null || current != GetSelectedTorch()
                || flames.GetColorSetting(current) == requested) return;
            if (requested == 0)
                EntityManager.RemoveComponent<TorchColorData>(current);
            else
            {
                EnsureMode();
                var data = new TorchColorData(requested);
                if (EntityManager.HasComponent<TorchColorData>(current))
                    EntityManager.SetComponentData(current, data);
                else
                    EntityManager.AddComponentData(current, data);
            }
            color.Update(requested);
            flames.Colors.Forget(current);
            flames.InvalidateModes();
        }

        void SetSelectedMode(int requested, int expectedToken)
        {
            // Reject stale clicks (selection changed since the panel was drawn).
            if (!Active || !TorchModeRules.AcceptClick(requested, expectedToken, selectionToken) || current == Entity.Null
                || current != GetSelectedTorch()) return;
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
}
