using TopiaForge.ModManager;
using TopiaForge.Mods.Internal;
using TopiaForge.TestSupport;
using static TopiaForge.Mods.Multiplayer.Tests.TransportAssert;

namespace TopiaForge.Mods.Multiplayer.Tests;

internal static partial class RuntimeAdmissionTests
{
    internal static void RunMarkerBacklog()
    {
        UnityMainThreadGuard.CaptureCurrentThread();
        using var rig = new ControlRig(204, Sandbox);
        long? guestClock = null;
        using var host = new UiDeliveryEndpoint(rig.Host, () => rig.Network.Now, author: true);
        var peer = rig.AddPeer("Stalled marker viewer", Sandbox);
        using var guest = new UiDeliveryEndpoint(peer, () => guestClock ?? rig.Network.Now, author: false);
        rig.StartHosting(new InternalHostSettings("Marker receiver stall", 4));
        rig.JoinAndWait(peer);
        var target = OverlayTarget(rig, host, peer).Id;
        var signed = rig.Host.Control.UiPresentationPackageDigest(Sandbox.Id)!;
        var envelope = new UiWireEventEnvelope(Sandbox.Id, Convert.FromHexString(signed), null, new byte[32]);
        var retired = UiWorldMarkerRequest.At(new Vec3(0, 0, 40), "Retiring");
        var surviving = UiWorldMarkerRequest.At(new Vec3(0, 0, 60), "Survivor");

        guestClock = rig.Network.Now;
        Send(1, retired);
        Send(2, surviving);
        That(rig.Run(() => guest.Ui.RemoteMarkerViews.Count == 2), "Both markers initially reach the real receiver.");
        var retiringView = guest.Ui.RemoteMarkerViews[0];
        var survivingView = guest.Ui.RemoteMarkerViews[1];
        var rejected = guest.Players.Rejected;
        var unresolved = new MarkerEntity();
        var origin = new MarkerReferences { Entity = unresolved };
        That(origin.TryCreateRef(unresolved, out var unresolvedRef), "The fixture can name the replicated entity.");
        var guestRefs = new MarkerReferences();
        guest.Replication.References = guestRefs;

        // Keep the real transport and the host pumping while the viewer's presentation stage stalls.
        var receive = peer.Composition.PlayersReceive;
        That(receive != null, "The viewer has the production receive stage.");
        peer.Composition.PlayersReceive = null;
        const int revisions = 34;
        try
        {
            for (var index = 1; index <= revisions; index++)
            {
                rig.Run(() => false, maximumMicros: UiMarkerDelivery.MinimumUpdateInterval, frameMicros: 10_000);
                Send(1, retired.WithPosition(new Vec3(index, 0, 40)));
                Send(2, surviving.WithPosition(new Vec3(index, 0, 60)));
            }

            rig.Run(() => false, maximumMicros: 200_000, frameMicros: 10_000);
            Send(3, UiWorldMarkerRequest.For(unresolved, "Unpainted"), unresolvedRef);
            Send(1, null);
            Send(3, null);
            rig.Run(() => false, maximumMicros: 200_000, frameMicros: 10_000);
            That(retiringView.Updates == 0 && survivingView.Updates == 0 && retiringView.IsAlive,
                "The stalled receiver has neither applied the 68 budget-legal revisions nor reached either removal.");
        }
        finally
        {
            peer.Composition.PlayersReceive = receive;
        }

        var finalPosition = new Vec3(revisions, 0, 60);
        That(rig.Run(() => !retiringView.IsAlive, maximumMicros: 200_000),
            "A budget-accepted marker removal retires its view when a stalled receiver resumes with exhausted paint tokens.");
        var applied = survivingView.Updates;
        That(applied > 0 && retiringView.Updates + applied <= 32 && survivingView.IsAlive &&
            survivingView.Request.Position != finalPosition && guest.Players.Rejected == rejected,
            "The receiver keeps unrelated markers and protects actual paint with the shared count budget.");

        guestRefs.Entity = new MarkerEntity();
        guestClock += 50_000;
        That(rig.Run(() => survivingView.Request.Position == finalPosition, maximumMicros: 200_000) &&
            survivingView.Updates == applied + 1 && !retiringView.IsAlive && guest.Ui.RemoteMarkerViews.Count == 2,
            "One refilled token paints the newest surviving revision and neither retired marker is recreated.");

        Send(1, retired);
        Send(3, UiWorldMarkerRequest.For(unresolved, "Unpainted"), unresolvedRef);
        That(rig.Run(() => guest.Players.Rejected >= rejected + 2, maximumMicros: 200_000) &&
            guest.Players.Rejected == rejected + 2 && guest.Ui.RemoteMarkerViews.Count == 2,
            "Later upserts cannot resurrect either the retired view or the closed unpainted id.");

        guestClock += 50_000;
        Send(4, UiWorldMarkerRequest.At(new Vec3(1, 0, 80), "Fresh"));
        That(rig.Run(() => guest.Ui.RemoteMarkerViews.Count == 3) && survivingView.IsAlive &&
            guest.Ui.RemoteMarkerViews[2].IsAlive, "A new id can use the retired capacity without changing the survivor.");
        var bytes = AllocationProbe.Measure("settled receiver after a marker backlog",
            guest.Players.Presentation!.ReconcileRemoteMarkers, frames: 4096, warmups: 128);
        That(bytes == 0 && survivingView.Updates == applied + 1, "Settled marker reconciliation allocates nothing.");
        Console.WriteLine($"K3 marker backlog passed 68 stalled revisions, two ordered retirements and {bytes} B over 4,096 settled frames.");

        void Send(ulong id, UiWorldMarkerRequest? request, InternalNetRef reference = default)
        {
            var packet = MarkerFrame(target.Value, envelope, id, request, reference);
            var accepted = host.Players.Presentation!.SendEvent(target, packet.Segment);
            That(accepted.Succeeded, "Each update or removal fits the real sender's per-recipient event and byte budgets.");
        }
    }
}
