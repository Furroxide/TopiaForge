using TopiaForge.ModManager;
using TopiaForge.Mods.Internal;
using static TopiaForge.Mods.Multiplayer.Tests.TransportAssert;

namespace TopiaForge.Mods.Multiplayer.Tests;

internal static partial class RuntimeAdmissionTests
{
    private static void MarkerDetachSurvivesReplicaDeath()
    {
        UnityMainThreadGuard.CaptureCurrentThread();
        foreach (var deferred in new[] { false, true })
        {
            using var rig = new ControlRig(deferred ? 208 : 207, Sandbox);
            using var host = new UiDeliveryEndpoint(rig.Host, () => rig.Network.Now, author: true);
            var peer = rig.AddPeer("Detached marker viewer", Sandbox);
            long? guestClock = null;
            using var guest = new UiDeliveryEndpoint(peer, () => guestClock ?? rig.Network.Now, author: false);
            rig.StartHosting(new InternalHostSettings("Detach and remove the source", 4));
            rig.JoinAndWait(peer);
            var player = OverlayTarget(rig, host, peer);
            var source = new MarkerEntity();
            var replica = new MarkerEntity();
            var hostReferences = new MarkerReferences { Entity = source };
            host.Replication.References = hostReferences;
            guest.Replication.References = new MarkerReferences { Entity = replica };
            guestClock = rig.Network.Now;

            var followRequest = UiWorldMarkerRequest.For(source, "Follow the guide");
            using var anchored = MarkerLease(player.Ui.Markers.Add(followRequest));
            var fixedRequest = UiWorldMarkerRequest.At(new Vec3(0, 0, 50), "Coverage");
            using var unrelated = MarkerLease(player.Ui.Markers.Add(fixedRequest));
            That(rig.Run(() => guest.Ui.RemoteMarkerViews.Count == 2), "The receiver paints the entity marker and the unrelated fixed marker.");
            var oldView = guest.Ui.RemoteMarkerViews[0];
            var otherView = guest.Ui.RemoteMarkerViews[1];

            var signed = Convert.FromHexString(rig.Host.Control.UiPresentationPackageDigest(Sandbox.Id)!);
            var envelope = new UiWireEventEnvelope(Sandbox.Id, signed, null, new byte[32]);
            if (deferred)
            {
                for (var index = 0; index < 30; index++)
                {
                    rig.Run(() => false, maximumMicros: 50_000, frameMicros: 10_000);
                    var packet = MarkerFrame(player.Id.Value, envelope, 2, fixedRequest.WithPosition(new Vec3(index + 1, 0, 50)));
                    That(host.Players.Presentation!.SendEvent(player.Id, packet.Segment).Succeeded,
                        "Each budgeted movement uses a real sender token.");
                }
                That(rig.Run(() => otherView.Updates == 30), "Exactly 32 rendered states exhaust the frozen guest budget.");
            }
            else
            {
                That(hostReferences.TryCreateRef(source, out var originalReference),
                    "The original source has a published entity reference.");
                replica.IsAlive = false;
                guest.Players.Presentation!.ReconcileRemoteMarkers();
                That(!oldView.IsAlive && anchored.IsAlive && otherView.IsAlive,
                    "The viewer loses its painted copy while the host still holds the original anchored marker.");

                var rejected = guest.Players.Rejected;
                var stale = MarkerFrame(player.Id.Value, envelope, 1, followRequest, originalReference);
                That(host.Players.Presentation!.SendEvent(player.Id, stale.Segment).Succeeded,
                    "The real sender delivers the upsert with the original reference.");
                That(rig.Run(() => guest.Players.Rejected == rejected + 1) &&
                    guest.Ui.RemoteMarkerViews.Count == 2 && !oldView.IsAlive && oldView.Updates == 0 && otherView.IsAlive,
                    "The receiver rejects the stale original-reference upsert before admitting the fixed detach.");
            }

            var position = new Vec3(7, 0, 55);
            anchored.SetPosition(position);
            if (deferred)
            {
                rig.Run(() => false, maximumMicros: 200_000);
                That(guest.Ui.RemoteMarkerViews.Count == 2 && oldView.Updates == 0 && oldView.IsAlive,
                    "The fixed revision cannot paint while the guest budget is exhausted.");
            }

            source.IsAlive = false;
            replica.IsAlive = false;
            rig.Run(() => false, maximumMicros: 200_000);
            That(anchored.IsAlive && !oldView.IsAlive && otherView.IsAlive,
                "Source retirement hides the old view while the authored fixed lease and unrelated marker survive.");
            if (deferred)
            {
                That(guest.Ui.RemoteMarkerViews.Count == 2, "Despawn alone cannot bypass the deferred paint budget.");
                guestClock += 50_000;
            }
            That(rig.Run(() => guest.Ui.RemoteMarkerViews.Count == 3) &&
                guest.Ui.RemoteMarkerViews[2].Request is { Entity: null, Label: "Follow the guide" } &&
                guest.Ui.RemoteMarkerViews[2].Request.Position.Equals(position) && guest.Ui.RemoteMarkerViews[2].IsAlive,
                "The fixed detach paints even when its former entity dies before admission or while it waits for a paint token.");
            anchored.Dispose();
            That(rig.Run(() => !guest.Ui.RemoteMarkerViews[2].IsAlive) && otherView.IsAlive,
                "The later terminal remove retires only the recreated fixed view.");
        }
        Console.WriteLine("K3 marker detach rejected the stale original reference and survived despawn before delivery and while waiting for paint.");
    }
}
