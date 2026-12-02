using TopiaForge.Mods.UnityUi;

namespace TopiaForge.ModManager
{
    internal sealed partial class OwnerUiService : IUiGallerySoundSettings
    {
        private TopiaForgeWindow? soundSettingsWindow;

        void IUiGallerySoundSettings.OpenSoundSettings()
        {
            UnityMainThreadGuard.AssertCurrent();
            if (lifetime.IsStopping || soundHub == null || host.OwnerId != "io.github.furroxide.topiaforge.uigallery") return;
            if (soundSettingsWindow?.IsOpen == true) return;
            var window = soundSettingsWindow;
            if (window == null || window.Go == null)
            {
                window = host.Window("gallery-sound-settings", "UI sound settings", 560, 400, TopiaForgeScheme.Paper, persistent: true);
                soundSettingsWindow = window;
            }
            host.Clear(window.Content);
            soundHub.BuildSettings(window.Content.Scroll(TopiaForgeGap.Sm, TopiaForgeGap.Md).Flex(1f, 1f).Content);
            window.Show();
        }
    }

    internal sealed partial class NetUiService : IUiGallerySoundSettings
    {
        void IUiGallerySoundSettings.OpenSoundSettings() => (inner as IUiGallerySoundSettings)?.OpenSoundSettings();
    }
}
