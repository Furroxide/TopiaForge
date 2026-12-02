using System;
using System.Collections.Generic;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;

namespace TopiaForge.ModManager
{
    internal sealed partial class MultiplayerPlayers
    {
        private static readonly OperationResult<bool> MarkerTargetInvalid = OperationResult<bool>.Failure(ModErrorCode.InvalidArgument,
            "A player marker needs a live replicated entity, and a player avatar must respect walls.");
        private static readonly OperationResult<bool> MarkerRetargeted = OperationResult<bool>.Failure(ModErrorCode.InvalidArgument,
            "Update must keep the world marker's target. Use SetPosition to move it.");
        private static readonly OperationResult<bool> MarkerIdentityInvalid = OperationResult<bool>.Failure(ModErrorCode.InvalidArgument,
            "The selected theme does not declare this marker's identity.");
        private static readonly OperationResult<bool> MarkerMaskInvalid = OperationResult<bool>.Failure(ModErrorCode.InvalidArgument,
            "A world marker image must be a package-owned mask.");
        private static readonly OperationResult<IUiWorldMarker> MarkerPoolFull = OperationResult<IUiWorldMarker>.Failure(
            ModErrorCode.RateLimited, "This package already reached the marker limit for this player.");

        private readonly List<TargetedMarker> targetedMarkers = new List<TargetedMarker>();
        private ulong lastTargetedMarkerId;

        internal MultiplayerReplication? PresentationReferences { get; set; }
        internal int MarkerScene => Presence.SceneVersion?.Invoke() ?? 0;

        internal void RejectDeferredMarker() => Rejected++;

        internal OperationResult<IUiWorldMarker> AddTargetedMarker(PlayerContext context, ParticipantId peer,
            UiWorldMarkerRequest request)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            var refused = CheckUi<IUiWorldMarker>(context, peer);
            if (refused != null) return refused;
            var local = IsLocal(peer);
            var stream = local ? 0 : Channel?.GetGeneration(peer) ?? 0;
            if (!local)
            {
                if (!context.Networked) return Unshared<IUiWorldMarker>();
                if (stream == 0 || !SupportsUiVersion(peer, UiWireCodec.IdentityContractVersion))
                    return RejectMarker(UiPresentationTheme.UnsupportedVersion(UiWireCodec.IdentityContractVersion));
            }
            if (!MarkerTarget(request, out var targetRef)) return RejectMarker(MarkerTargetInvalid);
            if (Snapshot?.Id is not { IsValid: true } session) return Gone<IUiWorldMarker>();

            var count = 0;
            for (var index = 0; index < targetedMarkers.Count; index++)
            {
                var marker = targetedMarkers[index];
                if (marker.Context.Mod == context.Mod && marker.Peer.Equals(peer) && RouteIsCurrent(marker) &&
                    (marker.Local == null || marker.IsAlive)) count++;
            }
            if (count >= UiWorldMarkerProjection.MaximumMarkers) return MarkerPoolFull;
            var player = Target(context, peer);
            var scene = MarkerScene;
            if (local)
            {
                if (context.UiService is not IUiLocalMarkerOrigin origin)
                    return UnavailableUiWorldMarkers.Instance.Add(request);
                var opened = origin.AddTargetedLocalMarker(request);
                if (!opened.TryGetValue(out var view)) return opened;
                var localMarker = new TargetedMarker(this, context, player, session, scene, stream, id: 0, request, view);
                targetedMarkers.Add(localMarker);
                return OperationResult<IUiWorldMarker>.Success(localMarker);
            }

            if (lastTargetedMarkerId == ulong.MaxValue || Presentation == null)
                return PlayerDirectory.Unavailable<IUiWorldMarker>();
            var staged = StageMarker(context, request, targetRef, out var publication);
            if (!staged.Succeeded) return RejectMarker(staged);
            var id = lastTargetedMarkerId + 1;
            var sent = SendMarker(peer, id, publication, remove: false);
            if (!sent.Succeeded) return RejectMarker(sent);
            lastTargetedMarkerId = id;
            var remote = new TargetedMarker(this, context, player, session, scene, stream, id, request, local: null)
            {
                Publication = publication,
                NextSend = Now + UiMarkerDelivery.MinimumUpdateInterval,
            };
            targetedMarkers.Add(remote);
            return OperationResult<IUiWorldMarker>.Success(remote);
        }

