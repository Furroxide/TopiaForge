using System;
using System.Collections.Generic;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;

namespace TopiaForge.ModManager
{
    internal sealed partial class MultiplayerPresentation
    {
        private readonly Dictionary<string, ReceivedMarkerOwner> markerOwners =
            new Dictionary<string, ReceivedMarkerOwner>(StringComparer.Ordinal);

        // The FIFO contains one latest revision per admitted marker. Reliable closures retire the entry immediately.
        private readonly LinkedList<DeferredMarker> deferredMarkers = new LinkedList<DeferredMarker>();

        private bool ReceiveMarkerEvent(byte kind, WorldWireReader reader)
        {
            var bytes = reader.Remaining;
            if (bytes == 0) return false;
            var audience = UiNodeWireCodec.Text(reader, 128);
            if (audience.Length == 0 || audience != players.Snapshot?.LocalParticipantId?.Value) return false;
            if (kind == UiMarkerDelivery.RemoveKind)
            {
                var closed = UiWireCodec.ReadMarkerRemove(reader, out var retired);
                if (!players.AuthenticateUiPackage(retired.OwnerPackageId, retired.PackageDigest.Span, out _)) return false;
                var closingOwner = MarkerOwner(retired.OwnerPackageId);
                closingOwner.HighWater = Math.Max(closingOwner.HighWater, closed);
                var closedIndex = closingOwner.Find(closed);
                // The authenticated sender already counted the retirement. It must release state even when paint is deferred.
                if (closedIndex >= 0) RetireMarker(closingOwner, closedIndex);
                return true;
            }

            var request = UiWireCodec.ReadMarkerUpsert(reader, out var envelope, out var id, out var target, out var imageDigest);
            if (!players.AuthenticateUiPackage(envelope.OwnerPackageId, envelope.PackageDigest.Span, out var package)) return false;
            var catalogue = package?.Manifest.AdmittedUi;
            var declared = UiPresentationTheme.ViewerTheme(envelope.ThemeId, envelope.DescriptorDigest.Span, catalogue);
            if (request.Identity != null && (envelope.ThemeId == null || declared != null) &&
                UiIdentityPresentation.Resolve(request.Identity, declared ?? UiThemePackParser.Default) == null) return false;
            if (request.Image is { } image && catalogue != null && catalogue.TryGet(image.PackId, out var pack) &&
                pack.Digest.Span.SequenceEqual(imageDigest.Span) && UiImageProjection.Find(pack, image.ImageId)?.IsMask != true) return false;

            var owner = MarkerOwner(envelope.OwnerPackageId);
            var index = owner.Find(id);
            if (index < 0 && (id <= owner.HighWater || owner.Active.Count == UiWorldMarkerProjection.MaximumMarkers)) return false;
            var scene = players.MarkerScene;
            var marker = index < 0 ? new ReceivedMarker(id, scene) : owner.Active[index];
            if (marker.Scene != scene || (index >= 0 && target.IsSpecified && !marker.AdmittedTarget.Equals(target)))
                return false;
            DropDeadMarkerView(marker);
            if (marker.LostView && target.IsSpecified) return false;

            var candidate = new MarkerRevision(request, target, new UiMarkerPresentation(declared, catalogue,
                envelope.ThemeId != null, imageDigest));
            if (deferredMarkers.Count != 0 || !TryTakeMarkerBudget(bytes))
            {
                var deferred = new DeferredMarker(owner, marker, candidate, bytes);
                if (marker.Deferred is { } existing) existing.Value = deferred;
                else marker.Deferred = deferredMarkers.AddLast(deferred);
            }
            else if (!ApplyMarker(marker, candidate)) return false;

            marker.AdmittedTarget = target;
            if (index < 0)
            {
                owner.HighWater = id;
                owner.Active.Add(marker);
            }

            return true;
        }

        private bool TryTakeMarkerBudget(int bytes)
        {
            var now = Now;
            if (incomingCount.MicrosUntilAvailable(now) != 0 || incomingBytes.MicrosUntilAvailable(now, bytes) != 0)
                return false;
            incomingCount.TryTake(now);
            incomingBytes.TryTake(now, bytes);
            return true;
        }

        private void DrainDeferredMarkers()
        {
            while (deferredMarkers.First is { } next)
            {
                var deferred = next.Value;
                if (!TryTakeMarkerBudget(deferred.Bytes)) return;

                var marker = deferred.Marker;
                CancelDeferredMarker(marker);
                try
                {
                    if (ApplyMarker(marker, deferred.Revision)) continue;
                }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }

                players.RejectDeferredMarker();
                if (marker.View == null && marker.Pending == null && !marker.LostView) deferred.Owner.Active.Remove(marker);
            }
        }

