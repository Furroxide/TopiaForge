using TopiaForge.ModManager;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods.Internal;
using TopiaForge.TestSupport;
using static TopiaForge.Mods.Multiplayer.Tests.TransportAssert;

namespace TopiaForge.Mods.Multiplayer.Tests;

internal static partial class RuntimeAdmissionTests
{
    internal static void RunMarkerWire()
    {
        ExactMarkerFrames();
        MarkerRoutesAndRetires();
        MarkerUpdatesKeepTarget();
        RunMarkerBacklog();
        MarkerDetachSurvivesReplicaDeath();
        MarkerScopesSharePackagePool();
        MarkerReceiverKeepsAudienceAndTombstones();
        Console.WriteLine("K3 marker wire passed exact frames, real provider scope and audience, movement cadence and lifetime.");
    }

    private static void MarkerRoutesAndRetires()
    {
        UnityMainThreadGuard.CaptureCurrentThread();
        using var rig = new ControlRig(201, Sandbox);
        long? heldClock = null;
        using var host = new UiDeliveryEndpoint(rig.Host, () => heldClock ?? rig.Network.Now, author: true);
        var old = rig.AddPeer("Previous kit", Sandbox);
        using var previous = new UiDeliveryEndpoint(old, () => rig.Network.Now, author: false);
        OfferUiContract(old, InternalUiPresentationContract.ControlsVersion);
        var peer = rig.AddPeer("Target marker viewer", Sandbox);
        using var guest = new UiDeliveryEndpoint(peer, () => rig.Network.Now, author: false);
        var bystander = rig.AddPeer("Other marker viewer", Sandbox);
        using var other = new UiDeliveryEndpoint(bystander, () => rig.Network.Now, author: false);
        rig.StartHosting(new InternalHostSettings("Marker compatibility", 6));
        rig.JoinAndWait(old);
        rig.JoinAndWait(peer);
        rig.JoinAndWait(bystander);
        var oldTarget = OverlayTarget(rig, host, old);
        var target = OverlayTarget(rig, host, peer);
        _ = OverlayTarget(rig, host, bystander);
        var scene = 1;
        host.Players.Presence.SceneVersion = guest.Players.Presence.SceneVersion = () => scene;
        var marker = UiWorldMarkerRequest.At(new Vec3(12, 3, 5), "Relay", UiGlyph.Signal)
            .WithIdentity(new UiIdentityRef("sky")).WithThroughWalls(true);
        var unavailable = oldTarget.Ui.Markers.Add(marker);
        That(unavailable.ErrorCode == ModErrorCode.Unavailable && unavailable.ErrorMessage == UiPresentationTheme.RequiredIdentityRuntime,
            "A v3 player refuses marker Add before any packet or local marker is created.");
        var hostId = rig.Host.Control.SessionSnapshot.LocalParticipantId!.Value;
        That(host.Directory!.TryGet(hostId, out var own), "The host can address their own display.");
        using var local = MarkerLease(own!.Ui.Markers.Add(marker));
        That(host.Ui.LocalMarkerViews.Count == 1 && guest.Ui.RemoteMarkerViews.Count == 0,
            "Addressing the host uses its separate local marker pool.");
        heldClock = rig.Network.Now;
        using var lease = MarkerLease(target.Ui.Markers.Add(marker));
        That(rig.Run(() => guest.Ui.RemoteMarkerViews.Count == 1) &&
            guest.Ui.RemoteMarkerViews[0].Request.Position == marker.Position &&
            guest.Ui.RemoteMarkerViews[0].Request is { Identity.Id: "sky", ThroughWalls: true } &&
            previous.Ui.RemoteMarkerViews.Count == 0 && other.Ui.RemoteMarkerViews.Count == 0 &&
            host.Ui.LocalMarkerViews.Count == 1,
            "Only the one admitted v4 guest sees the addressed fixed marker.");

        var view = guest.Ui.RemoteMarkerViews[0];
        lease.SetPosition(new Vec3(13, 3, 5));
        lease.SetPosition(new Vec3(14, 3, 5));
        lease.SetPosition(new Vec3(15, 3, 5));
        heldClock += 99_999;
        rig.Run(() => false, maximumMicros: 150_000);
        That(view.Updates == 0, "A fixed marker cannot spend another packet before the full 100 ms cadence.");
        heldClock += 1;
        That(rig.Run(() => view.Updates == 1) && view.Request.Position == new Vec3(15, 3, 5),
            "Exactly one upsert at 100 ms delivers the newest queued position.");
        That(lease.Update(UiWorldMarkerRequest.For(new MarkerEntity(), "Unknown object")).ErrorCode == ModErrorCode.InvalidArgument &&
            view.Request.Position == new Vec3(15, 3, 5), "An unreplicated replacement is refused without changing the active marker.");
        var bytes = AllocationProbe.Measure("resting targeted marker", () => lease.SetPosition(new Vec3(15, 3, 5)),
            frames: 4096, warmups: 128);
        That(bytes == 0, "A resting entity-independent marker pose makes no allocation or wire update.");
        var guestBytes = AllocationProbe.Measure("resting remote marker", guest.Players.Presentation!.ReconcileRemoteMarkers,
            frames: 4096, warmups: 128);
        That(guestBytes == 0 && view.Updates == 1, "A resting received marker allocates nothing and is not republished.");

        var hostObject = new MarkerEntity();
        var guestObject = new MarkerEntity();
        var hostRefs = new MarkerReferences { Entity = hostObject };
        var guestRefs = new MarkerReferences();
        host.Replication.References = hostRefs;
        guest.Replication.References = guestRefs;
        var delayed = UiWorldMarkerRequest.For(hostObject, "Delayed replica");
        using var follower = MarkerLease(target.Ui.Markers.Add(delayed));
        rig.Run(() => false, maximumMicros: 130_000);
        That(guest.Ui.RemoteMarkerViews.Count == 1 && follower.IsAlive, "The reference can wait for its guest-side replica without drawing at the origin.");
        guestRefs.Entity = guestObject;
        That(rig.Run(() => guest.Ui.RemoteMarkerViews.Count == 2) &&
            ReferenceEquals(guest.Ui.RemoteMarkerViews[1].Request.Entity, guestObject),
            "The admitted marker follows the viewer's local replicated copy once it materializes.");
        guestObject.IsAlive = false;
        hostObject.IsAlive = false;
        heldClock += 500_000;
        That(rig.Run(() => !guest.Ui.RemoteMarkerViews[1].IsAlive) && !follower.IsAlive,
            "Despawn retires the viewer's marker and the host lease.");

        scene++;
        heldClock += 1_000_000;
        That(rig.Run(() => !view.IsAlive) && !lease.IsAlive && !local.IsAlive, "A world change retires fixed and local targeted handles.");
        using var fresh = MarkerLease(target.Ui.Markers.Add(marker));
        That(rig.Run(() => guest.Ui.RemoteMarkerViews.Count == 3), "A new marker can be authored for the new world.");
        var active = guest.Ui.RemoteMarkerViews[2];
        That(rig.Host.Control.Kick(target.Id, "End marker stream.").Succeeded &&
            rig.Run(() => !active.IsAlive && !fresh.IsAlive),
            "The exact target incarnation ends on both sides when its channel closes.");
    }

