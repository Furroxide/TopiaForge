using System;

namespace TopiaForge.Mods
{
    internal enum UiCaptionBearing { None, Left, Right, Behind }

    /// <summary>Physical caption geometry independent of the creator's canvas or chosen kit theme.</summary>
    internal readonly struct UiCaptionViewport
    {
        internal const float MaximumWidth = 360f;
        internal const float PaddingX = 12f;
        private const double BandWidthFraction = .60d;
        private const float SubtitleGap = 16f;
        private const float BubbleGap = 8f;
        private const float FullOpacityRange = 16f;
        internal const float MaximumBubbleRange = 20f;

        internal UiCaptionViewport(UiLayoutRect canvas, UiLayoutRect platform, int screenWidth, int screenHeight,
            float canvasScale, float accessibilityScale)
        {
            Canvas = canvas;
            CanvasScale = canvasScale;
            var referenceScale = UiHudViewport.ScreenScale(screenWidth, screenHeight);
            UnitsToPixels = referenceScale * Math.Max(1f, accessibilityScale);
            var margin = UiHudViewport.SafeMargin * referenceScale;
            var game = new UiLayoutRect(margin, margin, screenWidth - 2d * margin, screenHeight - 2d * margin);
            var usable = game.Intersect(canvas).Intersect(platform);
            var bandBottom = Math.Min(usable.Bottom, screenHeight * (1d - UiHudViewport.SubtitleFraction) - SubtitleGap * UnitsToPixels);
            BandArea = new UiLayoutRect(usable.X, usable.Y, usable.Width, Math.Max(0d, bandBottom - usable.Y));
            Width = Math.Min(usable.Width * BandWidthFraction, MaximumWidth * UnitsToPixels);
        }

        internal UiLayoutRect Canvas { get; }
        internal UiLayoutRect BandArea { get; }
        internal float CanvasScale { get; }
        internal float UnitsToPixels { get; }
        internal double Width { get; }
        internal bool IsUsable => BandArea.HasArea && Width > 2d * PaddingX * UnitsToPixels &&
            CanvasScale > 0f && UnitsToPixels > 0f;
        internal float NativePerUnit => UnitsToPixels / CanvasScale;
        internal double LogicalWidth => Width / UnitsToPixels;
        internal double BodyWidth => LogicalWidth - 2d * PaddingX;

        internal UiLayoutRect BandRow(double height, double bottom)
        {
            var y = bottom - height * UnitsToPixels;
            return y >= BandArea.Y ? new UiLayoutRect(BandArea.X + (BandArea.Width - Width) * .5d, y, Width, height * UnitsToPixels) : default;
        }

        internal UiLayoutRect Bubble(double height, in UiWorldMarkerAnchor head, in UiLayoutRect aboveBand)
        {
            var upper = BandArea;
            var bottom = Math.Min(head.Y - BubbleGap * UnitsToPixels, aboveBand.HasArea ? aboveBand.Y : upper.Bottom);
            var y = bottom - height * UnitsToPixels;
            if (y < upper.Y) return default;
            var x = Math.Clamp(head.X - Width * .5d, upper.X, upper.Right - Width);
            return new UiLayoutRect(x, y, Width, height * UnitsToPixels);
        }

        internal static UiCaptionBearing Direction(in UiWorldMarkerAnchor source, in UiLayoutRect screen) =>
            source.IsOnScreen(screen) ? UiCaptionBearing.None : !source.InFront ? UiCaptionBearing.Behind :
            source.DirectionX < 0d ? UiCaptionBearing.Left : UiCaptionBearing.Right;

        internal static float BubbleAlpha(float distance) =>
            Math.Clamp((MaximumBubbleRange - distance) / (MaximumBubbleRange - FullOpacityRange), 0f, 1f);
    }
}