        private void CancelDeferredMarker(ReceivedMarker marker)
        {
            if (marker.Deferred is not { } node) return;
            deferredMarkers.Remove(node);
            marker.Deferred = null;
        }

        private void RetireMarker(ReceivedMarkerOwner owner, int index)
        {
            var marker = owner.Active[index];
            owner.Active.RemoveAt(index);
            CancelDeferredMarker(marker);
            marker.View?.Dispose();
        }

        private void DropDeadMarkerView(ReceivedMarker marker)
        {
            if (marker.View is not { IsAlive: false } view) return;
            marker.View = null;
            marker.LostView = true;
            view.Dispose();
            // Replication can retire the old entity ahead of a paced fixed-position revision.
            if (marker.Pending is { Target.IsSpecified: true }) marker.Pending = null;
            if (marker.Deferred is { Value.Revision.Target.IsSpecified: true }) CancelDeferredMarker(marker);
        }

        private bool ApplyMarker(ReceivedMarker marker, in MarkerRevision revision)
        {
            var request = revision.Request;
            var avatar = revision.Target.Kind == InternalNetRefKind.Player;
            if (revision.Target.IsSpecified)
            {
                // World replication can materialize the local copy after this ordered presentation message.
                if (players.PresentationReferences?.TryResolveRef(revision.Target, out var entity) != true || entity?.IsAlive != true)
                {
                    marker.Pending = revision;
                    return true;
                }
                request = request.WithEntity(entity);
            }

            if (!UiWorldMarkerProjection.IsValidTarget(request, avatar)) return false;
            if (marker.View is { } view)
            {
                if (!view.Update(request, revision.Presentation, avatar).Succeeded) return false;
            }
            else
            {
                if (Receiver.Ui is not IRemoteUiMarkerReceiver sink ||
                    !sink.AddRemoteMarker(request, revision.Presentation, avatar).TryGetValue(out var created)) return false;
                marker.View = created;
            }
            marker.Pending = null;
            return true;
        }

        internal void ReconcileRemoteMarkers()
        {
            if (markerOwners.Count == 0) return;
            var scene = players.MarkerScene;
            foreach (var owner in markerOwners.Values)
            {
                for (var index = owner.Active.Count - 1; index >= 0; index--)
                {
                    var marker = owner.Active[index];
                    if (marker.Scene != scene)
                    {
                        RetireMarker(owner, index);
                        continue;
                    }
                    DropDeadMarkerView(marker);
                    if (marker.Deferred == null && marker.Pending is { } pending &&
                        !ApplyMarker(marker, pending) && marker.View == null && !marker.LostView)
                        RetireMarker(owner, index);
                }
            }
            DrainDeferredMarkers();
        }

        private ReceivedMarkerOwner MarkerOwner(string ownerId)
        {
            if (!markerOwners.TryGetValue(ownerId, out var owner))
                markerOwners.Add(ownerId, owner = new ReceivedMarkerOwner());
            return owner;
        }

        private void ResetRemoteMarkers()
        {
            foreach (var owner in markerOwners.Values)
                foreach (var marker in owner.Active) marker.View?.Dispose();
            markerOwners.Clear();
            deferredMarkers.Clear();
        }

        private readonly struct DeferredMarker
        {
            internal DeferredMarker(ReceivedMarkerOwner owner, ReceivedMarker marker, MarkerRevision revision, int bytes)
            {
                Owner = owner;
                Marker = marker;
                Revision = revision;
                Bytes = bytes;
            }

            internal ReceivedMarkerOwner Owner { get; }
            internal ReceivedMarker Marker { get; }
            internal MarkerRevision Revision { get; }
            internal int Bytes { get; }
        }

        private sealed class ReceivedMarkerOwner
        {
            internal readonly List<ReceivedMarker> Active = new List<ReceivedMarker>();
            internal ulong HighWater;

            internal int Find(ulong id)
            {
                for (var index = 0; index < Active.Count; index++)
                    if (Active[index].Id == id) return index;
                return -1;
            }
        }

        private sealed class ReceivedMarker
        {
            internal ReceivedMarker(ulong id, int scene)
            {
                Id = id;
                Scene = scene;
            }

            internal readonly ulong Id;
            internal readonly int Scene;
            internal InternalNetRef AdmittedTarget;
            internal bool LostView;
            internal LinkedListNode<DeferredMarker>? Deferred;
            internal IRemoteUiWorldMarker? View;
            internal MarkerRevision? Pending;
        }

        private readonly struct MarkerRevision
        {
            internal MarkerRevision(UiWorldMarkerRequest request, InternalNetRef target, UiMarkerPresentation presentation)
            {
                Request = request;
                Target = target;
                Presentation = presentation;
            }

            internal UiWorldMarkerRequest Request { get; }
            internal InternalNetRef Target { get; }
            internal UiMarkerPresentation Presentation { get; }
        }
    }
}
