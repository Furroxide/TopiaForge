using System;

namespace TopiaForge.Mods.Testing
{
    internal sealed partial class FakeUiTreeCapture
    {
        private UiLayoutLeafMeasurement MeasureSteps(UiSteps steps, UiLayoutConstraints limits)
        {
            Span<UiStepPlacement> slots = stackalloc UiStepPlacement[UiSteps.MaximumSteps];
            var extent = ArrangeSteps(steps, limits.MaxWidth, slots);
            return new UiLayoutLeafMeasurement(extent, UiLayoutPaintKind.Protected);
        }

        private UiLayoutExtent ArrangeSteps(UiSteps steps, double width, Span<UiStepPlacement> slots)
        {
            var shadow = UiLayoutDecoration.ResolveComponent(theme.Descriptor, UiThemeTarget.Steps, default,
                preferences.HighContrast).ShadowOutsets;
            return UiStepsLayout.Arrange(steps, width, UiStepsLayout.GeometryScale(preferences.UiScale),
                shadow, MeasurePart, slots);

            UiLayoutExtent MeasurePart(int stepIndex, UiStepTextPart part, double maximumWidth)
            {
                var step = steps.Steps[stepIndex];
                if (part == UiStepTextPart.CountdownDigits)
                {
                    var digits = UiCountdownFormatting.Digits(int.MaxValue, step.Countdown!.Format).Length;
                    var cell = MeasureText("0", UiTextStyle.Mono, float.PositiveInfinity, wrap: false);
                    return new UiLayoutExtent(digits * cell.Width / layoutScale, cell.Height / layoutScale);
                }

                var mark = UiStepPresentation.For(step.Status, stepIndex);
                var (text, style, wrap) = part switch
                {
                    UiStepTextPart.Number => (mark.Number ?? string.Empty, UiTextStyle.Label, false),
                    UiStepTextPart.Label => (step.Label, UiTextStyle.Label, true),
                    UiStepTextPart.Status => (mark.Word, UiTextStyle.Caption, false),
                    UiStepTextPart.Detail => (step.Detail ?? string.Empty, UiTextStyle.Caption, true),
                    UiStepTextPart.CountdownLabel => (UiStepPresentation.CountdownLabel(step.Countdown!), UiTextStyle.Label, true),
                    _ => throw new ArgumentOutOfRangeException(nameof(part)),
                };
                var available = (float)(maximumWidth * layoutScale);
                var measured = MeasureText(text, style, available, wrap);
                return new UiLayoutExtent(ToReferenceUnits(measured.Width, maximumWidth), measured.Height / layoutScale);
            }
        }

        private void PaintSteps(UiSteps steps, string path, UiCaptureRect bounds, UiCaptureRect clip)
        {
            Span<UiStepPlacement> slots = stackalloc UiStepPlacement[UiSteps.MaximumSteps];
            _ = ArrangeSteps(steps, bounds.Width / (double)layoutScale, slots);
            Add(path, steps.Id, nameof(UiSteps), bounds, clip,
                new UiCaptureNodeContent("", "Steps", 0, 0, ArtFlags(false)), default);
            for (var index = 0; index < steps.Steps.Count; index++)
                PaintStep(steps.Steps[index], index, slots[index], ChildPath(path, index), bounds, clip);
        }

