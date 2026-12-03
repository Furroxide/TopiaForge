using TopiaForge.ModManager;
using TopiaForge.Mods.Internal;
using static TopiaForge.Mods.Multiplayer.Tests.TransportAssert;

namespace TopiaForge.Mods.Multiplayer.Tests;

internal static partial class RuntimeAdmissionTests
{
    private static void NametagsRetireTheirExactParticipants()
    {
        using var rig = new ControlRig(237, Sandbox);
        using var host = new ScreenEffectEndpoint(rig.Host, () => rig.Network.Now);
        var recipientPeer = rig.AddPeer("Viewer", Sandbox);
        using var recipient = new ScreenEffectEndpoint(recipientPeer, () => rig.Network.Now);
        var subjectPeer = rig.AddPeer("Subject", Sandbox);
        using var subject = new ScreenEffectEndpoint(subjectPeer, () => rig.Network.Now);
        rig.StartHosting(new InternalHostSettings("Name-tag incarnations", 7));
        rig.JoinAndWait(recipientPeer);
        rig.JoinAndWait(subjectPeer);
        That(rig.Run(() => recipient.Views.ReadyToDraw && subject.Views.ReadyToDraw), "Both authenticated ports receive the settled view.");

        var local = host.Player(rig.Host);
        var viewer = host.Player(recipientPeer);
        var target = host.Player(subjectPeer);
        var subjectAdmission = NametagRow(rig.Host, target.Id);
        using var heldShade = NeedEffectLease(viewer.Nametags.Hide([target]));
        using var heldDecoration = NeedEffectLease(viewer.Nametags.Decorate(target, new NametagDecoration("Old scout")));
        using var followers = NeedEffectLease(new[] { local, viewer }.Nametags().Hide());
        That(rig.Run(() => recipient.Views.ReadNametag(target.Id).HiddenByLease) &&
            host.Views.ReadNametag(target.Id).HiddenByLease && !subject.Views.ReadNametag(viewer.Id).HiddenByLease,
            "Following all other players grants a separate seat to each explicitly addressed viewer.");

        var latePeer = rig.AddPeer("New player", Sandbox);
        using var late = new ScreenEffectEndpoint(latePeer, () => rig.Network.Now);
        rig.JoinAndWait(latePeer);
        var outsider = host.Player(latePeer);
        That(rig.Run(() => late.Views.ReadyToDraw && recipient.Views.ReadNametag(outsider.Id).HiddenByLease) &&
            host.Views.ReadNametag(outsider.Id).HiddenByLease &&
            !late.Views.ReadNametag(viewer.Id).HiddenByLease && !recipient.Views.ReadNametag(viewer.Id).HiddenByLease,
            "A null target set follows later joiners without adding them to the audience or hiding the viewer's own tag.");
        subjectPeer.Control.Leave();
        That(rig.Run(() => !Connected(rig.Host, target.Id)) &&
            viewer.Nametags.Decorate(target, new NametagDecoration("Departed")).ErrorCode == ModErrorCode.NotFound,
            "A departed subject's old player handle cannot authorize a new decoration.");
        rig.JoinAndWait(subjectPeer);
        var rejoinedId = subjectPeer.Session.Snapshot.LocalParticipantId!.Value;
        That(rejoinedId.Equals(target.Id) && NametagRow(rig.Host, target.Id).LifetimeId != subjectAdmission.LifetimeId &&
            rig.Run(() => recipient.Views.ReadNametag(rejoinedId).HiddenByLease),
            "The actual provider reuses the participant id under a new authenticated lifetime; the roster-following hide still applies.");
        using var localWatch = NeedEffectLease(local.Nametags.Decorate(outsider, new NametagDecoration("Local")));
        followers.Dispose();
        That(rig.Run(() => !recipient.Views.ReadNametag(rejoinedId).HiddenByLease &&
            recipient.Views.ReadNametag(rejoinedId).Decoration == null) &&
            heldShade.IsActive && heldDecoration.IsActive && host.Views.ReadNametag(outsider.Id).Decoration?.Badge == "Local",
            "Captured target leases stay owned by the viewer's scope without retargeting the new incarnation.");

        var linkedViewer = NametagRow(rig.Host, viewer.Id);
        using var twoSeats = NeedEffectLease(new[] { viewer, local }.Nametags().Decorate(outsider, new NametagDecoration("Pair")));
        That(rig.Run(() => recipient.Views.ReadNametag(outsider.Id).Decoration?.Badge == "Pair") &&
            host.Views.ReadNametag(outsider.Id).Decoration?.Badge == "Pair", "Both exact seats have the committed decoration.");
        recipientPeer.Control.Leave();
        That(rig.Run(() => !heldShade.IsActive && !heldDecoration.IsActive && !Connected(rig.Host, viewer.Id)) &&
            twoSeats.IsActive && host.Views.ReadNametag(outsider.Id).Decoration?.Badge == "Pair",
            "A viewer's departure ends its single-seat leases and leaves a grouped lease's other seat active.");

        rig.JoinAndWait(recipientPeer);
        That(recipientPeer.Session.Snapshot.LocalParticipantId!.Value.Equals(viewer.Id) &&
            NametagRow(rig.Host, viewer.Id).LifetimeId != linkedViewer.LifetimeId &&
            rig.Run(() => recipient.Views.ReadyToDraw) &&
            recipient.Views.ReadNametag(outsider.Id).Decoration == null,
            "The viewer's new connection receives a fresh baseline without the old addressed seat.");

        host.Views.Activate(new NametagWorldBinding("next-world"));
        recipient.Views.Activate(new NametagWorldBinding("next-world"));
        That(rig.Run(() => recipient.Views.ReadyToDraw) && !twoSeats.IsActive && !localWatch.IsActive &&
            host.Views.ReadNametag(outsider.Id).Decoration == null && recipient.Views.ReadNametag(outsider.Id).Decoration == null,
            "A replacement world retires remaining leases and clears both native read seams.");
    }