    private static void MarkerUpdatesKeepTarget()
    {
        UnityMainThreadGuard.CaptureCurrentThread();
        using var rig = new ControlRig(206, Sandbox);
        var otherPalette = UiThemePackParser.Parse(System.Text.Encoding.UTF8.GetBytes("""
            {"schema":1,"id":"other-palette","identities":[
                {"id":"orange","name":"Orange","number":1,"color":"#E69F00","pattern":"solid"}]}
            """)).Value!;
        var catalogue = new AdmittedUiCatalogue(null, new Dictionary<string, UiThemeDescriptor> { [otherPalette.Id] = otherPalette });
        using var host = new UiDeliveryEndpoint(rig.Host, () => rig.Network.Now, author: true, catalogue);
        var peer = rig.AddPeer("Marker target mutation viewer", Sandbox);
        using var guest = new UiDeliveryEndpoint(peer, () => rig.Network.Now, author: false);
        rig.StartHosting(new InternalHostSettings("Marker target changes", 4));
        rig.JoinAndWait(peer);
        var target = OverlayTarget(rig, host, peer);
        var original = new MarkerEntity();
        var alternate = new MarkerEntity();
        var replica = new MarkerEntity();
        var otherReplica = new MarkerEntity();
        var references = new MarkerReferences { Entity = original, Alternate = alternate };
        host.Replication.References = references;
        guest.Replication.References = new MarkerReferences { Entity = replica, Alternate = otherReplica };

        var fixedRequest = UiWorldMarkerRequest.At(new Vec3(0, 0, 10), "Fixed");
        var anchoredRequest = UiWorldMarkerRequest.For(original, "Original").WithIdentity(new UiIdentityRef("sky"));
        var moveTo = new Vec3(4, 0, 12);
        using var fixedMarker = MarkerLease(target.Ui.Markers.Add(fixedRequest));
        using var anchoredMarker = MarkerLease(target.Ui.Markers.Add(anchoredRequest));
        That(rig.Run(() => guest.Ui.RemoteMarkerViews.Count == 2), "The fixed and anchored guest markers are initially present.");
        var fixedView = guest.Ui.RemoteMarkerViews[0];
        var anchoredView = guest.Ui.RemoteMarkerViews[1];
        var retarget = UiWorldMarkerRequest.For(alternate, "Alternate");
        That(fixedMarker.Update(UiWorldMarkerRequest.At(moveTo, "Changed")).ErrorCode == ModErrorCode.InvalidArgument &&
            anchoredMarker.Update(retarget).ErrorCode == ModErrorCode.InvalidArgument,
            "Public Update refuses a new fixed position and a different live replicated entity.");
        rig.Run(() => false, maximumMicros: 180_000);
        That(fixedView.Request.Position.Equals(fixedRequest.Position) && fixedView.Request.Label == "Fixed" &&
            ReferenceEquals(anchoredView.Request.Entity, replica) && anchoredView.Request.Label == "Original" &&
            fixedView.Updates == 0 && anchoredView.Updates == 0,
            "Rejected Update sends no patch and keeps both painted targets.");

        That(references.TryCreateRef(alternate, out var wrongTarget), "The alternate has a distinct replicated reference.");
        var signed = rig.Host.Control.UiPresentationPackageDigest(Sandbox.Id)!;
        var envelope = new UiWireEventEnvelope(Sandbox.Id, Convert.FromHexString(signed), null, new byte[32]);
        var forgedRevision = MarkerFrame(target.Id.Value, envelope, 2, retarget, wrongTarget);
        var rejected = guest.Players.Rejected;
        That(host.Players.Channel!.Send(forgedRevision.Segment, InternalSystemTarget.Only(target.Id)).Succeeded &&
            rig.Run(() => guest.Players.Rejected == rejected + 1) && ReferenceEquals(anchoredView.Request.Entity, replica),
            "The authenticated receiver refuses an upsert that substitutes a different entity for an existing marker.");

        That(anchoredMarker.Update(anchoredRequest.WithTone(UiTone.Accent)).Succeeded &&
            rig.Run(() => anchoredView.Request.Tone == UiTone.Accent), "An appearance update retains the anchor.");
        That(UiIdentityPresentation.Resolve(anchoredRequest.Identity, otherPalette) == null &&
            host.Ui.Themes.UseTheme(new UiThemeRef(otherPalette.Id)).Succeeded,
            "The author can select a replacement palette that has none of the retained marker's identity.");
        fixedMarker.SetPosition(moveTo);
        anchoredMarker.SetPosition(moveTo);
        That(rig.Run(() => fixedView.Request.Position.Equals(moveTo) && anchoredView.Request.Position.Equals(moveTo) &&
            anchoredView.Request.Entity == null) && anchoredView.Request.Tone == UiTone.Accent &&
            anchoredView.Request.Identity?.Id == "sky" && !anchoredView.Presentation.HasDeclaredTheme,
            "SetPosition moves the fixed marker and detaches the anchored marker while retaining its appearance.");

        var hostId = rig.Host.Control.SessionSnapshot.LocalParticipantId!.Value;
        That(host.Directory!.TryGet(hostId, out var own), "The host can address its own current view.");
        using var local = MarkerLease(own!.Ui.Markers.Add(anchoredRequest));
        local.SetPosition(moveTo);
        var localView = host.Ui.LocalMarkerViews[0];
        That(localView.Request.Entity == null && localView.Request.Position.Equals(moveTo),
            "Targeted local SetPosition invokes the native movement contract instead of the appearance Update.");
    }