        private void PaintStep(UiStep step, int index, UiStepPlacement slot, string path, UiCaptureRect sequence, UiCaptureRect clip)
        {
            var state = UiStepPresentation.For(step.Status, index);
            var group = ScreenRect(slot.Bounds, sequence.X, sequence.Y);
            var decoration = UiLayoutDecoration.ResolveComponent(theme.Descriptor, UiThemeTarget.Steps,
                new UiLayoutExtent(slot.Bounds.Width, slot.Bounds.Height), preferences.HighContrast);
            var pair = scheme.GetPair(decoration.Fill);
            var mark = scheme.ResolveForeground(state.Tone, decoration.Fill);
            var border = (float)decoration.BorderWidth * layoutScale;
            var flags = ArtFlags(false) | UiCaptureNodeFlags.RequiresNonColorCue | UiCaptureNodeFlags.HasNonColorCue;
            var (clock, epoch) = surface.CaptureClock();
            var geometry = UiStepsLayout.GeometryScale(preferences.UiScale);
            Add(path, null, nameof(UiStep), group, clip,
                new UiCaptureNodeContent("", step.Label + ", " + state.Word, 0, 0, flags,
                    state: step.Status.ToString(), stateText: state.Word),
                DecorationPaint(decoration, null, pair.Fill, border));
            if (border > 0)
                Add(path + "/edge", null, "StepBoundary", group, clip, MeaningfulEdge,
                    DecorationPaint(decoration, scheme.ResolveBoundary(backdrop), scheme.GetPair(backdrop).Fill, border));
            if (state.Active)
            {
                var motion = preferences.ReducedMotion ? 0f : preferences.MotionIntensity;
                var stroke = (float)UiStepPresentation.RingStroke(clock, motion, preferences.HighContrast, geometry) * layoutScale;
                if (stroke > 0f)
                    Add(path + "/ring", null, "StepActiveRing", Part(slot.Marker), clip, ReadableMark,
                        new UiCaptureNodePaint(mark, pair.Fill, borderWidth: stroke));
            }
            if (state.Number is { } number)
                Line("/number", "StepNumber", slot.Marker, number, UiTextStyle.Label, mark);
            if (state.Glyph is { } glyph)
                Add(path + "/glyph:" + glyph, null, "StepGlyph", Part(UiStepsLayout.GlyphBounds(slot.Marker, geometry)),
                    clip, ReadableMark, new UiCaptureNodePaint(mark, pair.Fill));
            if (state.Dash)
                Add(path + "/dash", null, "StepDash", Part(UiStepsLayout.DashBounds(slot.Marker, geometry)),
                    clip, ReadableMark, new UiCaptureNodePaint(mark, pair.Fill));
            Line("/label", "StepLabel", slot.Label, step.Label, UiTextStyle.Label, pair.On);
            Line("/status", "StepStatus", slot.Status, state.Word, UiTextStyle.Caption, mark);
            if (step.Detail is { } detail)
                Line("/detail", "StepDetail", slot.Detail, detail, UiTextStyle.Caption,
                    scheme.ResolveForeground(UiTone.Muted, decoration.Fill));

            if (step.Countdown is { } timer)
            {
                var remaining = UiStepPresentation.Remaining(timer, clock, epoch);
                var seconds = UiCountdownFormatting.WholeSeconds(remaining);
                var digits = UiCountdownFormatting.Digits(seconds, timer.Format);
                var status = UiStatusPresentation.For(timer, remaining);
                var ink = scheme.ResolveForeground(status.Tone, decoration.Fill);
                if (slot.CountdownLabel.HasArea)
                    Line("/countdown-label", "StepCountdownLabel", slot.CountdownLabel,
                        UiStepPresentation.CountdownLabel(timer), UiTextStyle.Label, ink);
                var caption = TextContent(digits, UiTextStyle.Mono, ArtFlags(false)).WithStatus(status.Level.ToString(), seconds);
                Add(path + "/digits", timer.Id, "StepCountdownDigits", Part(slot.CountdownDigits), clip,
                    caption, new UiCaptureNodePaint(ink, pair.Fill));
                if (status.Glyph is { } cue)
                    Add(path + "/countdown-cue:" + cue, null, "StepCountdownCue", Part(slot.CountdownCue), clip,
                        ReadableMark, new UiCaptureNodePaint(ink, pair.Fill));
            }

            UiCaptureRect Part(UiLayoutRect rectangle) => ScreenRect(rectangle, group.X, group.Y);

            void Line(string suffix, string kind, UiLayoutRect rectangle, string value, UiTextStyle style, UiThemeColor ink) =>
                Add(path + suffix, null, kind, Part(rectangle), clip, TextContent(value, style, ArtFlags(false)),
                    new UiCaptureNodePaint(ink, pair.Fill));
        }
    }
}
