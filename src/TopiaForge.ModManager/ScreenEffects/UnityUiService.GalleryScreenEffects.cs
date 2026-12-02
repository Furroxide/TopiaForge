using TopiaForge.Mods.UnityUi;

namespace TopiaForge.ModManager
{
    internal sealed partial class OwnerUiService : IUiGalleryScreenEffectSettings
    {
        private UiScreenEffectPlayerSettings? galleryEffectSettings;
        private TopiaForgeWindow? galleryEffectWindow;

        internal void AttachGalleryScreenEffects(UiScreenEffectPlayerSettings? settings)
        {
            if (host.OwnerId == "io.github.furroxide.topiaforge.uigallery") galleryEffectSettings = settings;
        }

        void IUiGalleryScreenEffectSettings.OpenScreenEffectSettings()
        {
            UnityMainThreadGuard.AssertCurrent();
            if (lifetime.IsStopping || galleryEffectSettings == null || galleryEffectWindow?.IsOpen == true) return;
            var window = galleryEffectWindow;
            if (window == null || window.Go == null)
            {
                window = host.Window("gallery-screen-effect-settings", "Screen effect settings", 560, 350,
                    TopiaForgeScheme.Paper, persistent: true);
                galleryEffectWindow = window;
            }
            host.Clear(window.Content);
            var content = window.Content.Scroll(TopiaForgeGap.Sm, TopiaForgeGap.Md).Flex(1f, 1f).Content;
            UiScreenEffectSettingsView.Build(content, galleryEffectSettings);
            content.Toggle("Reduced motion", TopiaForgeTheme.ReducedMotion, value => TopiaForgeTheme.ReducedMotion = value);
            window.Show();
        }
    }

    internal sealed partial class NetUiService : IUiGalleryScreenEffectSettings
    {
        void IUiGalleryScreenEffectSettings.OpenScreenEffectSettings() =>
            (inner as IUiGalleryScreenEffectSettings)?.OpenScreenEffectSettings();
    }
}
