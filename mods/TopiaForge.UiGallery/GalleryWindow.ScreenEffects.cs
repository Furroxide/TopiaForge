using TopiaForge.Mods;

namespace TopiaForge.UiGallery
{
    internal sealed partial class GalleryWindow
    {
        private GalleryScreenEffectPreview? screenEffectPreview;

        private void ShowScreenEffects()
        {
            var local = context.TryGetMultiplayer(out var multiplayer) ? multiplayer?.Players.Local?.View : null;
            var effects = new GalleryScreenEffectPreview(previewUi, local);
            ShowSafePreview(effects.Request(PreviewTheme));
            if (preview == null)
            {
                effects.Dispose();
                return;
            }
            screenEffectPreview = effects;
            effects.Follow(preview);
        }

        private void CloseScreenEffects()
        {
            screenEffectPreview?.Dispose();
            screenEffectPreview = null;
        }
    }
}