    private static void MarkerScopesSharePackagePool()
    {
        UnityMainThreadGuard.CaptureCurrentThread();
        using var rig = new ControlRig(202, Sandbox);
        using var host = new UiDeliveryEndpoint(rig.Host, () => rig.Network.Now, author: true);
        var peer = rig.AddPeer("Pool viewer", Sandbox);
        using var guest = new UiDeliveryEndpoint(peer, () => rig.Network.Now, author: false);
        rig.StartHosting(new InternalHostSettings("Scoped marker pool", 4));
        rig.JoinAndWait(peer);
        var player = OverlayTarget(rig, host, peer);
        using var first = new ScopeAuthor(rig, host, Sandbox.Id);
        using var second = new ScopeAuthor(rig, host, Sandbox.Id);
        var author = first.Target(player.Id).Markers;
        var independentScope = second.Target(player.Id).Markers;
        var request = UiWorldMarkerRequest.At(new Vec3(4, 0, 90), "Cache");
        for (var index = 0; index < 32; index++)
            _ = MarkerLease((index % 2 == 0 ? author : independentScope).Add(request));
        That(rig.Run(() => guest.Ui.RemoteMarkerViews.Count == 32), "Exactly 32 markers fit across two author scopes.");
        var full = author.Add(request);
        That(full.ErrorCode == ModErrorCode.RateLimited && full.ErrorMessage.Contains("marker limit", StringComparison.Ordinal),
            "The marker pool belongs to the package and target rather than the current author scope.");
        var rejected = guest.Players.Rejected;
        first.Dispose();
        var retired = rig.Run(() => guest.Ui.RemoteMarkerViews.Count(view => view.IsAlive) == 16);
        var live = guest.Ui.RemoteMarkerViews.Count(view => view.IsAlive);
        That(retired && guest.Players.Rejected == rejected,
            $"Stopping a scope retires only its markers within the shared package pool. Live {live}, rejected {guest.Players.Rejected - rejected}.");
        rig.Run(() => false, maximumMicros: 50_000);
        using var extra = MarkerLease(independentScope.Add(request));
        That(rig.Run(() => guest.Ui.RemoteMarkerViews.Count == 33),
            "An authored marker may reuse retired capacity without reusing its wire identity.");
    }