    private static void NametagsBindTheRosterAtWireArrival()
    {
        using var rig = new ControlRig(239, Sandbox);
        using var host = new ScreenEffectEndpoint(rig.Host, () => rig.Network.Now);
        var recipientPeer = rig.AddPeer("Delayed reader", Sandbox);
        using var recipient = new ScreenEffectEndpoint(recipientPeer, () => rig.Network.Now);
        var subjectPeer = rig.AddPeer("Returning subject", Sandbox);
        using var subject = new ScreenEffectEndpoint(subjectPeer, () => rig.Network.Now);
        rig.StartHosting(new InternalHostSettings("Ordered name-tag roster", 6));
        rig.JoinAndWait(recipientPeer);
        rig.JoinAndWait(subjectPeer);
        That(rig.Run(() => recipient.Views.ReadyToDraw && subject.Views.ReadyToDraw), "Both original admissions are ready.");
        var watcher = host.Player(recipientPeer);
        var target = host.Player(subjectPeer);
        var initial = NametagRow(rig.Host, target.Id).LifetimeId;
        var receipt = recipientPeer.Provider.Engine.FindSystemChannel(InternalSystemChannelKind.PerPlayer)!;
        recipientPeer.Composition.WorldViews = null;
        try
        {
            using var hold = NeedEffectLease(watcher.Nametags.Hide([target]));
            using var decoration = NeedEffectLease(watcher.Nametags.Decorate(target, new NametagDecoration("Previous")));
            That(rig.Run(() => receipt.GetStatistics().Pending >= 3),
                "A complete old private projection is in the provider inbox before the renderer reads it.");
            rig.Host.Composition.WorldViews = null;
            subjectPeer.Control.Leave();
            That(rig.Run(() => !Connected(rig.Host, target.Id)), "The subject leaves before the viewer reads the queued projection.");
            rig.JoinAndWait(subjectPeer);
            That(subjectPeer.Session.Snapshot.LocalParticipantId!.Value.Equals(target.Id) &&
                rig.Run(() => recipientPeer.Control.SessionSnapshot.TryGetParticipant(target.Id, out var row) &&
                    row!.IsConnected && row.LifetimeId != initial),
                "The provider applies the roster's same-id replacement before draining the earlier view inbox.");
            recipientPeer.Composition.WorldViews = recipient.Views;
            That(rig.Run(() => receipt.GetStatistics().Pending == 0) &&
                recipient.Views.ReadNametag(target.Id) is { HiddenByLease: false, Decoration: null } &&
                !recipientPeer.Log.Lines.Any(message => message.Contains("last view stays", StringComparison.Ordinal)),
                "A queued old view uses its ordered roster and cannot hide or decorate the new incarnation.");
        }
        finally
        {
            rig.Host.Composition.WorldViews = host.Views;
            recipientPeer.Composition.WorldViews = recipient.Views;
        }
    }

