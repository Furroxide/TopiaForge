using System;
using System.Linq;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.MultiplayerAcceptance;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class MultiplayerAcceptanceProbeTests
    {
        private static void MarkerVisualFixtures()
        {
            using var rig = MultiplayerTestRig.CreateListenServer();
            using var players = new FakePlayerDirectory();
            using var author = new FakeModContext();
            var session = rig.Server.Session;
            author.Extensions.Register(GalleryPreviewSessionProxy.Wrap(session, players));
            foreach (var marker in new[] { GalleryRemotePreview.OptInFile, GalleryRemoteMarkers.OptInFile })
                Check(author.Files.WriteDataTextAsync(marker, string.Empty).GetAwaiter().GetResult().Succeeded,
                    "Explicitly arm the paired Gallery marker mode.");
            using var runner = ModLifecycleRunner.Create<MultiplayerAcceptanceMod>(author);
            runner.Load();
            PressGallery(author);
            Check(author.Ui.Markers.Count == 0, "The marker route needs a ready authenticated listen pair.");

            author.Scenes.Load("Gallery marker fixture");
            var guest = rig.AddRemoteClient("Marker recipient");
            rig.Advance(8);
            var hostId = session.Snapshot.LocalParticipantId!.Value;
            var guestId = guest.ParticipantId!.Value;
            players.Add(hostId, "Host avatar");
            players.Add(guestId, "Marker recipient");
            var host = players.State(hostId);
            var target = players.State(guestId).Ui;
            var body = new MarkerFixtureAvatar();
            host.Entity = body;
            var viewport = new UiCaptureViewport(1920, 1080);
            var camera = new UiCaptureCamera(Vec3.Zero, 0f, 0f);
            var fromBehind = new UiCaptureCamera(Vec3.Zero, 180f, 0f);
            target.SetLineOfSight((_, _) => true);
            var messages = author.Logger.Entries.Count;
            PressGallery(author);
            Check(author.Ui.Markers.Count == 1 && target.Markers.Count == 1,
                "A ready test world opens one host and one guest marker. " + string.Join(" | ", author.Logger.Entries.Select(entry => entry.Message)));
            var fixedRequest = author.Ui.Markers.Single().Request;
            Check(fixedRequest is { Entity: null, ThroughWalls: true, Identity.Id: "sky", Label: "Gallery relay" } &&
                ReferenceEquals(fixedRequest, target.Markers.Single().Request) && host.Ui.Markers.Count == 0,
                "The actual acceptance hotkey publishes one pair with a fixed anchor for the admitted guest only.");
            Check(target.CaptureMarkers(camera, viewport).Single() is { Visible: true, OnEdge: false, DistanceText: "20 m" } &&
                target.CaptureMarkers(fromBehind, viewport).Single() is { Visible: true, OnEdge: true },
                "The addressed fixed marker keeps its distance and arrow when it passes behind the guest camera.");

            PressGallery(author);
            Check(target.Markers.Count == 1 && ReferenceEquals(target.Markers.Single().Request.Entity, body) &&
                target.Markers.Single().Request is { ThroughWalls: false, Identity.Id: "orange" } &&
                target.CaptureMarkers(camera, viewport).Single() is { Visible: false, HiddenReason: "blocked", OnEdge: false },
                "The verified avatar route refuses through-wall publication and preserves the blocked view.");
            target.SetLineOfSight(null);
            Check(target.CaptureMarkers(camera, viewport).Single() is { Visible: true, OnEdge: false } &&
                target.CaptureMarkers(fromBehind, viewport).Single() is { Visible: false, HiddenReason: "player off screen", OnEdge: false },
                "An unobstructed avatar marker is visible and an offscreen avatar never draws an arrow.");
            Check(author.Logger.Entries.Skip(messages).Select(entry => entry.Message).SequenceEqual(new[]
            {
                "Published the Gallery fixed marker.", "Published the Gallery avatar marker."
            }), "Successful fixture diagnostics contain only their fixed labels.");

            PressGallery(author);
            Check(author.Ui.Markers.Count == 0 && target.Markers.Count == 0,
                "The third press retires both marker handles.");
            PressGallery(author);
            Check(author.Ui.Markers.Count == 1 && target.Markers.Count == 1, "The same pair can start a new observation.");
            rig.StartNewSession("session:marker-gallery-replacement");
            rig.Advance(8);
            Check(author.Ui.Markers.Count == 0 && target.Markers.Count == 0,
                "A successor session cannot inherit an active fixture.");
            runner.Unload();
            author.AssertNoLeaks();
            Console.WriteLine("Gallery marker fixtures passed real F7 authoring, exact audience, edge/occlusion and retirement.");
        }

        private sealed class MarkerFixtureAvatar : IEntity
        {
            public string Id => "fixture-local-avatar";
            public string Name => "Gallery avatar";
            public bool IsAlive => true;
            public Vec3 Position => new Vec3(0f, 0f, 24f);
        }
    }
}
