using System;
using System.Linq;
using System.Runtime.CompilerServices;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.TestSupport;

namespace TopiaForge.ModManager.Tests
{
    internal static class UiWorldMarkerFakeTests
    {
        private static readonly UiCaptureViewport Viewport = new UiCaptureViewport(1920, 1080);
        private static readonly UiCaptureCamera Camera = new UiCaptureCamera(Vec3.Zero, 0, 0);
        private static readonly UiIdentityRef Sky = new UiIdentityRef("sky");

        internal static void Run(bool report)
        {
            CaptureViewer();
            ReleaseScopedMarkers();
            RetireMarkerEvents();
            ResolvePaint();
            AddressPlayers();
            SteadyLeaseReads(report);
            if (report) Console.WriteLine("Fake world marker capture, leases and addressed viewers passed.");
        }

        private static void CaptureViewer()
        {
            using var lifetime = new FakeModLifetime();
            var viewer = new FakeUiService(lifetime);
            var pool = viewer.Markers;
            var relay = Add(viewer, UiWorldMarkerRequest.At(new Vec3(0, 0, 200), "Relay").WithIdentity(Sky));
            var first = viewer.CaptureMarkers(Camera, Viewport).Single();
            relay.SetPosition(new Vec3(0, 0, 225));
            Check(pool.Count == 1 && first is { Visible: true, Opacity: 1f, DistanceText: "200 m", IdentityNumber: 2 } &&
                viewer.CaptureMarkers(Camera, Viewport).Single() is { Visible: true, Opacity: .5f, DistanceText: "225 m" },
                "Capture is a snapshot of the shared fixed-size distance fade.");
            relay.SetPosition(new Vec3(0, 0, 250));
            Check(viewer.CaptureMarkers(Camera, Viewport).Single() is { Visible: false, HiddenReason: "too far", DistanceText: null },
                "An anchor at its range limit records no visible paint.");
            relay.SetPosition(new Vec3(0, 0, 1));
            Check(viewer.CaptureMarkers(Camera, Viewport).Single() is { Visible: false, HiddenReason: "too near" },
                "The shared projection hides targets inside the near radius.");

            relay.SetPosition(new Vec3(0, 0, 60));
            var probes = 0;
            viewer.SetLineOfSight((from, anchor) =>
            {
                Check(from == Vec3.Zero && anchor == relay.Request.Position, "The viewer's line-of-sight test receives the exact anchor.");
                probes++;
                return true;
            });
            Check(viewer.CaptureMarkers(Camera, Viewport).Single() is { Visible: false, HiddenReason: "blocked" } && probes == 1,
                "The fake line-of-sight callback conceals an ordinary onscreen object.");
            Check(relay.Update(relay.Request.WithThroughWalls(true)).Succeeded &&
                viewer.CaptureMarkers(Camera, Viewport).Single() is { Visible: true } && probes == 1,
                "An explicit object through-wall request stays visible without a line-of-sight query.");
            Check(relay.Update(relay.Request.WithThroughWalls(false)).Succeeded, "Restore ordinary object visibility.");
            relay.SetPosition(new Vec3(100, 0, 20));
            Check(viewer.CaptureMarkers(Camera, Viewport).Single() is { Visible: true, OnEdge: true, ArrowDegrees: 0, DistanceText: "102 m" }
                && probes == 1, "The fake object edge arrow carries distance without a line-of-sight query.");
            using var hud = viewer.CreateSurface(new UiSurfaceRequest("right", "Right HUD", string.Empty,
                UiSurfaceKind.Hud, 220, 180, new UiText("Occupied")).WithHudAnchor(UiHudAnchor.Right)).Value!;
            var shifted = viewer.CaptureMarkers(Camera, Viewport).Single();
            Check(shifted.Visible && shifted.OnEdge && shifted.ArrowDegrees == 0 && MathF.Abs(shifted.Y - 540) > 80,
                "The fake edge row uses the same HUD reservation as its visible dock.");
            hud.Dispose();

            relay.SetPosition(new Vec3(0, 100, 20));
            var upwards = viewer.CaptureMarkers(Camera, Viewport).Single();
            Check(upwards.Visible && upwards.OnEdge && MathF.Abs(upwards.ArrowDegrees - 270f) < .01f &&
                (upwards.X < 820f || upwards.X > 1100f),
                "An upward edge arrow slides clear of the game build label without turning away from the target.");

            viewer.SetLineOfSight(null);
            relay.SetPosition(new Vec3(0, 0, 60));
            Add(viewer, UiWorldMarkerRequest.At(new Vec3(0, 0, 30), "Near").WithIdentity(new UiIdentityRef("orange")));
            var front = viewer.CaptureMarkers(Camera, Viewport);
            var rear = viewer.CaptureMarkers(new UiCaptureCamera(new Vec3(0, 0, 100), 180, 0), Viewport);
            Check(front[0] is { GlyphOnly: true, IdentityNumber: 2, DistanceText: null } &&
                front[1] is { GlyphOnly: false, DistanceText: "30 m" } &&
                rear[0] is { GlyphOnly: false, DistanceText: "40 m" } &&
                rear[1] is { GlyphOnly: true, IdentityNumber: 1 },
                "Each camera demotes its farther label and keeps the visible identity cue.");
        }