        private bool MarkerTarget(UiWorldMarkerRequest request, out InternalNetRef reference)
        {
            reference = default;
            if (request.Entity is not { } entity) return true;
            return entity.IsAlive && PresentationReferences?.TryCreateRef(entity, out reference) == true &&
                UiWorldMarkerProjection.IsValidTarget(request, reference.Kind == InternalNetRefKind.Player);
        }

        private OperationResult<bool> StageMarker(PlayerContext context, UiWorldMarkerRequest request, InternalNetRef target,
            out MarkerPublication publication)
        {
            publication = default;
            var scope = (context.UiService as IUiPresentationThemeSource)?.PresentationThemeScope;
            UiThemeDescriptor? declared = null;
            if (scope != null && !scope.TryDescribe((UiThemeRef?)null, out declared))
                return UiPresentationTheme.UnknownTheme;
            if (request.Identity != null && UiIdentityPresentation.Resolve(request.Identity, declared ?? UiThemePackParser.Default) == null)
                return MarkerIdentityInvalid;

            ReadOnlyMemory<byte> imageDigest = default;
            if (request.Image is { } image)
            {
                if (scope == null || !scope.TryDescribe(image.PackId, out var pack) || pack == null ||
                    UiImageProjection.Find(pack, image.ImageId)?.IsMask != true)
                    return MarkerMaskInvalid;
                imageDigest = pack.Digest;
            }

            if (!TryOutgoingUiDigest(context.Mod, requireSignedRoster: true, out var digest))
                return UiPresentationTheme.UnadmittedPackage;
            var envelope = UiPresentationTheme.EventEnvelope(context.Mod, digest!, declared);
            publication = new MarkerPublication(request, target, envelope, imageDigest);
            return UiPresentationTheme.Allowed;
        }

        // An author can release its private player directory while the authenticated recipient still needs a remove.
        private bool RouteIsCurrent(TargetedMarker marker) => marker.Session.Equals(Snapshot?.Id ?? default) &&
            (marker.Local != null ? IsLocal(marker.Peer) : Channel?.GetGeneration(marker.Peer) == marker.Stream);

        private OperationResult<bool> UpdateTargetedMarker(TargetedMarker marker, UiWorldMarkerRequest request)
        {
            UnityMainThreadGuard.AssertCurrent();
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (!marker.IsAlive) return Gone<bool>();
            if (ReferenceEquals(request, marker.Request)) return UiPresentationTheme.Allowed;
            if (!ReferenceEquals(request.Entity, marker.Request.Entity) ||
                (request.Entity == null && !request.Position.Equals(marker.Request.Position))) return MarkerRetargeted;
            if (marker.Local == null && !SupportsUiVersion(marker.Peer, UiWireCodec.IdentityContractVersion))
                return UiPresentationTheme.UnsupportedVersion(UiWireCodec.IdentityContractVersion);
            if (!MarkerTarget(request, out var target)) return MarkerTargetInvalid;
            if (marker.Local is { } view)
            {
                var result = view.Update(request);
                if (result.Succeeded) marker.Request = request;
                return result;
            }

            var staged = StageMarker(marker.Context, request, target, out var publication);
            if (!staged.Succeeded) return staged;
            marker.Request = request;
            marker.Publication = publication;
            marker.Dirty = true;
            return UiPresentationTheme.Allowed;
        }

        private OperationResult<bool> SendMarker(ParticipantId peer, ulong id, in MarkerPublication publication, bool remove)
        {
            if (Presentation == null) return PlayerDirectory.Unavailable<bool>();
            Begin(remove ? UiMarkerDelivery.RemoveKind : UiMarkerDelivery.UpsertKind, string.Empty);
            Writer.WriteString(peer.Value);
            if (remove) UiWireCodec.WriteMarkerRemove(Writer, publication.Envelope, id);
            else UiWireCodec.WriteMarkerUpsert(Writer, publication.Envelope, id, publication.Request, publication.Target,
                publication.ImageDigest.Span);
            return Presentation.SendEvent(peer, Writer.Segment);
        }

