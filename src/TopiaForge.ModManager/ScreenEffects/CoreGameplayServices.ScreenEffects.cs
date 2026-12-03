using System;

namespace TopiaForge.ModManager
{
    internal sealed partial class CoreGameplayServices
    {
        private UnityUiScreenEffectStage? screenEffects;
        private UiScreenEffectPlayerSettings? screenEffectSettings;

        internal void BindScreenEffects(RuntimeWorldViews views, UiScreenEffectPlayerSettings settings, Action<string> diagnostic)
        {
            screenEffectSettings = settings;
            var camera = new UnityWorldMarkerCamera();
            screenEffects = new UnityUiScreenEffectStage(views.ScreenEffects, settings, () => views.EffectNow,
                camera.ResolveCamera, diagnostic);
        }
    }
}
