using System;
using System.Collections.Generic;
using TopiaForge.Mods;

namespace TopiaForge.MultiplayerAcceptance
{
    /// <summary>Publishes the protected effect band exercise for one admitted listen pair.</summary>
    internal sealed class GalleryRemoteScreenEffects : IDisposable
    {
        internal const string OptInFile = "gallery-remote-preview-screen-effects-only.enabled";
        internal const string SurfaceId = "gallery-remote-screen-effects";
        private static readonly UiScreenEffect Vignette = UiScreenEffect.Vignette(UiTone.Danger, .5f, pulse: true);
        private static readonly UiScreenEffect Tint = UiScreenEffect.Tint(UiTone.Accent, .3f, .4f);
        private static readonly UiScreenEffect Fade = UiScreenEffect.Fade(.8f, 240);
        private static readonly UiScreenEffect Flash = UiScreenEffect.Flash(UiTone.Neutral, .22f);
        private static readonly string[] Purposes =
        {
            "Baseline. Both viewers can read the protected panel.",
            "Host only. The host has a Danger vignette.",
            "Guest only. The guest has an Accent tint and desaturation.",
            "Both viewers. The panel stays readable over a dark fade.",
            "Guest only. Five flash requests exercise the viewer limit.",
        };

        private readonly IModContext context;
        private readonly IMultiplayerSession session;
        private readonly List<IViewLease> leases = new List<IViewLease>(5);
        private IUiSurface? hostSurface;
        private IUiSurface? guestSurface;
        private IPlayer? hostPlayer;
        private IPlayer? guestPlayer;
        private MultiplayerParticipant? hostAdmission;
        private MultiplayerParticipant? guestAdmission;
        private MultiplayerSessionId activeSession;
        private int step;

        internal GalleryRemoteScreenEffects(IModContext context, IMultiplayerSession session)
        {
            this.context = context;
            this.session = session;
        }

        internal void ShowNext(MultiplayerSessionSnapshot snapshot, IPlayer guest)
        {
            Observe(snapshot);
            if (step == Purposes.Length) Dispose();
            if (step == 0)
            {
                var host = session.Players.Local;
                if (host == null || snapshot.LocalParticipantId is not { } hostId ||
                    !snapshot.TryGetParticipant(hostId, out hostAdmission) || hostAdmission == null ||
                    !snapshot.TryGetParticipant(guest.Id, out guestAdmission) || guestAdmission == null) return;
                activeSession = snapshot.Id;
                hostPlayer = host;
                guestPlayer = guest;
                if (!OwnsPair(snapshot)) { Dispose(); return; }
                var request = new UiSurfaceRequest(SurfaceId, "Paired screen effects", "", width: 620f, height: 240f,
                    content: Purpose(0));
                if (!context.Ui.CreateSurface(request).TryGetValue(out hostSurface) || !OwnsPair(session.Snapshot) ||
                    !guest.Ui.CreateSurface(request).TryGetValue(out guestSurface) || !OwnsPair(session.Snapshot))
                {
                    Dispose();
                    context.Logger.Warn("The paired screen effect preview could not open.");
                    return;
                }
                step++;
                return;
            }

            if (hostSurface == null || guestSurface == null || hostPlayer == null || guestPlayer == null ||
                !guestSurface.SetContent(Purpose(step)).Succeeded || !OwnsPair(session.Snapshot) ||
                !hostSurface.SetContent(Purpose(step)).Succeeded || !OwnsPair(session.Snapshot))
            {
                Dispose();
                return;
            }
            ReleaseEffects();
            var applied = step switch
            {
                1 => Hold(hostPlayer, Vignette),
                2 => Hold(guestPlayer, Tint),
                3 => Hold(guestPlayer, Fade) && Hold(hostPlayer, Fade),
                4 => Burst(guestPlayer),
                _ => false,
            };
            if (!applied || !OwnsPair(session.Snapshot)) { Dispose(); return; }
            step++;
        }

        private bool Hold(IPlayer player, UiScreenEffect effect)
        {
            if (!OwnsPair(session.Snapshot)) return false;
            var result = player.View.Effect(effect);
            if (!result.TryGetValue(out var lease))
            {
                context.Logger.Warn("The paired screen effect could not be held (" + result.ErrorCode + ").");
                return false;
            }
            leases.Add(lease);
            return true;
        }

        private bool Burst(IPlayer player)
        {
            for (var count = 0; count < 5; count++)
                if (!Hold(player, Flash)) return false;
            return true;
        }

        private static UiText Purpose(int index) =>
            new UiText(Purposes[index], UiTextStyle.Title, id: "screen-effect-purpose");

        internal void Observe(MultiplayerSessionSnapshot snapshot)
        {
            if (step != 0 && (!OwnsPair(snapshot) || hostSurface?.IsVisible != true || guestSurface?.IsVisible != true)) Dispose();
        }

        private bool OwnsPair(MultiplayerSessionSnapshot snapshot) =>
            hostPlayer is { IsPresent: true, IsLocal: true } host && guestPlayer is { IsPresent: true, IsLocal: false } guest &&
            activeSession.Equals(snapshot.Id) && Nullable.Equals(snapshot.LocalParticipantId, hostAdmission?.Id) &&
            Nullable.Equals(GalleryRemotePreview.FindGuest(snapshot), guest.Id) &&
            SameAdmission(snapshot, hostAdmission) && SameAdmission(snapshot, guestAdmission) &&
            ReferenceEquals(session.Players.Local, host) && session.Players.TryGet(guest.Id, out var current) &&
            ReferenceEquals(current, guest);

        private static bool SameAdmission(MultiplayerSessionSnapshot snapshot, MultiplayerParticipant? former) =>
            former != null && snapshot.TryGetParticipant(former.Id, out var actual) && actual is { IsConnected: true } &&
            former.LifetimeId.Equals(actual.LifetimeId) && former.PlayerKey.Equals(actual.PlayerKey);

        private void ReleaseEffects()
        {
            foreach (var lease in leases) lease.Dispose();
            leases.Clear();
        }

        public void Dispose()
        {
            step = 0;
            ReleaseEffects();
            guestSurface?.Dispose();
            hostSurface?.Dispose();
            guestSurface = null;
            hostSurface = null;
            guestPlayer = hostPlayer = null;
            guestAdmission = hostAdmission = null;
        }
    }
}
