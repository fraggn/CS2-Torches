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