        private static void ReleaseScopedMarkers()
        {
            using var context = new FakeModContext();
            var scope = ((IUiService)context.Ui).Markers;
            var request = UiWorldMarkerRequest.At(new Vec3(0, 0, 100), "Scoped");
            Check(scope.Add(request).ErrorCode == ModErrorCode.InvalidState, "Menu scenes refuse local world markers.");
            context.Scenes.Load("MarkerScene");
            using var childLifetime = new FakeModLifetime();
            var child = CreateThemeScope(context.Ui, childLifetime);
            var separate = Add(child, request);
            var childMarkers = child.Markers;
            for (var index = 0; index < 32; index++) Add(context.Ui, request);
            Check(scope.Add(request).ErrorCode == ModErrorCode.RateLimited && context.Ui.Markers.Count == 32 && child.Markers.Count == 1,
                "The inactive thirty-third slot is refused without consuming a sibling scope's capacity.");
            var released = context.Ui.Markers[0];
            released.Dispose();
            released.Dispose();
            var entity = new FakeEntity("releasable-entity", "Panel", new Vec3(0, 0, 30));
            var followed = Add(context.Ui, UiWorldMarkerRequest.For(entity, "Entity"));
            Check(released.Update(request.WithTone(UiTone.Warning)).ErrorCode == ModErrorCode.Cancelled && followed.Request.Entity == entity,
                "A retired marker cannot change a newly admitted lease.");
            Check(followed.Update(request).ErrorCode == ModErrorCode.InvalidArgument && followed.Request.Entity == entity,
                "Update keeps an existing entity target.");
            var fixedPoint = new Vec3(20, 0, 50);
            followed.SetPosition(fixedPoint);
            entity.Destroy();
            Check(followed.IsAlive && followed.Request.Position == fixedPoint && followed.Request.Entity == null &&
                followed.Update(followed.Request.WithPosition(new Vec3(10, 0, 90))).ErrorCode == ModErrorCode.InvalidArgument,
                "SetPosition detaches a followed marker and Update preserves a fixed target.");

            context.Ui.Markers[0].Dispose();
            var vanished = new FakeEntity("vanished-entity", "Panel", new Vec3(0, 0, 25));
            var retiring = Add(context.Ui, UiWorldMarkerRequest.For(vanished, "Vanishes"));
            vanished.Destroy();
            context.AdvanceFrame(TimeSpan.Zero);
            Check(!retiring.IsAlive && context.Ui.Markers.Count == 31 &&
                scope.Add(UiWorldMarkerRequest.For(vanished, "Gone")).ErrorCode == ModErrorCode.NotFound,
                "Despawn retires the old marker while a dead target fails admission.");
            context.Scenes.Load("AdditiveMarkerScene", SceneLoadMode.Additive);
            Check(separate.IsAlive && followed.IsAlive, "Loading a separate additive scene preserves the original marker world.");
            childLifetime.Dispose();
            Check(!separate.IsAlive && childMarkers.Count == 0 && followed.IsAlive,
                "Stopping a child scope retires only its own markers.");
            context.Scenes.Load("ReplacementMarkerScene");
            Check(!followed.IsAlive && context.Ui.Markers.Count == 0,
                "Unloading the owning world releases its fixed and detached markers.");
            var live = Add(context.Ui, request);
            context.Dispose();
            context.AssertNoLeaks();
            Check(!live.IsAlive && context.Ui.Markers.Count == 0 && scope.Add(request).ErrorCode == ModErrorCode.Cancelled,
                "The stopped owner releases every marker and refuses a cached service handle.");
        }