    private static void NametagsDiscardAnIncompleteRetiredDecoration()
    {
        using var rig = new ControlRig(240, Sandbox);
        using var host = new ScreenEffectEndpoint(rig.Host, () => rig.Network.Now);
        var peer = rig.AddPeer("Slow viewer", Sandbox);
        using var guest = new ScreenEffectEndpoint(peer, () => rig.Network.Now);
        rig.StartHosting(new InternalHostSettings("Bounded name-tag replacement", 4));
        rig.JoinAndWait(peer);
        That(rig.Run(() => guest.Views.ReadyToDraw), "The guest reads the inherited current snapshot.");
        var viewer = host.Player(peer);
        var subject = host.Player(rig.Host);
        for (var index = 0; index < 80; index++)
            _ = NeedEffectLease(viewer.Nametags.Decorate(subject, new NametagDecoration("Current")));
        using var retired = NeedEffectLease(viewer.Nametags.Decorate(subject, new NametagDecoration("Retired")));
        rig.Host.Frame();
        That(guest.Views.ReadNametag(subject.Id).Decoration == null, "The complete bounded replacement spans multiple frames.");
        retired.Dispose();
        var displayedRetired = false;
        peer.AfterFrame = () => displayedRetired |= guest.Views.ReadNametag(subject.Id).Decoration?.Badge == "Retired";
        try
        {
            That(rig.Run(() => guest.Views.ReadNametag(subject.Id).Decoration?.Badge == "Current") && !displayedRetired,
                "A superseding begin prevents an in-flight partially delivered decoration from ever becoming visible after disposal.");
        }
        finally { peer.AfterFrame = null; }
    }

