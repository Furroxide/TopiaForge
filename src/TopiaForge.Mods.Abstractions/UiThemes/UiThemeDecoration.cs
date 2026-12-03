using System;

namespace TopiaForge.Mods
{
    internal enum UiThemeDecorationMode { Frame, Band, Background }
    internal enum UiThemeDecorationEdge { Top, Bottom, Left, Right }

    internal sealed class UiThemeDecoration
    {
        internal UiThemeDecoration(UiThemeDecorationMode mode, UiThemeImage image, UiThemeDecorationEdge? edge,
            float thickness, UiTone? tone, float opacity)
        {
            Mode = mode;
            Image = image;
            Edge = edge;
            Thickness = thickness;
            Tone = tone;
            Opacity = opacity;
        }

        internal UiThemeDecorationMode Mode { get; }
        internal UiThemeImage Image { get; }
        internal UiThemeDecorationEdge? Edge { get; }
        internal float Thickness { get; }
        internal UiTone? Tone { get; }
        internal float Opacity { get; }
    }

    /// <summary>The four source-pixel borders of a sprite. One source pixel is one reference unit.</summary>
    internal readonly struct UiThemeSlice : IEquatable<UiThemeSlice>
    {
        private const int MaximumImageEdge = 2048;

        internal UiThemeSlice(int left, int top, int right, int bottom)
        {
            Left = left;
            Top = top;
            Right = right;
            Bottom = bottom;
        }

        internal int Left { get; }
        internal int Top { get; }
        internal int Right { get; }
        internal int Bottom { get; }

        internal static UiThemeSlice? Read(UiThemeJsonObject item, int? width, int? height)
        {
            if (!item.Has("slice")) return null;
            var value = item.Object("slice");
            value.Allow("left", "top", "right", "bottom");
            var slice = new UiThemeSlice(
                value.RequiredInteger("left", 0, MaximumImageEdge - 1),
                value.RequiredInteger("top", 0, MaximumImageEdge - 1),
                value.RequiredInteger("right", 0, MaximumImageEdge - 1),
                value.RequiredInteger("bottom", 0, MaximumImageEdge - 1));
            if (!slice.Fits(width ?? MaximumImageEdge, height ?? MaximumImageEdge))
                throw UiThemeDataException.Invalid(value.Path, "Slice borders must leave a positive sprite interior.");
            return slice;
        }

        internal bool Fits(double width, double height) => Left + Right < width && Top + Bottom < height;

        public bool Equals(UiThemeSlice other) =>
            Left == other.Left && Top == other.Top && Right == other.Right && Bottom == other.Bottom;

        public override bool Equals(object? obj) => obj is UiThemeSlice other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Left, Top, Right, Bottom);
    }
}