        private static void RetireMarkerEvents()
        {
            using var context = new FakeModContext();
            context.Scenes.Load("MarkerEvents");
            var resources = context.Lifetime.TrackedResourceCount;
            var observers = context.Events.ActiveSubscriptionCount;
            var request = UiWorldMarkerRequest.At(new Vec3(0, 0, 18), "Relay");
            var first = Add(context.Ui, request);
            var second = Add(context.Ui, request);
            Check(context.Events.ActiveSubscriptionCount == observers + 2 &&
                context.Lifetime.TrackedResourceCount == resources + 4,
                "Two markers share one scene and one frame subscription.");
            first.Dispose();
            Check(second.IsAlive && context.Events.ActiveSubscriptionCount == observers + 2,
                "Ending one of two markers keeps the scope's observers.");
            second.Dispose();
            Check(context.Events.ActiveSubscriptionCount == observers && context.Lifetime.TrackedResourceCount == resources,
                "Disposing the last marker releases the scene and frame subscriptions.");

            var following = Add(context.Ui, request);
            Check(context.Events.ActiveSubscriptionCount == observers + 2,
                "A new marker reattaches both observers after the pool becomes empty.");
            context.Scenes.Load("NextMarkerEvents");
            Check(!following.IsAlive && context.Events.ActiveSubscriptionCount == observers &&
                context.Lifetime.TrackedResourceCount == resources,
                "Scene retirement ends the last marker and releases both observers.");

            var entity = new FakeEntity("marker-event-target", "Panel", new Vec3(0, 0, 18));
            var attached = Add(context.Ui, UiWorldMarkerRequest.For(entity, "Panel"));
            Check(context.Events.ActiveSubscriptionCount == observers + 2,
                "A new entity marker reattaches after scene retirement.");
            entity.Destroy();
            context.AdvanceFrame(TimeSpan.FromMilliseconds(16));
            Check(!attached.IsAlive && context.Events.ActiveSubscriptionCount == observers &&
                context.Lifetime.TrackedResourceCount == resources,
                "Late update releases a despawned last marker and its observers.");
        }

        private static void ResolvePaint()
        {
            using var lifetime = new FakeModLifetime();
            var viewer = new FakeUiService(lifetime);
            const string bundle = "ui/marker-fixtures.bundle";
            const string definition = """
                {
                  "schema": 1, "id": "marker-field",
                  "typography": { "label": { "case": "upper" } },
                  "identities": [ { "id": "sky", "name": "Sky", "number": 9, "color": "#56B4E9", "pattern": "stripes" } ],
                  "images": [
                    { "id": "mask", "bundlePath": "ui/marker-fixtures.bundle", "assetName": "Mask", "licensePath": "licenses/art.txt" },
                    { "id": "colour", "bundlePath": "ui/marker-fixtures.bundle", "assetName": "Colour", "licensePath": "licenses/art.txt" }
                  ]
                }
                """;
            const string manifest = """
                { "id": "example.test-mod", "ui": { "schema": 1, "default": "marker-field",
                  "themes": [ { "id": "marker-field", "definition": "ui/themes/marker-field.json" } ] } }
                """;
            Check(viewer.AddThemeCatalogue(manifest, _ => definition).Succeeded &&
                viewer.AddThemeFixture("""
                    { "schema": 1, "id": "marker-neutral",
                      "identities": [ { "id": "green", "name": "Green", "number": 3, "color": "#009E73", "pattern": "solid" } ] }
                    """).Succeeded, "Declare distinct fixture palettes.");
            var hash = new string('1', 64);
            viewer.AddAssetFixture(new FakeUiAssetMetadata(bundle, "Mask", hash, 24, 24, 576, isMask: true));
            viewer.AddAssetFixture(new FakeUiAssetMetadata(bundle, "Colour", hash, 24, 24, 2304));
            var request = UiWorldMarkerRequest.At(new Vec3(0, 0, 18), "Plain <b> name").WithIdentity(Sky);
            var invalid = request.WithImage(new UiImageRef("marker-field", "colour"));
            var mask = request.WithImage(new UiImageRef("marker-field", "mask"));
            var service = ((IUiService)viewer).Markers;
            Check(service.Add(invalid).ErrorCode == ModErrorCode.InvalidArgument && viewer.Markers.Count == 0,
                "A colored image is refused as a marker mask before claiming a slot.");
            var marker = Add(viewer, request);
            viewer.CompletePendingThemeRegistrations();
            Check(viewer.CaptureMarkers(Camera, Viewport).Single() is { IdentityNumber: 9, Label: "Plain <b> name", DistanceText: "18 M" },
                "A marker without a surface demands the manifest palette and uses its distance case.");
            Check(marker.Update(mask).Succeeded && marker.Update(invalid).ErrorCode == ModErrorCode.InvalidArgument &&
                ReferenceEquals(marker.Request, mask), "Mask validation is transactional on marker updates.");
            Check(viewer.Themes.UseTheme(new UiThemeRef("marker-neutral")).Succeeded, "Select a palette without the retained identity.");
            viewer.CompletePendingThemeRegistrations();
            Check(viewer.CaptureMarkers(Camera, Viewport).Single() is { Visible: true, Identity: "sky", IdentityNumber: null } &&
                marker.Update(mask).Succeeded && service.Add(request).ErrorCode == ModErrorCode.InvalidArgument,
                "A retained missing identity keeps the marker while new unknown identity requests are refused.");
        }

