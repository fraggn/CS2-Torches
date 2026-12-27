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
            CreateBatchBindings();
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
            return Editable(e) ? e : Entity.Null;
        }

        protected override void OnUpdate()
        {
            base.OnUpdate();
            UpdateBatch();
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

        bool Selected(int expectedToken) => Active && expectedToken == selectionToken &&
            current != Entity.Null && current == GetSelectedTorch();

        int CurrentBrightness => current == Entity.Null ? TorchBrightness.Default : GetBrightness(current);
        int GetBrightness(Entity e) => EntityManager.HasComponent<TorchBrightnessData>(e)
            ? EntityManager.GetComponentData<TorchBrightnessData>(e).Percent : TorchBrightness.Default;
        TorchStyle ReadStyle(Entity e) =>
            new TorchStyle(flames.GetColorSetting(e), GetBrightness(e), flames.GetMode(e));

        bool Editable(Entity e) => flames.IsOwnColorTorch(e) &&
            !EntityManager.HasComponent<Deleted>(e) && !EntityManager.HasComponent<Temp>(e) &&
            EntityManager.HasComponent<Game.Objects.Transform>(e);

        void Write<T>(Entity e, T data) where T : unmanaged, IComponentData
        {
            if (EntityManager.HasComponent<T>(e)) EntityManager.SetComponentData(e, data);
            else EntityManager.AddComponentData(e, data);
        }

        // Recheck identity immediately before mutation, including after a preview.
        // Never write a prefab, MeshColor or another object's light.
        bool ApplyStyle(Entity e, TorchStyle source, TorchFields fields)
        {
            if (!Active || !TorchStyle.Valid(fields) || !Editable(e)) return false;
            var old = ReadStyle(e);
            var next = old.With(source, fields);
            if (old.Mode == next.Mode && old.Color == next.Color && old.Brightness == next.Brightness)
                return false;

            // The light job needs a mode even if only color or brightness changed.
            if (old.Mode != next.Mode || !EntityManager.HasComponent<TorchModeData>(e))
                Write(e, new TorchModeData { Value = next.Mode });
            if (old.Brightness != next.Brightness)
            {
                if (next.Brightness == TorchBrightness.Default)
                    EntityManager.RemoveComponent<TorchBrightnessData>(e);
                else Write(e, new TorchBrightnessData(next.Brightness));
            }
            if (old.Color != next.Color)
            {
                if (next.Color == 0) EntityManager.RemoveComponent<TorchColorData>(e);
                else Write(e, new TorchColorData(next.Color));
                flames.Colors.Forget(e);
            }
            if (old.Color != next.Color || old.Mode != next.Mode) flames.InvalidateModes();
            return true;
        }

        void SetSelectedBrightness(int requested, int expectedToken)
        {
            if (!Selected(expectedToken) || !TorchBrightness.Valid(requested)) return;
            if (ApplyStyle(current, new TorchStyle(0, requested, 0), TorchFields.Brightness))
                brightness.Update(requested);
        }

        void SetSelectedColor(int requested, int expectedToken)
        {
            if (!Selected(expectedToken) || !TorchColors.Valid(requested)) return;
            if (ApplyStyle(current, new TorchStyle(requested, 100, 0), TorchFields.Color))
                color.Update(requested);
        }

        void SetSelectedMode(int requested, int expectedToken)
        {
            if (!Selected(expectedToken) || !TorchModeRules.IsValid(requested)) return;
            if (ApplyStyle(current, new TorchStyle(0, 100, requested), TorchFields.Mode))
                mode.Update(requested);
        }
    }
}
