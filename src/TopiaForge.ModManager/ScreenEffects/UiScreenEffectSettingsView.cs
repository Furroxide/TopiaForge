using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;

namespace TopiaForge.ModManager
{
    internal static class UiScreenEffectSettingsView
    {
        private static readonly string[] Modes = { "Full", "Reduced", "Off" };

        internal static void Build(TopiaForgeContainer content, UiScreenEffectPlayerSettings settings)
        {
            var current = settings.Current;
            content.SectionHeader("SCREEN EFFECTS");
            var mode = content.Row(TopiaForgeGap.Sm);
            mode.Label("Screen effects", TopiaForgeTextStyle.Label);
            mode.Dropdown(Modes, (int)current.Mode, value => settings.Update(mode: (UiScreenEffectsMode)value));
            content.Toggle("Flashing", current.Flashing, value => settings.Update(flashing: value));
            content.Slider("Effect strength", 0f, 1f, current.Strength, value => settings.Update(strength: value));
        }
    }
}