        private static void AddressPlayers()
        {
            using var players = new FakePlayerDirectory();
            var a = players.Add(new ParticipantId("first-viewer"), "First");
            var b = players.Add(new ParticipantId("second-viewer"), "Second");
            var local = players.Local!;
            var localUi = players.State(local.Id).Ui;
            var firstUi = players.State(a.Id).Ui;
            var secondUi = players.State(b.Id).Ui;
            var avatar = new FakeEntity("avatar-entity", "Avatar", new Vec3(0, 0, 22));
            players.State(local.Id).Entity = avatar;
            var follow = UiWorldMarkerRequest.For(avatar, "Player");
            var fixedPoint = UiWorldMarkerRequest.At(new Vec3(0, 0, 16), "Targeted");
            var retainedService = a.Ui.Markers;
            Check(((IUiService)localUi).Markers.Add(follow.WithThroughWalls(true)).ErrorCode == ModErrorCode.InvalidArgument &&
                retainedService.Add(follow.WithThroughWalls(true)).ErrorCode == ModErrorCode.InvalidArgument,
                "Recognized player avatars cannot be admitted through walls in either scope.");
            var unreplicated = new FakeEntity("unreplicated-entity", "Object", new Vec3(0, 0, 10));
            Check(retainedService.Add(UiWorldMarkerRequest.For(unreplicated, "Unknown object")).ErrorCode == ModErrorCode.InvalidArgument,
                "A remote entity marker must resolve through the fake player directory.");
            SetUiContractVersion(players.State(b.Id), 3);
            Check(b.Ui.Markers.Add(fixedPoint).ErrorCode == ModErrorCode.Unavailable && secondUi.Markers.Count == 0,
                "An older recipient refuses a marker before changing its pool.");
            SetUiContractVersion(players.State(b.Id), 4);
            players.IsAuthoritative = false;
            Check(retainedService.Add(fixedPoint).ErrorCode == ModErrorCode.NotAuthoritative && firstUi.Markers.Count == 0,
                "Only the authority can place a marker on another player.");
            players.IsAuthoritative = true;

            var marker = (FakeWorldMarker)retainedService.Add(follow).Value!;
            Check(marker != null && firstUi.Markers.Count == 1 && secondUi.Markers.Count == 0 && localUi.Markers.Count == 0,
                "An addressed marker appears only on its chosen viewer.");
            Check(marker!.Update(follow.WithThroughWalls(true)).ErrorCode == ModErrorCode.InvalidArgument && !marker.Request.ThroughWalls,
                "Through-wall updates of a followed player leave the admitted marker intact.");
            firstUi.SetLineOfSight((_, anchor) => anchor == avatar.Position + new Vec3(0, .35f, 0));
            Check(firstUi.CaptureMarkers(Camera, Viewport).Single() is { Visible: false, HiddenReason: "blocked" },
                "A player's head anchor is sampled using only the addressed viewer's line of sight.");
            avatar.Position = new Vec3(100, 0, 20);
            Check(firstUi.CaptureMarkers(Camera, Viewport).Single() is { Visible: false, HiddenReason: "player off screen", OnEdge: false },
                "The addressed viewer never gets an offscreen cue for a player.");
            Add(firstUi, fixedPoint);
            for (var index = 1; index < 32; index++) Check(retainedService.Add(fixedPoint).Succeeded, "Fill the addressed pool.");
            Check(retainedService.Add(fixedPoint).ErrorCode == ModErrorCode.RateLimited && firstUi.Markers.Count == 33 &&
                b.Ui.Markers.Add(fixedPoint).Succeeded && secondUi.Markers.Count == 1,
                "Addressed capacities are independent by player and separate from local leases.");

            players.ReplaceGeneration();
            Check(!marker.IsAlive && firstUi.Markers.Count == 1 && secondUi.Markers.Count == 0 &&
                retainedService.Add(fixedPoint).ErrorCode == ModErrorCode.NotFound,
                "Generation replacement retires addressed leases and refuses a previously held player marker service.");
            Check(players.TryGet(a.Id, out var replacement) && replacement != null, "Resolve the new player incarnation.");
            var fresh = replacement!.Ui.Markers.Add(fixedPoint).Value!;
            marker.SetPosition(new Vec3(-100, 0, 5));
            Check(fresh.IsAlive && firstUi.Markers.Count == 2, "An old lease cannot mutate new addressed state.");
            var newAvatar = new FakeEntity("rejoined-avatar", "Player", new Vec3(0, 0, 12));
            players.State(a.Id).Entity = newAvatar;
            var observer = players.TryGet(b.Id, out var other) ? other : null;
            var watch = observer!.Ui.Markers.Add(UiWorldMarkerRequest.For(newAvatar, "Departing")).Value!;
            players.Remove(a.Id);
            Check(!fresh.IsAlive && !watch.IsAlive && firstUi.Markers.Count == 0 && secondUi.Markers.Count == 0 &&
                ((IUiService)firstUi).Markers.Add(fixedPoint).ErrorCode == ModErrorCode.Cancelled,
                "Removing a player retires their viewer and markers in other viewers that followed that avatar.");
        }

