using System;
using System.Collections.Generic;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using UnityEngine;

namespace TopiaForge.ModManager
{
    /// <summary>Places all local viewer markers in one ordered canvas, regardless of their owning scope.</summary>
    internal sealed class UnityWorldMarkerHub : IDisposable
    {
        private readonly UiGameplayGate gameplay;
        private readonly UnityUiHudPlacement hud;
        private readonly UnityWorldMarkerCamera camera = new UnityWorldMarkerCamera();
        private readonly List<UnityWorldMarkerLease> markers = new List<UnityWorldMarkerLease>();
        private UiLayoutRect[] reservations = Array.Empty<UiLayoutRect>();
        private UiWorldMarkerPlacement[] placements = Array.Empty<UiWorldMarkerPlacement>();
        private FramePaint[] paints = Array.Empty<FramePaint>();
        private int[] drawOrder = Array.Empty<int>();
        private UiHost? renderer;
        private TopiaForgeContainer? layer;
        private Canvas? canvas;

        internal UnityWorldMarkerHub(UiGameplayGate gameplay, UnityUiHudPlacement hud, UnityEntityRegistry entities)
        {
            this.gameplay = gameplay;
            this.hud = hud;
            World = new UnityWorldMarkerScene(entities);
        }

        internal UnityWorldMarkerScene World { get; }
        internal bool IsDisposed { get; private set; }
        internal bool InGameplay => gameplay.IsGameplay;

        internal void Add(UnityWorldMarkerLease lease)
        {
            if (IsDisposed) throw new ObjectDisposedException(nameof(UnityWorldMarkerHub));
            EnsureFrames(markers.Count + 1);
            try
            {
                lease.AttachView(EnsureLayer());
                markers.Add(lease);
            }
            catch
            {
                lease.ReleaseView();
                if (markers.Count == 0) DestroyLayer();
                throw;
            }
        }

        internal void Remove(UnityWorldMarkerLease lease)
        {
            var removed = markers.Remove(lease);
            try { lease.ReleaseView(); }
            finally
            {
                if (removed) Array.Clear(paints, 0, paints.Length);
                if (markers.Count == 0) DestroyLayer();
            }
        }

        internal void Prune()
        {
            for (var index = markers.Count - 1; index >= 0; index--)
                if (!markers[index].IsAlive) markers[index].Dispose();
        }

        internal void Render(float unscaledDelta)
        {
            if (IsDisposed) return;
            Prune();
            if (markers.Count == 0) return;
            var currentCanvas = canvas;
            if (!InGameplay || currentCanvas == null || currentCanvas.scaleFactor <= 0f || !camera.TryRead(out var frame))
            {
                foreach (var marker in markers) marker.View?.Hide();
                return;
            }

            var viewport = UnityWorldMarkerCamera.Pixels(currentCanvas.pixelRect);
            var scale = currentCanvas.scaleFactor;
            if (!viewport.HasArea)
            {
                foreach (var marker in markers) marker.View?.Hide();
                return;
            }
            var occupied = ReadReservations();
            var count = markers.Count;
            for (var index = 0; index < count; index++)
            {
                var marker = markers[index];
                placements[index] = Measure(marker, frame, scale, occupied, out paints[index]);
                if (!placements[index].Visible) marker.View?.Hide();
            }

            var visible = UiWorldMarkerProjection.ResolveOverlap(placements.AsSpan(0, count), drawOrder);
            for (var order = 0; order < visible; order++)
            {
                var index = drawOrder[order];
                var view = markers[index].View!;
                if (view.Rect.GetSiblingIndex() != order) view.Rect.SetSiblingIndex(order);
                view.Present(placements[index], viewport, scale, paints[index].Mask, paints[index].Accessibility, unscaledDelta);
            }
        }