    private static void MarkerReceiverKeepsAudienceAndTombstones()
    {
        UnityMainThreadGuard.CaptureCurrentThread();
        using var rig = new ControlRig(203, Sandbox);
        using var host = new UiDeliveryEndpoint(rig.Host, () => rig.Network.Now, author: true);
        var peer = rig.AddPeer("Marker authentication viewer", Sandbox);
        using var guest = new UiDeliveryEndpoint(peer, () => rig.Network.Now, author: false);
        rig.StartHosting(new InternalHostSettings("Marker authenticated audience", 4));
        rig.JoinAndWait(peer);
        var player = OverlayTarget(rig, host, peer);
        var signed = rig.Host.Control.UiPresentationPackageDigest(Sandbox.Id)!;
        var envelope = new UiWireEventEnvelope(Sandbox.Id, Convert.FromHexString(signed), null, new byte[32]);
        var badDigest = new UiWireEventEnvelope(Sandbox.Id, new byte[32], null, new byte[32]);
        var request = UiWorldMarkerRequest.At(new Vec3(0, 0, 70), "Antenna");
        var channel = host.Players.Channel!;
        var destination = InternalSystemTarget.Only(player.Id);

        Reject(MarkerFrame("wrong-recipient", envelope, 1, request));
        Reject(MarkerFrame(player.Id.Value, badDigest, 1, request));
        That(channel.Send(MarkerFrame(player.Id.Value, envelope, 1, request).Segment, destination).Succeeded &&
            rig.Run(() => guest.Ui.RemoteMarkerViews.Count == 1),
            "The matching current recipient and signed package may introduce a live marker.");
        That(channel.Send(MarkerFrame(player.Id.Value, envelope, 1, null).Segment, destination).Succeeded &&
            rig.Run(() => !guest.Ui.RemoteMarkerViews[0].IsAlive), "The remove event retires exactly its addressed marker.");
        Reject(MarkerFrame(player.Id.Value, envelope, 1, request));
        That(guest.Ui.RemoteMarkerViews.Count == 1, "Reusing a removed marker id cannot resurrect an old marker.");
        That(channel.Send(MarkerFrame(player.Id.Value, envelope, 2, request).Segment, destination).Succeeded &&
            rig.Run(() => guest.Ui.RemoteMarkerViews.Count == 2 && guest.Ui.RemoteMarkerViews[1].IsAlive),
            "The next id starts a new marker without reviving a closed one.");

        void Reject(WorldWireWriter packet)
        {
            var before = guest.Players.Rejected;
            That(channel.Send(packet.Segment, destination).Succeeded && rig.Run(() => guest.Players.Rejected == before + 1),
                "An inadmissible marker frame is rejected on the actual receiving route.");
        }
    }