        private static void SteadyLeaseReads(bool report)
        {
            using var lifetime = new FakeModLifetime();
            var viewer = new FakeUiService(lifetime);
            var request = UiWorldMarkerRequest.At(new Vec3(0, 0, 18), "Idle marker");
            var marker = Add(viewer, request);
            var active = viewer.Markers;
            var result = marker.Update(request);
            var stable = false;
            var leaseBytes = AllocationProbe.Measure("unchanged fake marker lease", () =>
            {
                marker.SetPosition(request.Position);
                stable = marker.IsAlive && ReferenceEquals(marker.Request, request) && ReferenceEquals(active, viewer.Markers) &&
                    active.Count == 1 && ReferenceEquals(result, marker.Update(request));
            }, 10_000, 512);
            Check(leaseBytes == 0 && stable, "Unchanged fake marker lease reads and no-op revisions allocate nothing.");
            for (var frame = 0; frame < 256; frame++) viewer.CaptureMarkers(Camera, Viewport);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var frame = 0; frame < 100; frame++) viewer.CaptureMarkers(Camera, Viewport);
            var snapshotBytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (report)
                Console.WriteLine("Fake marker lease reads allocated " + leaseBytes + " bytes over 10000 frames. " +
                    "Explicit snapshot reads allocated " + snapshotBytes + " bytes over 100 captures.");
        }

        private static FakeWorldMarker Add(FakeUiService viewer, UiWorldMarkerRequest request)
        {
            var result = ((IUiService)viewer).Markers.Add(request);
            Check(result.Succeeded, "Marker admission failed: " + result.ErrorMessage);
            return (FakeWorldMarker)result.Value!;
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "CreateThemeScope")]
        private static extern FakeUiService CreateThemeScope(FakeUiService viewer, FakeModLifetime lifetime);

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_UiContractVersion")]
        private static extern void SetUiContractVersion(FakePlayerState player, int version);
    }
}
