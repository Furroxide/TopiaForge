using System;
using TopiaForge.Mods;
using TopiaForge.Ui.Ballot;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.MultiplayerAcceptance
{
    internal sealed class GalleryRemoteBallot : IDisposable
    {
        internal const string OptInFile = "gallery-remote-preview-ballot-only.enabled";
        internal const int VariantCount = 4;

        private readonly IModContext context;
        private readonly IMultiplayerSession session;
        private GalleryReadyPair? pair;
        private IBallot? ballot;
        private UiThemeRef? priorTheme;
        private bool selectedTheme;
        private bool disposed;
        private int next;

        internal GalleryRemoteBallot(IModContext context, IMultiplayerSession session)
        {
            this.context = context;
            this.session = session;
        }

        internal void ShowNext(MultiplayerSessionSnapshot snapshot, IPlayer guest)
        {
            Close();
            if (disposed || context.Lifetime.IsStopping || GalleryReadyPair.Find(session, snapshot, guest) is not { } active)
                return;

            var variant = next;
            var themed = (variant & 2) != 0;
            var presentation = (variant & 1) == 0 ? UiSurfaceKind.Window : UiSurfaceKind.Overlay;
            priorTheme = context.Ui.Themes.SelectedTheme;
            if (!context.Ui.Themes.UseTheme(themed ? FoundationPages.TransportTheme : null).Succeeded) return;
            selectedTheme = true;

            var opened = BallotGalleryPage.Open(context, new[] { active.Host, active.Guest }, presentation, locked: true);
            if (!opened.TryGetValue(out ballot))
            {
                Refused(opened.ErrorCode);
                return;
            }

            if (!active.Matches(session, session.Snapshot)) { Close(); return; }
            pair = active;
            next = (next + 1) % VariantCount;
            context.Logger.Info("Published the paired ballot fixture.");
        }

        internal void Observe(MultiplayerSessionSnapshot snapshot)
        {
            if (pair != null && !pair.Matches(session, snapshot)) Close();
        }

        private void Refused(ModErrorCode error)
        {
            Close();
            context.Logger.Warn("The paired ballot could not open (" + error + ").");
        }

        private void Close()
        {
            pair = null;
            ballot?.Dispose();
            ballot = null;
            if (!selectedTheme) return;
            selectedTheme = false;
            if (!context.Lifetime.IsStopping) _ = context.Ui.Themes.UseTheme(priorTheme);
            priorTheme = null;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Close();
        }
    }
}