    private static IUiWorldMarker MarkerLease(OperationResult<IUiWorldMarker> result) =>
        result.Value ?? throw new InvalidOperationException(result.ErrorCode + " " + result.ErrorMessage);

    private static WorldWireWriter MarkerFrame(string audience, UiWireEventEnvelope envelope, ulong marker,
        UiWorldMarkerRequest? request, InternalNetRef target = default, ReadOnlySpan<byte> imageDigest = default)
    {
        var writer = new WorldWireWriter(2304);
        writer.Begin(request == null ? UiMarkerDelivery.RemoveKind : UiMarkerDelivery.UpsertKind);
        writer.WriteString(string.Empty);
        writer.WriteString(audience);
        if (request == null) UiWireCodec.WriteMarkerRemove(writer, envelope, marker);
        else UiWireCodec.WriteMarkerUpsert(writer, envelope, marker, request, target, imageDigest);
        return writer;
    }

    private sealed class MarkerReferences : IMultiplayerReferenceSource
    {
        internal MarkerEntity? Entity, Alternate;
        private static readonly InternalNetRef Reference = new(InternalNetRefKind.Entity, "scene relay");
        private static readonly InternalNetRef AlternateReference = new(InternalNetRefKind.Entity, "alternate relay");

        public bool TryCreateRef(IEntity entity, out InternalNetRef reference)
        {
            reference = ReferenceEquals(Entity, entity) ? Reference : ReferenceEquals(Alternate, entity) ? AlternateReference : default;
            return reference.IsSpecified;
        }

        public bool TryResolveRef(InternalNetRef reference, out IEntity? entity)
        {
            entity = Reference.Equals(reference) ? Entity : AlternateReference.Equals(reference) ? Alternate : null;
            return entity != null;
        }
    }

    private sealed class MarkerEntity : IEntity
    {
        public string Id => "local-marker-replica";
        public string Name => "Relay";
        public bool IsAlive { get; set; } = true;
        public Vec3 Position => new(0, 0, 40);
    }
}
