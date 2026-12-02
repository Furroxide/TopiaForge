using TopiaForge.Mods.UnityUi;

namespace TopiaForge.ModManager
{
    internal static class UiCaptionSettingsView
    {
        private static readonly string[] Sizes = { "Standard", "Large" };

        internal static void Build(TopiaForgeContainer content, UiCaptionPlayerSettings settings)
        {
            var current = settings.Current;
            content.SectionHeader("CAPTIONS");
            content.Toggle("Captions", current.Captions, value => settings.Update(captions: value));
            content.Toggle("Speech bubbles", current.Bubbles, value => settings.Update(bubbles: value));
            var size = content.Row(TopiaForgeGap.Sm);
            size.Label("Caption size", TopiaForgeTextStyle.Label);
            size.Dropdown(Sizes, current.Large ? 1 : 0, value => settings.Update(large: value == 1));
            content.Toggle("Speaker names", current.SpeakerNames, value => settings.Update(speakerNames: value));
        }
    }
}
