using System;

namespace TopiaForge.Mods
{
    internal static class UiDecorationGeometry
    {
        internal const double BadgeInset = 8d;
        internal const double StrongFrameStroke = 3d;

        internal static UiLayoutOutsets CardPadding(UiCard card, UiThemeDecoration? artwork)
        {
            var padding = card.Padding ?? new UiInsets(UiSpace.Lg);
            var left = (double)padding.Left;
            var top = (double)padding.Top;
            var right = (double)padding.Right;
            var bottom = (double)padding.Bottom;
            if (artwork is { Mode: UiThemeDecorationMode.Band } band)
            {
                switch (band.Edge)
                {
                    case UiThemeDecorationEdge.Left: left += band.Thickness; break;
                    case UiThemeDecorationEdge.Top: top += band.Thickness; break;
                    case UiThemeDecorationEdge.Right: right += band.Thickness; break;
                    case UiThemeDecorationEdge.Bottom: bottom += band.Thickness; break;
                }
            }
            return new UiLayoutOutsets(left, top, right, bottom);
        }

        internal static bool FrameFits(UiThemeSlice borders, UiLayoutOutsets padding) =>
            borders.Left <= padding.Left && borders.Top <= padding.Top &&
            borders.Right <= padding.Right && borders.Bottom <= padding.Bottom;

        internal static UiLayoutRect RotatedBounds(UiLayoutRect rectangle, UiLayoutRect node, float clockwiseDegrees)
            => default(UiDecorationRotation).Then(node, clockwiseDegrees).Bounds(rectangle);
    }

    internal readonly struct UiDecorationRotation
    {
        private readonly double cosine;
        private readonly double sine;
        private readonly double x;
        private readonly double y;

        private UiDecorationRotation(double cosine, double sine, double x, double y)
        {
            this.cosine = cosine;
            this.sine = sine;
            this.x = x;
            this.y = y;
            Active = true;
        }

        internal bool Active { get; }

        internal UiDecorationRotation Then(UiLayoutRect node, float clockwiseDegrees)
        {
            if (clockwiseDegrees == 0f) return this;
            var radians = clockwiseDegrees * (Math.PI / 180d);
            var cosine = Math.Cos(radians);
            var sine = Math.Sin(radians);
            var pivotX = node.X + node.Width / 2d;
            var pivotY = node.Y + node.Height / 2d;
            var translateX = pivotX * (1d - cosine) + pivotY * sine;
            var translateY = pivotY * (1d - cosine) - pivotX * sine;
            if (!Active) return new UiDecorationRotation(cosine, sine, translateX, translateY);
            return new UiDecorationRotation(this.cosine * cosine - this.sine * sine,
                this.sine * cosine + this.cosine * sine,
                x + this.cosine * translateX - this.sine * translateY,
                y + this.sine * translateX + this.cosine * translateY);
        }

        internal UiLayoutRect Bounds(UiLayoutRect rectangle)
        {
            if (!Active || !rectangle.HasArea) return rectangle;
            var centreX = rectangle.X + rectangle.Width / 2d;
            var centreY = rectangle.Y + rectangle.Height / 2d;
            var width = Math.Abs(cosine) * rectangle.Width + Math.Abs(sine) * rectangle.Height;
            var height = Math.Abs(sine) * rectangle.Width + Math.Abs(cosine) * rectangle.Height;
            return new UiLayoutRect(x + cosine * centreX - sine * centreY - width / 2d,
                y + sine * centreX + cosine * centreY - height / 2d, width, height);
        }

        internal bool SameAs(UiDecorationRotation other) => Active == other.Active &&
            cosine == other.cosine && sine == other.sine && x == other.x && y == other.y;
    }
}
