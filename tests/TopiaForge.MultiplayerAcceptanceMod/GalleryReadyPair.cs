using System;
using TopiaForge.Mods;

namespace TopiaForge.MultiplayerAcceptance
{
    internal sealed class GalleryReadyPair
    {
        private readonly MultiplayerSessionId sessionId;
        private readonly Guid hostLifetime;
        private readonly Guid guestLifetime;

        private GalleryReadyPair(MultiplayerSessionId sessionId, IPlayer host, IPlayer guest,
            Guid hostLifetime, Guid guestLifetime)
        {
            this.sessionId = sessionId;
            Host = host;
            Guest = guest;
            this.hostLifetime = hostLifetime;
            this.guestLifetime = guestLifetime;
        }

        internal IPlayer Host { get; }
        internal IPlayer Guest { get; }

        internal static GalleryReadyPair? Find(IMultiplayerSession session, MultiplayerSessionSnapshot snapshot, IPlayer guest)
        {
            if (!Nullable.Equals(GalleryRemotePreview.FindGuest(snapshot), guest.Id) ||
                snapshot.LocalParticipantId is not { } local ||
                !session.Players.TryGet(local, out var host) || host == null ||
                !snapshot.TryGetParticipant(local, out var hostRow) || hostRow == null ||
                !snapshot.TryGetParticipant(guest.Id, out var guestRow) || guestRow == null)
                return null;

            var pair = new GalleryReadyPair(snapshot.Id, host, guest, hostRow.LifetimeId, guestRow.LifetimeId);
            return pair.Matches(session, session.Snapshot) ? pair : null;
        }

        internal bool Matches(IMultiplayerSession session, MultiplayerSessionSnapshot snapshot) =>
            sessionId.Equals(snapshot.Id) && snapshot.LocalParticipantId is { } local && local.Equals(Host.Id) &&
            Nullable.Equals(GalleryRemotePreview.FindGuest(snapshot), Guest.Id) &&
            Current(session, snapshot, Host, hostLifetime) && Current(session, snapshot, Guest, guestLifetime);

        private static bool Current(IMultiplayerSession session, MultiplayerSessionSnapshot snapshot, IPlayer expected, Guid lifetime) =>
            snapshot.TryGetParticipant(expected.Id, out var row) && row?.IsConnected == true && row.LifetimeId == lifetime &&
            expected.IsPresent && session.Players.TryGet(expected.Id, out var current) && ReferenceEquals(current, expected);
    }
}
