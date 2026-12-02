using System;
using System.Collections.Generic;

namespace TopiaForge.Mods.Testing
{
    public sealed partial class FakeUiService
    {
        /// <summary>Captures the active markers in creation order using the viewer's camera, scope and theme.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public IReadOnlyList<UiCapturedMarker> CaptureMarkers(UiCaptureCamera camera, UiCaptureViewport viewport)
        {
            gameThread.AssertCurrent();
            if (camera == null) throw new ArgumentNullException(nameof(camera));
            if (viewport == null) throw new ArgumentNullException(nameof(viewport));
            PruneMarkers();
            if (worldMarkers.Count == 0) return Array.Empty<UiCapturedMarker>();

            var screen = new UiLayoutRect(0, 0, viewport.Width, viewport.Height);
            var placementViewport = UiWorldMarkerViewport.ForScreen(screen, Accessibility.UiScale);
            var descriptor = ResolveTheme(null).Descriptor;
            var uppercase = descriptor.GetText(UiTextStyle.Label).IsUppercase;
            var reservations = MarkerHudReservations(viewport);
            var pending = worldMarkers.ToArray();
            var positions = new UiWorldMarkerPlacement[pending.Length];
            var candidates = new MarkerObservation[pending.Length];
            var view = camera.Camera;
            var gameplay = MarkerViewer.Scenes?.IsGameplay ?? true;
            for (var index = 0; index < pending.Length; index++)
            {
                var marker = pending[index];
                if (!marker.TryPosition(out var world)) continue;
                var request = marker.Request;
                var point = view.Project(world, screen);
                var distance = request.DistanceShown ? marker.FormatDistance(point.Distance, uppercase) : null;
                var identity = UiIdentityPresentation.Resolve(request.Identity, descriptor);
                candidates[index] = new MarkerObservation(request, distance, identity?.Number);
                if (!gameplay) continue;
                var size = MeasureMarkerLabel(request.Label, distance, descriptor, placementViewport.PixelsPerUnit, Accessibility.HighContrast);
                var avatar = IsPlayerAvatar(request.Entity);
                var place = UiWorldMarkerProjection.Place(request, point, placementViewport, size, avatar, false, reservations);
                var lineOfSight = MarkerViewer.Blocked;
                if (place.Visible && !place.OnEdge && (avatar || !request.ThroughWalls) && lineOfSight?.Invoke(view.Position, world) == true)
                    place = UiWorldMarkerProjection.Place(request, point, placementViewport, size, avatar, true, reservations);
                positions[index] = place;
            }

            // One local and one addressed pool can be present on a fake viewer.
            Span<int> drawOrder = stackalloc int[2 * UiWorldMarkerProjection.MaximumMarkers];
            for (var index = 0; index < positions.Length; index++)
                if (!pending[index].IsAlive) positions[index] = default;
            UiWorldMarkerProjection.ResolveOverlap(positions, drawOrder);
            var observations = new List<UiCapturedMarker>(positions.Length);
            for (var index = 0; index < positions.Length; index++)
            {
                var item = candidates[index];
                if (item.Request != null && pending[index].IsAlive)
                    observations.Add(new UiCapturedMarker(item.Request, positions[index], item.Distance, item.IdentityNumber));
            }
            return observations.AsReadOnly();
        }

        private UiLayoutRect[] MarkerHudReservations(UiCaptureViewport viewport)
        {
            var reservations = new List<UiLayoutRect>(UiHudViewport.GameHudReservationCount);
            AddHudReservations(viewport, reservations);
            foreach (var surface in hudDockSurfaces)
            {
                if (!surface.HoldsHudDock) continue;
                var bounds = FakeUiTreeCapture.MarkerHudBounds(this, surface, viewport);
                if (bounds.HasArea) reservations.Add(bounds);
            }
            return reservations.ToArray();
        }

        private static UiLayoutExtent MeasureMarkerLabel(string label, string? distance, UiThemeDescriptor descriptor,
            double pixelsPerUnit, bool highContrast)
        {
            var scale = (float)pixelsPerUnit;
            var name = FakeUiTreeCapture.MeasurePlainText(label, UiTextStyle.Label, float.PositiveInfinity, descriptor,
                scale, wrap: false, literal: true);
            var range = distance == null ? default : FakeUiTreeCapture.MeasurePlainText(distance, UiTextStyle.Label,
                float.PositiveInfinity, descriptor, scale, wrap: false, literal: true);
            var width = Math.Max(name.Width, range.Width) + 16f * scale;
            var height = name.Height + 8f * scale;
            if (range.Height > 0) height += range.Height + 4f * scale;
            var decoration = UiWorldMarkerProjection.LabelDecoration(descriptor, new UiLayoutExtent(width / scale, height / scale), highContrast);
            var shadow = decoration.ShadowOutsets;
            return new UiLayoutExtent(width + (shadow.Left + shadow.Right) * scale, height + (shadow.Top + shadow.Bottom) * scale);
        }

        private readonly struct MarkerObservation
        {
            internal MarkerObservation(UiWorldMarkerRequest request, string? distance, int? identityNumber)
            {
                Request = request;
                Distance = distance;
                IdentityNumber = identityNumber;
            }

            internal UiWorldMarkerRequest? Request { get; }
            internal string? Distance { get; }
            internal int? IdentityNumber { get; }
        }
    }

    internal sealed partial class FakeUiTreeCapture
    {
        internal static UiLayoutRect MarkerHudBounds(FakeUiService service, FakeUiSurface surface, UiCaptureViewport viewport) =>
            new FakeUiTreeCapture(service, surface, viewport, UiCaptureControlState.Rest, hudScheme: null).HudBounds(surface);
    }
}
