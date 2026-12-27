using Colossal.Logging;
using Game;
using Game.Modding;

namespace FraggnAUT.Torches
{
    public sealed class Mod : IMod
    {
        internal static readonly ILog Log = LogManager.GetLogger("FraggnAUT.Torches").SetShowsErrorsInUI(false);
        public void OnLoad(UpdateSystem u)
        {
            Log.Info("Torches 1.0.1: shared flame renderer, native color and per-instance lighting modes");
            u.UpdateAt<FlameRenderSystem>(SystemUpdatePhase.Rendering);
            u.UpdateBefore<NativeLightRefreshSystem, Game.Rendering.EffectTransformSystem>(SystemUpdatePhase.Rendering);
            u.UpdateBefore<TorchModeLightSystem, Game.Effects.LightCullingSystem>(SystemUpdatePhase.Rendering);
            u.UpdateAt<TorchModeUISystem>(SystemUpdatePhase.UIUpdate);
        }

        public void OnDispose()
        {
            Log.Info("Torches 1.0.1 disposed");
        }
    }
}