    private static void NametagProjectionKeepsTheLastAuthenticatedView()
    {
        using var rig = new ControlRig(238, Sandbox);
        using var host = new ScreenEffectEndpoint(rig.Host, () => rig.Network.Now);
        var peer = rig.AddPeer("Viewer", Sandbox);
        using var guest = new ScreenEffectEndpoint(peer, () => rig.Network.Now);
        rig.StartHosting(new InternalHostSettings("Authenticated name-tag baseline", 4));
        rig.JoinAndWait(peer);
        That(rig.Run(() => guest.Views.ReadyToDraw), "The authenticated guest is ready.");
        var hostPlayer = host.Player(rig.Host);
        var viewer = host.Player(peer);
        var fog = VisionFog.Radius(27);
        using var underlyingFog = NeedEffectLease(host.World.Fog(fog));
        using var underlyingEffect = NeedEffectLease(viewer.View.Effect(UiScreenEffect.Fade(.5f, 0)));
        using var decorated = NeedEffectLease(viewer.Nametags.Decorate(hostPlayer, new NametagDecoration("Keeper")));
        That(rig.Run(() => guest.Views.ReadNametag(hostPlayer.Id).Decoration?.Badge == "Keeper" &&
            guest.Viewer.Current.FadeOpacity == .5f && Nullable.Equals(guest.Renderer.Fog, fog)),
            "One retained snapshot commits valid fog, record 84 and record 86 together.");
        var channel = rig.Host.Provider.Engine.FindSystemChannel(InternalSystemChannelKind.PerPlayer)!;
        var tag = host.Views.For(host.Renderer).Nametags.Derive(NametagRow(rig.Host, viewer.Id), channel.GetGeneration(viewer.Id)).Single();
        var scope = tag.Envelope.Generation;
        var legit = tag.Envelope;
        static ViewSnapshot Snapshot(VisionFog? fog, WorldViewEffectRecord[]? effects, params WorldNametagRecord[] tags) =>
            new(ScreenEffectEndpoint.WorldId, null, fog, [], effects, tags);

        // The valid full snapshot and later removal enter through the normal signed sender on the real channel.
        var records = host.Views.For(host.Renderer).Effects
            .Select(effect => new WorldViewEffectRecord(effect.Audience.Envelope!, (ulong)effect.Id, effect.Effect)).ToArray();
        var retained = Snapshot(fog, records, tag);
        var incoming = ReadEffectFrames(EffectFrames(retained));
        var liveRoster = peer.Control.SessionSnapshot;
        var players = guest.Replication.Players;
        That(!ReceivedWorldNametags.Empty.TryStage(incoming, liveRoster, players, true, out _),
            "The receiver never guesses an unqualified record's admission from a later roster.");
        incoming.ArrivalRoster = liveRoster;
        That(!ReceivedWorldNametags.Empty.TryStage(incoming, liveRoster, players, false, out _) &&
            ReceivedWorldNametags.Empty.TryStage(incoming, liveRoster, players, true, out _),
            "This version-5 projection is refused by the receiving v4 grammar before candidate state commits.");
        decorated.Dispose();
        That(rig.Run(() => guest.Views.ReadNametag(hostPlayer.Id).Decoration == null) &&
            guest.Viewer.Current.FadeOpacity == .5f && Nullable.Equals(guest.Renderer.Fog, fog),
            "The host tombstone removes only record 86 and keeps record 84 and fog.");
        SendEffectSnapshot(rig.Host, viewer.Id, retained);
        rig.Run(() => false, maximumMicros: 100_000);
        That(guest.Views.ReadNametag(hostPlayer.Id).Decoration == null, "A stale retained baseline cannot resurrect a removed lease.");

        using var current = NeedEffectLease(viewer.Nametags.Decorate(hostPlayer, new NametagDecoration("Keeper")));
        That(rig.Run(() => guest.Views.ReadNametag(hostPlayer.Id).Decoration?.Badge == "Keeper"),
            "A fresh id remains admissible after a tombstone.");
        var replacementEffect = new WorldViewEffectRecord(legit, records[0].LeaseId + 1000, UiScreenEffect.Fade(1, 0));
        var unadmitted = new UiWireEnvelope(legit.OwnerPackageId, new byte[32], scope, null, new byte[32]);
        var forged = new WorldNametagRecord(unadmitted, tag.Id + 1000, hostPlayer.Id, new NametagDecoration("Forged"));
        SendEffectSnapshot(rig.Host, viewer.Id, Snapshot(null, [replacementEffect], forged));
        That(rig.Run(() => peer.Log.Lines.Any(message => message.Contains("last view stays", StringComparison.Ordinal))) &&
            guest.Views.ReadNametag(hostPlayer.Id).Decoration?.Badge == "Keeper" &&
            guest.Viewer.Current.FadeOpacity == .5f && Nullable.Equals(guest.Renderer.Fog, fog),
            "One unauthenticated name-tag owner refuses a complete replacement before changing existing tags, screen effects or fog.");
    }

    private static bool Connected(ControlPeer peer, ParticipantId player) =>
        peer.Control.SessionSnapshot.TryGetParticipant(player, out var row) && row!.IsConnected;

    private static MultiplayerParticipant NametagRow(ControlPeer peer, ParticipantId player) =>
        peer.Control.SessionSnapshot.Participants.Single(participant => participant.Id.Equals(player));

    private sealed class NametagWorldBinding : IInternalWorldViewBinding
    {
        internal NametagWorldBinding(string id) { WorldId = id; }
        public string WorldId { get; }
        public IInternalWorldViewRenderer Renderer { get; } = new EffectRenderer();
        public bool TryNameAuthored(IEntity entity, out string scene, out string id) { scene = id = ""; return false; }
        public IEntity? ResolveAuthored(string scene, string id) => null;
    }
}
