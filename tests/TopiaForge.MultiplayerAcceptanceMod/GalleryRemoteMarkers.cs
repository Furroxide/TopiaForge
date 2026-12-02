using System;
using TopiaForge.Mods;

namespace TopiaForge.MultiplayerAcceptance
{
    /// <summary>Runs a fixed marker exercise on exactly one authenticated listen pair.</summary>
    internal sealed class GalleryRemoteMarkers : IDisposable
    {
        internal const string OptInFile = "gallery-remote-preview-markers-only.enabled";
        private readonly IModContext context;
        private readonly IMultiplayerSession session;
        private IUiWorldMarker? local;
        private IUiWorldMarker? remote;
        private IPlayer? viewer;
        private MultiplayerSessionId sessionId;
        private int step;

        internal GalleryRemoteMarkers(IModContext context, IMultiplayerSession session)
        {
            this.context = context;
            this.session = session;
        }

        internal void ShowNext(MultiplayerSessionSnapshot snapshot, IPlayer guest)
        {
            if (!OwnsPair(snapshot, guest)) return;
            if (step == 2)
            {
                Close();
                context.Logger.Info("Retired both Gallery marker leases.");
                return;
            }

            var request = step == 0 ? FixedRequest(guest) : AvatarRequest(snapshot);
            if (request == null)
            {
                context.Logger.Warn("The Gallery marker anchor could not be resolved.");
                return;
            }

            if (step == 1)
            {
                var refused = guest.Ui.Markers.Add(request.WithThroughWalls(true));
                if (refused.Value != null) refused.Value.Dispose();
                if (refused.ErrorCode != ModErrorCode.InvalidArgument)
                {
                    context.Logger.Warn("The Gallery avatar marker did not return InvalidArgument for a through-wall request.");
                    return;
                }
            }

            DisposeMarkers();
            var opened = context.Ui.Markers.Add(request);
            if (!opened.TryGetValue(out var hostMarker))
            {
                context.Logger.Warn("The local Gallery marker was refused (" + opened.ErrorCode + ").");
                return;
            }

            var paired = guest.Ui.Markers.Add(request);
            if (!paired.TryGetValue(out var guestMarker))
            {
                hostMarker.Dispose();
                context.Logger.Warn("The addressed Gallery marker was refused (" + paired.ErrorCode + ").");
                return;
            }

            var current = session.Snapshot;
            if (!OwnsPair(current, guest) || !snapshot.Id.Equals(current.Id))
            {
                try { guestMarker.Dispose(); }
                finally { hostMarker.Dispose(); }
                return;
            }

            local = hostMarker;
            remote = guestMarker;
            viewer = guest;
            sessionId = snapshot.Id;
            step++;
            context.Logger.Info(step == 1 ? "Published the Gallery fixed marker." : "Published the Gallery avatar marker.");
        }

        internal void Observe(MultiplayerSessionSnapshot snapshot)
        {
            if (viewer != null && (!sessionId.Equals(snapshot.Id) || !OwnsPair(snapshot, viewer))) Close();
        }

        private bool OwnsPair(MultiplayerSessionSnapshot snapshot, IPlayer guest) =>
            GalleryRemotePreview.FindGuest(snapshot) is ParticipantId id && id.Equals(guest.Id) && guest.IsPresent &&
            session.Players.TryGet(id, out var current) && ReferenceEquals(current, guest);

        private static UiWorldMarkerRequest? FixedRequest(IPlayer guest)
        {
            if (!guest.TryGetSnapshot(out var pose) || pose == null) return null;
            var anchor = pose.AimRay.GetPoint(20f);
            return UiWorldMarkerRequest.At(anchor, "Gallery relay", UiGlyph.Signal).WithTone(UiTone.Accent)
                .WithIdentity(new UiIdentityRef("sky")).WithThroughWalls(true);
        }

        private UiWorldMarkerRequest? AvatarRequest(MultiplayerSessionSnapshot snapshot)
        {
            if (snapshot.LocalParticipantId is not ParticipantId hostId || !session.Players.TryGet(hostId, out var host) ||
                host?.Entity is not { IsAlive: true } entity || !host.TryGetSnapshot(out _)) return null;
            return UiWorldMarkerRequest.For(entity, "Gallery avatar", UiGlyph.Flag).WithIdentity(new UiIdentityRef("orange"));
        }

        public void Dispose() => Close();

        private void Close()
        {
            step = 0;
            viewer = null;
            sessionId = default;
            DisposeMarkers();
        }

        private void DisposeMarkers()
        {
            var host = local;
            var guest = remote;
            local = null;
            remote = null;
            try { host?.Dispose(); }
            finally { guest?.Dispose(); }
        }
    }
}