        private UiWorldMarkerPlacement Measure(UnityWorldMarkerLease marker, in UnityWorldMarkerFrame frame,
            float canvasScale, ReadOnlySpan<UiLayoutRect> occupied, out FramePaint paint)
        {
            paint = default;
            if (marker.View == null || !World.TryAnchor(marker.Target, out var anchor, out var self, out var player)) return default;
            var projected = frame.Project(anchor);
            var request = marker.Request;
            if (!float.IsFinite(projected.Distance) || projected.Distance >= request.MaximumDistance) return default;
            marker.Appearance.Paint(marker.Owner.ThemeScope, out var descriptor, out var font, out var image);
            var accessibility = marker.Owner.Host.EffectiveAccessibility;
            var viewport = frame.ForViewer(accessibility.UiScale);
            var range = request.DistanceShown
                ? marker.FormatDistance(projected.Distance, descriptor.GetText(UiTextStyle.Label).IsUppercase) : null;
            var labelSize = marker.View.Measure(request, descriptor, font, accessibility.HighContrast, range,
                (float)viewport.PixelsPerUnit, canvasScale);
            var place = UiWorldMarkerProjection.Place(request, projected, viewport, labelSize, player, false, occupied);
            if (place.Visible && !place.OnEdge && (player || !request.ThroughWalls) &&
                World.IsBlocked(frame.Position, anchor, self))
                return UiWorldMarkerProjection.Place(request, projected, viewport, labelSize, player, true, occupied);
            paint = new FramePaint(image, accessibility);
            return place;
        }

        private ReadOnlySpan<UiLayoutRect> ReadReservations()
        {
            var count = hud.MarkerReservationCapacity;
            if (reservations.Length < count) reservations = new UiLayoutRect[count];
            return reservations.AsSpan(0, hud.CopyMarkerReservations(reservations));
        }

        private void EnsureFrames(int count)
        {
            if (placements.Length >= count) return;
            var capacity = Math.Max(UiWorldMarkerProjection.MaximumMarkers, Math.Max(count, placements.Length * 2));
            placements = new UiWorldMarkerPlacement[capacity];
            paints = new FramePaint[capacity];
            drawOrder = new int[capacity];
        }

        private TopiaForgeContainer EnsureLayer()
        {
            if (layer != null && layer.Go != null) return layer;
            if (renderer == null)
            {
                renderer = TopiaForgeUi.Create(new TopiaForgeUiOptions { OwnerId = "topiaforge.world-markers" });
                renderer.LayerLost += OnLayerLost;
            }
            layer = renderer.KitLayer("viewer", TopiaForgeLayerPriority.WorldMarkers, TopiaForgeScheme.Hud,
                interactive: false, persistent: true);
            canvas = layer.Go.GetComponent<Canvas>();
            layer.Go.AddComponent<UnityWorldMarkerDriver>().Owner = this;
            return layer;
        }

        private void OnLayerLost(GameObject root)
        {
            if (!ReferenceEquals(root, layer?.Go)) return;
            layer = null;
            canvas = null;
            if (IsDisposed || markers.Count == 0) return;
            try
            {
                var replacement = EnsureLayer();
                foreach (var marker in markers) marker.AttachView(replacement);
            }
            catch (Exception)
            {
                while (markers.Count != 0) markers[markers.Count - 1].Dispose();
            }
        }

        private void DestroyLayer()
        {
            var previous = layer;
            layer = null;
            canvas = null;
            previous?.Destroy();
        }

        public void Dispose()
        {
            UnityMainThreadGuard.AssertCurrent();
            if (IsDisposed) return;
            IsDisposed = true;
            while (markers.Count != 0) markers[markers.Count - 1].Dispose();
            DestroyLayer();
            var host = renderer;
            renderer = null;
            if (host == null) return;
            host.LayerLost -= OnLayerLost;
            host.Dispose();
        }

        private readonly struct FramePaint
        {
            internal FramePaint(Sprite? mask, TopiaForgeEffectiveAccessibility accessibility)
            { Mask = mask; Accessibility = accessibility; }

            internal Sprite? Mask { get; }
            internal TopiaForgeEffectiveAccessibility Accessibility { get; }
        }
    }

    [DefaultExecutionOrder(10001)]
    internal sealed class UnityWorldMarkerDriver : MonoBehaviour
    {
        internal UnityWorldMarkerHub? Owner { get; set; }

        private void LateUpdate() => Owner?.Render(Time.unscaledDeltaTime);
        private void OnDestroy() => Owner = null;
    }
}