        private void ReconcileTargetedMarkers()
        {
            for (var index = targetedMarkers.Count - 1; index >= 0; index--)
            {
                var marker = targetedMarkers[index];
                if (!RouteIsCurrent(marker))
                {
                    marker.Dispose();
                    targetedMarkers.RemoveAt(index);
                    continue;
                }

                if (!marker.IsAlive)
                {
                    marker.Dispose();
                    if (marker.Local != null || SendMarker(marker.Peer, marker.Id, marker.Publication, remove: true).Succeeded)
                        targetedMarkers.RemoveAt(index);
                    continue;
                }

                if (!marker.Dirty || Now < marker.NextSend) continue;
                if (!SendMarker(marker.Peer, marker.Id, marker.Publication, remove: false).Succeeded) continue;
                marker.NextSend = Now + UiMarkerDelivery.MinimumUpdateInterval;
                marker.Dirty = false;
            }
        }

        private void ReleaseTargetedMarkers(PlayerContext context)
        {
            foreach (var marker in targetedMarkers)
                if (ReferenceEquals(marker.Context, context)) marker.Dispose();
        }

        private void ResetTargetedMarkers()
        {
            foreach (var marker in targetedMarkers) marker.Dispose();
            targetedMarkers.Clear();
            lastTargetedMarkerId = 0;
        }

        private static OperationResult<IUiWorldMarker> RejectMarker(OperationResult<bool> refused) =>
            OperationResult<IUiWorldMarker>.Failure(refused.ErrorCode, refused.ErrorMessage);

        private readonly struct MarkerPublication
        {
            internal MarkerPublication(UiWorldMarkerRequest request, InternalNetRef target, UiWireEventEnvelope envelope,
                ReadOnlyMemory<byte> imageDigest)
            {
                Request = request;
                Target = target;
                Envelope = envelope;
                ImageDigest = imageDigest;
            }

            internal UiWorldMarkerRequest Request { get; }
            internal InternalNetRef Target { get; }
            internal UiWireEventEnvelope Envelope { get; }
            internal ReadOnlyMemory<byte> ImageDigest { get; }
        }

        private sealed class TargetedMarker : IUiWorldMarker
        {
            private readonly MultiplayerPlayers runtime;
            internal readonly PlayerContext Context;
            internal readonly IPlayer Player;
            internal readonly MultiplayerSessionId Session;
            internal readonly int Scene;
            internal readonly ulong Stream;
            internal readonly ulong Id;
            internal readonly IUiWorldMarker? Local;
            internal UiWorldMarkerRequest Request;
            internal MarkerPublication Publication;
            internal long NextSend;
            internal bool Dirty;
            private bool disposed;

            internal TargetedMarker(MultiplayerPlayers runtime, PlayerContext context, IPlayer player, MultiplayerSessionId session,
                int scene, ulong stream, ulong id, UiWorldMarkerRequest request, IUiWorldMarker? local)
            {
                this.runtime = runtime;
                Context = context;
                Player = player;
                Session = session;
                Scene = scene;
                Stream = stream;
                Id = id;
                Local = local;
                Request = request;
            }

            internal ParticipantId Peer => Player.Id;
            public bool IsAlive => !disposed && !Context.Lifetime.IsStopping && Player.IsPresent && Scene == runtime.MarkerScene &&
                Request.Entity?.IsAlive != false && Local?.IsAlive != false && runtime.RouteIsCurrent(this);

            public OperationResult<bool> Update(UiWorldMarkerRequest request) => runtime.UpdateTargetedMarker(this, request);

            public void SetPosition(Vec3 position)
            {
                UnityMainThreadGuard.AssertCurrent();
                if (!IsAlive) return;
                var request = Request.WithPosition(position);
                if (ReferenceEquals(request, Request)) return;
                if (Local is { } view) view.SetPosition(position);
                else
                {
                    if (!runtime.SupportsUiVersion(Peer, UiWireCodec.IdentityContractVersion)) return;
                    // Movement preserves the exact admitted paint and detaches any entity reference.
                    Publication = new MarkerPublication(request, default, Publication.Envelope, Publication.ImageDigest);
                    Dirty = true;
                }
                Request = request;
            }

            public void Dispose()
            {
                UnityMainThreadGuard.AssertCurrent();
                if (disposed) return;
                disposed = true;
                Local?.Dispose();
            }
        }
    }
}
