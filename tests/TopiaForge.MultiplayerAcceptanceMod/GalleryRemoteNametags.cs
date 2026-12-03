using System;
using System.Collections.Generic;
using TopiaForge.Mods;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.MultiplayerAcceptance
{
    /// <summary>Applies the fixed name-tag fixture to the current listen pair.</summary>
    internal sealed class GalleryRemoteNametags : IDisposable
    {
        internal const string OptInFile = "gallery-remote-preview-name-tags-only.enabled";
        private const int VariantCount = NametagGalleryPages.StepCount * 4;
        private static readonly NametagDecoration Decorated = new NametagDecoration(
            NametagGalleryPages.Badge, UiTone.Accent, NametagGalleryPages.Identity, NametagGalleryPages.Marker);
        private readonly IModContext context;
        private readonly IMultiplayerSession session;
        private readonly List<IViewLease> leases = new List<IViewLease>();
        private readonly UiThemeRef? priorTheme;
        private bool holdsTheme;
        private IUiSurface? hostSurface;
        private IUiSurface? guestSurface;
        private Pair? shown;
        private int next;

        internal GalleryRemoteNametags(IModContext context, IMultiplayerSession session)
        {
            this.context = context;
            this.session = session;
            priorTheme = context.Ui.Themes.SelectedTheme;
        }

        internal void Observe(MultiplayerSessionSnapshot snapshot)
        {
            if (shown is { } pair && !pair.Matches(snapshot)) Close();
        }

        internal void ShowNext(MultiplayerSessionSnapshot snapshot, IPlayer guest)
        {
            var guestId = guest.Id;
            if (snapshot.LocalParticipantId is not { } hostId ||
                !session.Players.TryGet(hostId, out var host) || host == null || !host.Id.Equals(hostId) || !host.IsPresent ||
                !snapshot.TryGetParticipant(guestId, out var guestRow) || guestRow == null ||
                !snapshot.TryGetParticipant(hostId, out var hostRow) || hostRow == null)
            {
                Close();
                context.Logger.Warn("Name-tag Gallery needs one live guest and the listen host.");
                return;
            }

            var pair = new Pair(snapshot.Id, hostId, hostRow.LifetimeId, guestId, guestRow.LifetimeId);
            if (shown is { } previous && !previous.Matches(snapshot)) Close();
            RetireStage();
            var step = (NametagGalleryStep)(next % NametagGalleryPages.StepCount);
            var kind = (next & NametagGalleryPages.StepCount) == 0 ? UiSurfaceKind.Window : UiSurfaceKind.Hud;
            var theme = (next & (NametagGalleryPages.StepCount * 2)) == 0 ? null : FoundationPages.SurvivalTheme;
            var selected = context.Ui.Themes.UseTheme(theme);
            if (selected.Succeeded) holdsTheme = true;
            if (!selected.Succeeded || !ApplyStep(step, host, guest))
            {
                Close();
                context.Logger.Warn("The name-tag fixture could not start. Wait until both players have live avatars and try again.");
                return;
            }

            var opened = context.Ui.CreateSurface(NametagGalleryPages.Paired(step, guest: false, kind, theme));
            if (!opened.TryGetValue(out hostSurface) ||
                !guest.Ui.CreateSurface(NametagGalleryPages.Paired(step, guest: true, kind, theme)).TryGetValue(out guestSurface) ||
                !pair.Matches(session.Snapshot))
            {
                Close();
                context.Logger.Warn("The paired name-tag instructions could not be opened.");
                return;
            }

            shown = pair;
            next = (next + 1) % VariantCount;
            context.Logger.Info("Published paired name-tag fixture " + step + " in " + kind + ".");
        }

        private bool ApplyStep(NametagGalleryStep step, IPlayer host, IPlayer guest)
        {
            if (step == NametagGalleryStep.Released) return true;
            if (!Keep(host.Nametags.Decorate(guest, Decorated)) || !Keep(guest.Nametags.Decorate(host, Decorated))) return false;

            return step switch
            {
                NametagGalleryStep.TagHidden => Keep(guest.Nametags.Hide(new[] { host })),
                NametagGalleryStep.AvatarHidden => host.Entity is { IsAlive: true } avatar && Keep(guest.View.Hide(avatar)),
                _ => true,
            };
        }

        private bool Keep(OperationResult<IViewLease> result)
        {
            if (!result.TryGetValue(out var lease)) return false;
            leases.Add(lease);
            return true;
        }

        internal void Close()
        {
            shown = null;
            next = 0;
            RetireStage();
            if (holdsTheme && !context.Lifetime.IsStopping) context.Ui.Themes.UseTheme(priorTheme);
            holdsTheme = false;
        }

        private void RetireStage()
        {
            foreach (var lease in leases) lease.Dispose();
            leases.Clear();
            hostSurface?.Dispose();
            hostSurface = null;
            guestSurface?.Dispose();
            guestSurface = null;
        }

        public void Dispose() => Close();

        private readonly struct Pair
        {
            private readonly MultiplayerSessionId session;
            private readonly ParticipantId host;
            private readonly Guid hostLifetime;
            private readonly ParticipantId guest;
            private readonly Guid guestLifetime;

            internal Pair(MultiplayerSessionId session, ParticipantId host, Guid hostLifetime, ParticipantId guest, Guid guestLifetime)
            {
                this.session = session;
                this.host = host;
                this.hostLifetime = hostLifetime;
                this.guest = guest;
                this.guestLifetime = guestLifetime;
            }

            internal bool Matches(MultiplayerSessionSnapshot snapshot)
            {
                if (!session.Equals(snapshot.Id) || snapshot.State != MultiplayerSessionState.Ready || !snapshot.HasWorldAuthority ||
                    snapshot.LocalParticipantId is not { } here || !here.Equals(host)) return false;

                var found = 0;
                for (var index = 0; index < snapshot.Participants.Count; index++)
                {
                    var row = snapshot.Participants[index];
                    if (!row.IsConnected && !row.IsLocal) continue;
                    if (row.Id.Equals(host) ? row.LifetimeId != hostLifetime : !row.Id.Equals(guest) || row.LifetimeId != guestLifetime)
                        return false;
                    found++;
                }

                return found == 2;
            }
        }
    }
}
