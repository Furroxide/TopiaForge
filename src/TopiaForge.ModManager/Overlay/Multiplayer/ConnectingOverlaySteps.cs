#if TOPIAFORGE_LOADER_TRUST_DIALOGS
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;

namespace TopiaForge.ModManager.Sessions
{
    /// <summary>Owns only the read-only progress subtree of the protected connection overlay.</summary>
    internal sealed class ConnectingOverlaySteps
    {
        private readonly TopiaForgeContainer slot;
        private readonly ConnectingStepProgress progress = new ConnectingStepProgress();
        private TopiaForgeContainer? root;
        private TopiaForgeSteps? view;
        private UiSteps? applied;
        private TopiaForgeResolvedTheme? appliedTheme;
        private float appliedWidth;

        internal ConnectingOverlaySteps(TopiaForgeContainer scrollContent) => slot = scrollContent.Stack("Connection steps");

        internal void Bind(IConnectingScreen screen, float width, TopiaForgeResolvedTheme theme)
        {
            var current = progress.Read(screen);
            if (!ReferenceEquals(current, applied))
            {
                if (root != null)
                {
                    root.SetShown(false);
                    root.Destroy();
                }
                root = slot.Stack("Progress");
                view = new TopiaForgeSteps(root, current, static () => 0d, static () => string.Empty);
                applied = current;
            }
            else if (width == appliedWidth && ReferenceEquals(theme, appliedTheme))
            {
                return;
            }

            appliedWidth = width;
            appliedTheme = theme;
            var descriptor = theme.Descriptor ?? UiThemePackParser.Default;
            var size = view!.Measure(UiLayoutConstraints.Loose(width, double.PositiveInfinity), theme, descriptor).Size;
            if (size.Width > width)
            {
                // On an exceptionally narrow viewport the original status and actions still have room.
                slot.SetShown(false);
                return;
            }

            var scheme = descriptor.SelectScheme(hud: false, highContrast: theme.HighContrast);
            view.Apply(new UiLayoutRect(0d, 0d, width, size.Height), UiPaintRole.Surface, scheme, theme, descriptor);
            slot.FixedHeight((float)size.Height);
            slot.SetShown(true);
        }
    }
}
#endif
