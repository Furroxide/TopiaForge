using System;
using System.Runtime.CompilerServices;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.TestSupport;
using TopiaForge.UiGallery;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiWorldMarkerGalleryTests
    {
        private const string GoldenPath = "tests/fixtures/ui-kit/k3-world-marker-captures.json";
        private static readonly Vec3 Origin = new Vec3(10, 5, -20);
        private static readonly Vec3 Forward = new Vec3(0, 0, 1);
        private static readonly Ray Aim = new Ray(Origin, Forward);

        internal static void Run()
        {
            PreviewLifetime();
            VerifyGoldenManifest();
        }

        private static void PreviewLifetime()
        {
            using var context = new FakeModContext();
            var settings = new UiAccessibilityPreferences(true, 2f, true);
            context.LocalPlayer.Snapshot = new PlayerSnapshot(Origin, Aim);
            Check(GalleryWorldMarkers.Open(context, WorldMarkerGalleryPage.Survey, false, settings) == null &&
                context.Ui.Markers.Count == 0 && context.Ui.Surfaces.Count == 0 &&
                context.Ui.Toasts.Count == 1 && context.Ui.Toasts[0].Message == WorldMarkerGalleryPages.NoWorld,
                "The Gallery refuses marker previews in the menu, even when a camera snapshot is available.");
            context.Scenes.Load("MarkerGallery");
            Check(GalleryWorldMarkers.Open(context, WorldMarkerGalleryPage.Walls, false, settings) == null &&
                context.Ui.Markers.Count == 0 && context.Ui.Surfaces.Count == 0 && context.Physics.RaycastCount == 1 &&
                context.Physics.LastMaximumDistance == WorldMarkerGalleryPages.WallProbeRange &&
                context.Ui.Toasts.Count == 2 && context.Ui.Toasts[1].Message == WorldMarkerGalleryPages.NoWall,
                "The Walls preview checks for one nearby wall before claiming any leases.");
            var prior = context.Ui.Accessibility;
            var resources = context.Lifetime.TrackedResourceCount;
            var observerCount = context.Events.ActiveSubscriptionCount;
            using (var preview = GalleryWorldMarkers.Open(context, WorldMarkerGalleryPage.Survey, false, settings))
            {
                Check(preview?.IsShowing == true && context.Ui.Markers.Count == 6 && context.Ui.Surfaces.Count == 1,
                    "The Gallery opens all six survey markers and one guide together.");
                var position = context.Ui.Markers[0].Request.Position;
                context.LocalPlayer.Snapshot = new PlayerSnapshot(Vec3.Zero, new Ray(Vec3.Zero, -Forward));
                Check(preview!.IsShowing && context.Ui.Markers[0].Request.Position == position,
                    "The opened preview anchors its markers in the world while the viewer moves.");
                var ticks = AllocationProbe.Measure("settled world marker preview", () =>
                {
                    if (!preview.IsShowing || !context.Ui.Markers[0].IsAlive)
                        throw new InvalidOperationException("The settled Gallery preview ended unexpectedly.");
                }, 10_000, 512);
                Check(ticks == 0, "The settled Gallery marker preview allocates no per-frame state.");
                Console.WriteLine("Settled Gallery marker preview allocated " + ticks + " bytes over 10000 frames.");
                context.Scenes.Load("MarkerGalleryNext");
                Check(!preview.IsShowing, "The Gallery's marker session ends when its world unloads.");
            }
            Check(context.Ui.Markers.Count == 0 && context.Ui.Surfaces.Count == 0 &&
                context.Ui.Accessibility == prior && context.Lifetime.TrackedResourceCount == resources &&
                context.Events.ActiveSubscriptionCount == observerCount,
                "Leaving the marker preview restores accessibility and disposes the guide, markers and observers.");

            var service = ((IUiService)context.Ui).Markers;
            var request = UiWorldMarkerRequest.At(Origin + Forward * 18f, "Existing marker");
            for (var index = 0; index < 31; index++)
                Check(service.Add(request).Succeeded, "Fill 31 existing marker slots.");
            Check(GalleryWorldMarkers.Open(context, WorldMarkerGalleryPage.Survey, false, settings) == null &&
                context.Ui.Markers.Count == 31 && context.Ui.Surfaces.Count == 0 && context.Ui.Accessibility == prior,
                "A partially refused marker setup rolls back only the Gallery's newly acquired leases.");
        }

        private static void Fixtures(FakeModContext context)
        {
            context.Scenes.Load("MarkerGallery");
            context.LocalPlayer.Snapshot = new PlayerSnapshot(Origin, Aim);
            var wall = new FakeEntity("gallery-wall", "Fixture wall", Origin + Forward * 8f);
            context.Physics.RaycastHit = new PhysicsHit(wall, wall.Position, -Forward, 8f);
        }

        private static void Check(bool value, string details)
        {
            if (!value) throw new InvalidOperationException(details);
        }

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "FollowMarkerAvatars")]
        private static extern void FollowMarkerAvatars(FakeUiService viewer, Func<IEntity, bool> isAvatar);
    }
}
