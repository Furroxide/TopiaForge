using System;

namespace TopiaForge.Mods
{
    internal enum UiStepTextPart { Number, Label, Status, Detail, CountdownLabel, CountdownDigits }

    internal delegate UiLayoutExtent UiMeasureStepText(int step, UiStepTextPart part, double maximumWidth);

    /// <summary>A step's backplate and the measured child rectangles relative to it.</summary>
    internal readonly struct UiStepPlacement
    {
        internal UiStepPlacement(UiLayoutRect bounds, UiLayoutRect marker, UiLayoutRect label, UiLayoutRect status,
            UiLayoutRect detail, UiLayoutRect countdownLabel, UiLayoutRect countdownDigits, UiLayoutRect countdownCue)
        {
            Bounds = bounds;
            Marker = marker;
            Label = label;
            Status = status;
            Detail = detail;
            CountdownLabel = countdownLabel;
            CountdownDigits = countdownDigits;
            CountdownCue = countdownCue;
        }

        internal UiLayoutRect Bounds { get; }
        internal UiLayoutRect Marker { get; }
        internal UiLayoutRect Label { get; }
        internal UiLayoutRect Status { get; }
        internal UiLayoutRect Detail { get; }
        internal UiLayoutRect CountdownLabel { get; }
        internal UiLayoutRect CountdownDigits { get; }
        internal UiLayoutRect CountdownCue { get; }

        internal UiStepPlacement Translate(double x, double y) => new UiStepPlacement(
            Bounds.Translate(x, y), Marker, Label, Status, Detail, CountdownLabel, CountdownDigits, CountdownCue);
    }

    /// <summary>Measures steps in reference units, preserving their text metrics on each row.</summary>
    internal static class UiStepsLayout
    {
        private const double CardPadding = 8d;
        private const double CardGap = 8d;
        private const double PartGap = 4d;
        private const double MinimumMarker = 32d;
        internal const double GlyphSize = 18d;

        internal static double GeometryScale(double uiScale) => Math.Max(1d, uiScale) / uiScale;

        internal static UiLayoutRect GlyphBounds(UiLayoutRect marker, double scale) =>
            Center(marker, GlyphSize * scale, GlyphSize * scale);

        internal static UiLayoutRect DashBounds(UiLayoutRect marker, double scale) =>
            Center(marker, 12d * scale, 3d * scale);

        private static UiLayoutRect Center(UiLayoutRect bounds, double width, double height) =>
            new UiLayoutRect(bounds.X + (bounds.Width - width) / 2d, bounds.Y + (bounds.Height - height) / 2d, width, height);

        /// <remarks>
        /// Text measurers wrap labels and detail at the supplied width and report the readable extent.
        /// An extent greater than the available space remains visible to composition admission.
        /// </remarks>
        internal static UiLayoutExtent Arrange(UiSteps steps, double maximumWidth, double geometryScale,
            UiLayoutOutsets shadow, UiMeasureStepText measure, Span<UiStepPlacement> placements)
        {
            if (placements.Length < steps.Steps.Count) throw new ArgumentException("Each step needs a placement slot.", nameof(placements));

            var vertical = steps.Direction == UiAxis.Vertical;
            var outerGap = CardGap * geometryScale;
            var shadowWidth = shadow.Left + shadow.Right;
            var shadowHeight = shadow.Top + shadow.Bottom;
            var cardWidth = Math.Max(0d, maximumWidth - shadowWidth);
            var x = 0d;
            var y = 0d;
            var rowHeight = 0d;
            var width = 0d;
            for (var index = 0; index < steps.Steps.Count; index++)
            {
                var step = MeasureStep(steps.Steps[index], index, cardWidth, vertical, geometryScale, measure);
                var outerWidth = step.Bounds.Width + shadowWidth;
                var outerHeight = step.Bounds.Height + shadowHeight;
                var next = x == 0d ? 0d : x + outerGap;
                if (x > 0d && (vertical || next + outerWidth > maximumWidth))
                {
                    y += rowHeight + outerGap;
                    rowHeight = 0d;
                    next = 0d;
                }

                placements[index] = step.Translate(next + shadow.Left, y + shadow.Top);
                rowHeight = Math.Max(rowHeight, outerHeight);
                x = next + outerWidth;
                width = Math.Max(width, x);
            }

            return new UiLayoutExtent(width, y + rowHeight);
        }

        private static UiStepPlacement MeasureStep(UiStep step, int index, double maximumWidth, bool expand,
            double scale, UiMeasureStepText measure)
        {
            var pad = CardPadding * scale;
            var gap = PartGap * scale;
            var number = measure(index, UiStepTextPart.Number, double.PositiveInfinity);
            var markerSize = Math.Max(MinimumMarker * scale, Math.Max(number.Width, number.Height) + 12d * scale);
            var marker = new UiLayoutRect(pad, pad, markerSize, markerSize);
            var textLeft = marker.Right + gap;
            var maximumTextWidth = Math.Max(0d, maximumWidth - textLeft - pad);
            var textWidth = 0d;
            var bottom = pad;
            var label = PlaceLine(measure(index, UiStepTextPart.Label, maximumTextWidth), textLeft, ref bottom, gap, ref textWidth);
            var status = PlaceLine(measure(index, UiStepTextPart.Status, maximumTextWidth), textLeft, ref bottom, gap, ref textWidth);
            var detail = step.Detail == null ? default : PlaceLine(measure(index, UiStepTextPart.Detail, maximumTextWidth),
                textLeft, ref bottom, gap, ref textWidth);

            var countdownLabel = default(UiLayoutRect);
            var countdownDigits = default(UiLayoutRect);
            var countdownCue = default(UiLayoutRect);
            if (step.Countdown is { } timer)
            {
                countdownLabel = PlaceLine(measure(index, UiStepTextPart.CountdownLabel, maximumTextWidth),
                    textLeft, ref bottom, gap, ref textWidth);
                var digits = measure(index, UiStepTextPart.CountdownDigits, double.PositiveInfinity);
                var cueSize = timer.Thresholds != null ? GlyphSize * scale : 0d;
                var widthBeforeDigits = cueSize > 0d ? cueSize + gap : 0d;
                var lineHeight = Math.Max(digits.Height, cueSize);
                countdownDigits = new UiLayoutRect(textLeft + widthBeforeDigits, bottom + (lineHeight - digits.Height) / 2d,
                    digits.Width, digits.Height);
                if (cueSize > 0d)
                    countdownCue = new UiLayoutRect(textLeft, bottom + (lineHeight - cueSize) / 2d, cueSize, cueSize);
                textWidth = Math.Max(textWidth, widthBeforeDigits + digits.Width);
                bottom += lineHeight + gap;
            }

            var width = textLeft + textWidth + pad;
            if (expand && double.IsFinite(maximumWidth))
                width = Math.Max(width, maximumWidth);
            var height = Math.Max(marker.Bottom, bottom - gap) + pad;
            return new UiStepPlacement(new UiLayoutRect(0, 0, width, height), marker, label, status,
                detail, countdownLabel, countdownDigits, countdownCue);
        }

        private static UiLayoutRect PlaceLine(UiLayoutExtent extent, double x, ref double bottom, double gap, ref double width)
        {
            if (extent.Width <= 0d || extent.Height <= 0d) return default;
            var rectangle = new UiLayoutRect(x, bottom, extent.Width, extent.Height);
            bottom = rectangle.Bottom + gap;
            width = Math.Max(width, extent.Width);
            return rectangle;
        }
    }
}
