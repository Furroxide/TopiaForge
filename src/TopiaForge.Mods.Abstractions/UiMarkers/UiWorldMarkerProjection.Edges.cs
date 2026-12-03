using System;

namespace TopiaForge.Mods
{
    internal static partial class UiWorldMarkerProjection
    {
        private enum MarkerEdge { Left, Right, Top, Bottom }

        private static bool TryPlaceEdge(in UiWorldMarkerAnchor anchor, in UiWorldMarkerViewport viewport,
            UiLayoutExtent size, ReadOnlySpan<UiLayoutRect> reservations, out UiLayoutRect row, out MarkerEdge edge,
            out float arrow)
        {
            row = default;
            edge = default;
            arrow = 0f;
            var dx = anchor.DirectionX;
            var dy = anchor.DirectionY;
            if (!double.IsFinite(dx) || !double.IsFinite(dy)) return false;
            if (Math.Abs(dx) + Math.Abs(dy) <= anchor.Distance * 1e-6d)
            {
                // Straight behind the viewer has no lateral bearing. Use the lower edge consistently.
                dx = 0d;
                dy = 1d;
            }
            var angle = Math.Atan2(dy, dx) * (180d / Math.PI);
            arrow = (float)(angle < 0d ? angle + 360d : angle);

            var safe = viewport.SafeArea;
            var screen = viewport.Screen;
            var left = safe.X + size.Width * .5d;
            var right = Math.Max(left, safe.Right - size.Width * .5d);
            var top = safe.Y + size.Height * .5d;
            var bottom = Math.Max(top, safe.Bottom - size.Height * .5d);
            var centerX = Math.Clamp(screen.X + screen.Width * .5d, left, right);
            var centerY = Math.Clamp(screen.Y + screen.Height * .5d, top, bottom);
            var travelX = Travel(dx, centerX, left, right);
            var travelY = Travel(dy, centerY, top, bottom);
            var travel = Math.Min(travelX, travelY);
            var desiredX = Math.Clamp(centerX + dx * travel, left, right) - size.Width * .5d;
            var desiredY = Math.Clamp(centerY + dy * travel, top, bottom) - size.Height * .5d;
            var preferred = travelX <= travelY
                ? dx > 0d ? MarkerEdge.Right : MarkerEdge.Left
                : dy > 0d ? MarkerEdge.Bottom : MarkerEdge.Top;

            var desired = new UiLayoutRect(desiredX, desiredY, size.Width, size.Height);
            if (TrySlide(preferred, desired, safe, reservations, out row))
            {
                edge = preferred;
                return true;
            }

            // When a HUD reservation fills the desired edge, keep the closest usable edge instead.
            var bestDistance = double.PositiveInfinity;
            for (var candidateEdge = MarkerEdge.Left; candidateEdge <= MarkerEdge.Bottom; candidateEdge++)
            {
                if (candidateEdge == preferred || !TrySlide(candidateEdge, desired, safe, reservations, out var candidate)) continue;
                var x = candidate.X - desired.X;
                var y = candidate.Y - desired.Y;
                var distance = x * x + y * y;
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                row = candidate;
                edge = candidateEdge;
            }
            return row.HasArea;
        }

        private static double Travel(double direction, double origin, double low, double high) =>
            direction == 0d ? double.PositiveInfinity : ((direction > 0d ? high : low) - origin) / direction;

        private static bool TrySlide(MarkerEdge edge, UiLayoutRect desired, UiLayoutRect safe, ReadOnlySpan<UiLayoutRect> reservations,
            out UiLayoutRect row)
        {
            var vertical = edge is MarkerEdge.Left or MarkerEdge.Right;
            var extent = vertical ? desired.Height : desired.Width;
            var start = vertical ? safe.Y : safe.X;
            var end = Math.Max(start, (vertical ? safe.Bottom : safe.Right) - extent);
            var position = Math.Clamp(vertical ? desired.Y : desired.X, start, end);
            var fixedAxis = edge switch
            {
                MarkerEdge.Left => safe.X,
                MarkerEdge.Right => safe.Right - desired.Width,
                MarkerEdge.Top => safe.Y,
                _ => safe.Bottom - desired.Height,
            };
            row = AtPosition(vertical, position, fixedAxis, desired);
            if (Fits(row, safe, reservations)) return true;

            // A closest clear position must touch the boundary of an obstruction or the end of this edge.
            var best = default(UiLayoutRect);
            var delta = double.PositiveInfinity;
            Consider(start, vertical, position, fixedAxis, desired, safe, reservations, ref best, ref delta);
            Consider(end, vertical, position, fixedAxis, desired, safe, reservations, ref best, ref delta);
            foreach (var reservation in reservations)
            {
                if (!reservation.HasArea) continue;
                var before = (vertical ? reservation.Y : reservation.X) - extent;
                var after = vertical ? reservation.Bottom : reservation.Right;
                Consider(before, vertical, position, fixedAxis, desired, safe, reservations, ref best, ref delta);
                Consider(after, vertical, position, fixedAxis, desired, safe, reservations, ref best, ref delta);
            }
            row = best;
            return row.HasArea;
        }

        private static void Consider(double position, bool vertical, double desired, double fixedAxis, UiLayoutRect size,
            UiLayoutRect safe, ReadOnlySpan<UiLayoutRect> reservations, ref UiLayoutRect best, ref double distance)
        {
            var nextDistance = Math.Abs(position - desired);
            if (nextDistance >= distance) return;
            var next = AtPosition(vertical, position, fixedAxis, size);
            if (!Fits(next, safe, reservations)) return;
            distance = nextDistance;
            best = next;
        }

        private static UiLayoutRect AtPosition(bool vertical, double position, double fixedAxis, UiLayoutRect size) =>
            new UiLayoutRect(vertical ? fixedAxis : position, vertical ? position : fixedAxis, size.Width, size.Height);

        private static bool Fits(UiLayoutRect row, UiLayoutRect safe, ReadOnlySpan<UiLayoutRect> reservations)
        {
            if (!safe.Contains(row)) return false;
            foreach (var reservation in reservations)
                if (row.Intersects(reservation)) return false;
            return true;
        }
    }
}
