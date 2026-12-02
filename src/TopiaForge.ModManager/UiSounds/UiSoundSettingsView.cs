using TopiaForge.Mods.UnityUi;

namespace TopiaForge.ModManager
{
    internal static class UiSoundSettingsView
    {
        internal static void Build(TopiaForgeContainer content, UiSoundPlayerSettings settings)
        {
            var current = settings.Current;
            content.Slider("UI sound volume", 0f, 1f, current.Master, value => settings.Update(master: value));
            content.Slider("Feedback volume", 0f, 1f, current.Feedback, value => settings.Update(feedback: value));
            content.Slider("Notification volume", 0f, 1f, current.Notification, value => settings.Update(notification: value));
            content.Slider("Alert volume", 0f, 1f, current.Alert, value => settings.Update(alert: value));
            content.Toggle("Sound captions", current.Captions, value => settings.Update(captions: value));
        }
    }

    public sealed partial class ModRuntime
    {
        internal UiSoundPlayerSettings SoundSettings { get; }
        internal long DroppedLateUiSounds => (coreGameplayServices as CoreGameplayServices)?.DroppedLateUiSounds ?? 0;
    }

    public sealed partial class TopiaForgeModManagerPlugin
    {
        internal UiSoundPlayerSettings SoundSettings => runtime.SoundSettings;
        internal long DroppedLateUiSounds => runtime.DroppedLateUiSounds;
    }
}
