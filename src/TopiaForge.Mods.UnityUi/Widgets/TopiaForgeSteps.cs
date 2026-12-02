using System;
using System.Globalization;
using TMPro;
using TopiaForge.Mods;
using UnityEngine;
using UnityEngine.UI;

namespace TopiaForge.Mods.UnityUi
{
    /// <summary>Retains the measured native views for a presentation-only step sequence.</summary>
    internal sealed partial class TopiaForgeSteps
    {
        private readonly TopiaForgeContainer host;
        private readonly UiSteps source;
        private readonly Func<double> clock;
        private readonly Func<string> epoch;
        private readonly bool hasCountdowns;
        private readonly StepCard[] cards;
        private readonly StepCard? active;
        private readonly UiStepPlacement[] placements;
        private readonly UiMeasureStepText measureText;
        private bool highContrast;
        private double geometryScale = 1d;
        private bool painted;

        internal TopiaForgeSteps(TopiaForgeContainer host, UiSteps source, Func<double> clock, Func<string> epoch)
        {
            this.host = host;
            this.source = source;
            this.clock = clock;
            this.epoch = epoch;
            hasCountdowns = source.Deadlines.Count > 0;
            cards = new StepCard[source.Steps.Count];
            placements = new UiStepPlacement[cards.Length];
            measureText = MeasureText;
            for (var index = 0; index < cards.Length; index++)
            {
                var step = source.Steps[index];
                var parent = host.CreateChild("Step " + (index + 1).ToString(CultureInfo.InvariantCulture));
                cards[index] = new StepCard(parent, step, UiStepPresentation.For(step.Status, index));
                if (step.Status == UiStepStatus.Active) active = cards[index];
            }

            if (active != null || hasCountdowns)
                host.Go.AddComponent<TopiaForgeStepsDriver>().Initialize(RefreshFrame);
        }

        internal UiLayoutLeafMeasurement Measure(UiLayoutConstraints limits, TopiaForgeResolvedTheme theme, UiThemeDescriptor descriptor)
        {
            var size = Arrange(limits.MaxWidth, theme, descriptor);
            return new UiLayoutLeafMeasurement(size, UiLayoutPaintKind.Protected);
        }

        internal void Apply(UiLayoutRect bounds, UiPaintRole behind, UiThemeScheme scheme,
            TopiaForgeResolvedTheme theme, UiThemeDescriptor descriptor)
        {
            Arrange(bounds.Width, theme, descriptor);
            highContrast = theme.HighContrast;
            for (var index = 0; index < cards.Length; index++)
                cards[index].Apply(placements[index], behind, scheme, theme, descriptor, geometryScale);
            painted = true;
            RefreshFrame();
        }

        private UiLayoutExtent Arrange(double width, TopiaForgeResolvedTheme theme, UiThemeDescriptor descriptor)
        {
            var uiScale = host.Host.EffectiveUiScale;
            geometryScale = UiStepsLayout.GeometryScale(uiScale);
            foreach (var card in cards) card.UseTypography(theme, uiScale);
            var shadow = UiLayoutDecoration.ResolveComponent(descriptor, UiThemeTarget.Steps, default, theme.HighContrast).ShadowOutsets;
            return UiStepsLayout.Arrange(source, width, geometryScale, shadow, measureText, placements);
        }

        private UiLayoutExtent MeasureText(int step, UiStepTextPart part, double maximumWidth) =>
            cards[step].Measure(part, maximumWidth);

        private void RefreshFrame()
        {
            if (!painted) return;
            if (hasCountdowns)
            {
                var now = clock();
                var timeline = epoch();
                foreach (var card in cards) card.RefreshCountdown(now, timeline);
            }

            if (active != null)
            {
                var stroke = UiStepPresentation.RingStroke(Time.unscaledTimeAsDouble, host.Host.EffectiveMotion,
                    highContrast, geometryScale);
                active.PaintRing((float)stroke);
            }
        }

        private sealed class StepCard
        {
            private readonly TopiaForgeContainer parent;
            private readonly UiStepPresentation presentation;
            private readonly TopiaForgeRoundedImage shadow;
            private readonly TopiaForgeRoundedImage fill;
            private readonly TopiaForgeRoundedImage border;
            private readonly TMP_Text label;
            private readonly TMP_Text status;
            private readonly TMP_Text? detail;
            private readonly TMP_Text? number;
            private readonly Image? glyph;
            private readonly TopiaForgeRoundedImage? dash;
            private readonly TopiaForgeRoundedImage? ring;
            private readonly StepCountdown? countdown;
            private float ringRadius;

            internal StepCard(TopiaForgeContainer parent, UiStep source, UiStepPresentation presentation)
            {
                this.parent = parent;
                this.presentation = presentation;
                shadow = CreateGraphic<TopiaForgeRoundedImage>(parent, "Step shadow");
                fill = CreateGraphic<TopiaForgeRoundedImage>(parent, "Step fill");
                border = CreateGraphic<TopiaForgeRoundedImage>(parent, "Step boundary");
                if (presentation.Active)
                {
                    ring = CreateGraphic<TopiaForgeRoundedImage>(parent, "Step active ring");
                    ring.enabled = false;
                }

                if (presentation.Number is { } numeral)
                {
                    number = CreateText(parent, "Step number", numeral, TopiaForgeTextStyle.Label, wrap: false);
                    number.alignment = TextAlignmentOptions.Center;
                }
                if (presentation.Glyph is { } symbol)
                {
                    glyph = CreateGraphic<Image>(parent, "Step glyph");
                    glyph.sprite = TopiaForgeSprites.Glyph(symbol);
                }
                if (presentation.Dash) dash = CreateGraphic<TopiaForgeRoundedImage>(parent, "Step dash");

                label = CreateText(parent, "Step label", source.Label, TopiaForgeTextStyle.Label, wrap: true);
                status = CreateText(parent, "Step status", presentation.Word, TopiaForgeTextStyle.Caption, wrap: false);
                if (source.Detail is { } extra)
                    detail = CreateText(parent, "Step detail", extra, TopiaForgeTextStyle.Caption, wrap: true);
                if (source.Countdown is { } timer) countdown = new StepCountdown(parent, timer);
            }

            internal void UseTypography(TopiaForgeResolvedTheme theme, float uiScale)
            {
                TopiaForgeTypography.ApplyControlText(label, theme, TopiaForgeTextStyle.Label, uiScale);
                TopiaForgeTypography.ApplyControlText(status, theme, TopiaForgeTextStyle.Caption, uiScale);
                if (number != null) TopiaForgeTypography.ApplyControlText(number, theme, TopiaForgeTextStyle.Label, uiScale);
                if (detail != null) TopiaForgeTypography.ApplyControlText(detail, theme, TopiaForgeTextStyle.Caption, uiScale);
                countdown?.UseTypography(theme, uiScale);
            }

            internal UiLayoutExtent Measure(UiStepTextPart part, double maximumWidth) => part switch
            {
                UiStepTextPart.Number => MeasureLine(number, maximumWidth),
                UiStepTextPart.Label => MeasureLine(label, maximumWidth),
                UiStepTextPart.Status => MeasureLine(status, maximumWidth),
                UiStepTextPart.Detail => MeasureLine(detail, maximumWidth),
                UiStepTextPart.CountdownLabel => MeasureLine(countdown?.Caption, maximumWidth),
                UiStepTextPart.CountdownDigits => countdown?.Extent ?? default,
                _ => throw new ArgumentOutOfRangeException(nameof(part)),
            };

            internal void Apply(UiStepPlacement placement, UiPaintRole behind, UiThemeScheme scheme,
                TopiaForgeResolvedTheme theme, UiThemeDescriptor descriptor, double geometryScale)
            {
                Place(parent.Rect, placement.Bounds);
                var width = placement.Bounds.Width;
                var height = placement.Bounds.Height;
                var frame = new UiLayoutRect(0, 0, width, height);
                var decoration = UiLayoutDecoration.ResolveComponent(descriptor, UiThemeTarget.Steps,
                    new UiLayoutExtent(width, height), theme.HighContrast);
                var pair = scheme.GetPair(decoration.Fill);
                var radius = (float)decoration.CornerRadius;
                shadow.enabled = decoration.ShadowX != 0 || decoration.ShadowY != 0;
                if (shadow.enabled)
                {
                    Place(shadow.rectTransform, frame.Translate(decoration.ShadowX, decoration.ShadowY));
                    shadow.SetShape(radius);
                    shadow.color = theme.Shadow;
                }
                Place(fill.rectTransform, frame);
                fill.SetShape(radius);
                fill.color = ToColor(pair.Fill);
                border.enabled = decoration.BorderWidth > 0d;
                if (border.enabled)
                {
                    Place(border.rectTransform, frame);
                    border.SetShape(radius, (float)decoration.BorderWidth);
                    border.color = ToColor(scheme.ResolveBoundary(behind));
                }

                PaintLine(label, placement.Label, ToColor(pair.On));
                var stateInk = ToColor(scheme.ResolveForeground(presentation.Tone, decoration.Fill));
                PaintLine(status, placement.Status, stateInk);
                if (detail != null)
                    PaintLine(detail, placement.Detail, ToColor(scheme.ResolveForeground(UiTone.Muted, decoration.Fill)));

                var marker = placement.Marker;
                if (number != null) PaintLine(number, marker, stateInk);
                if (glyph != null)
                {
                    Place(glyph.rectTransform, UiStepsLayout.GlyphBounds(marker, geometryScale));
                    glyph.color = stateInk;
                }
                if (dash != null)
                {
                    var dashBounds = UiStepsLayout.DashBounds(marker, geometryScale);
                    Place(dash.rectTransform, dashBounds);
                    dash.SetShape((float)(dashBounds.Height / 2d));
                    dash.color = stateInk;
                }
                if (ring != null)
                {
                    Place(ring.rectTransform, marker);
                    ringRadius = (float)(marker.Width / 2d);
                    ring.color = stateInk;
                }
                countdown?.Apply(placement, scheme, decoration.Fill);
            }

            internal void RefreshCountdown(double clock, string epoch) => countdown?.Refresh(clock, epoch);

            internal void PaintRing(float stroke)
            {
                var activeRing = ring!;
                var visible = stroke > 0f;
                if (activeRing.enabled != visible) activeRing.enabled = visible;
                if (visible) activeRing.SetShape(ringRadius, stroke);
            }
        }

        private static T CreateGraphic<T>(TopiaForgeContainer parent, string name) where T : Graphic
        {
            var graphic = parent.CreateChildGameObject(name).AddComponent<T>();
            graphic.raycastTarget = false;
            return graphic;
        }

        private static TMP_Text CreateText(TopiaForgeContainer parent, string name, string text, TopiaForgeTextStyle style, bool wrap)
        {
            var result = TopiaForgeTmp.Create(parent.CreateChildGameObject(name));
            result.fontSize = TopiaForgeTokens.SizeOf(style);
            if (TopiaForgeFonts.For(style) is { } font) result.font = font;
            result.text = text;
            result.richText = false;
            result.parseCtrlCharacters = false;
            result.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            result.alignment = TextAlignmentOptions.TopLeft;
            return result;
        }

        private static UiLayoutExtent MeasureLine(TMP_Text? text, double maximumWidth)
        {
            if (text == null) return default;
            var natural = text.GetPreferredValues(text.text);
            if (maximumWidth <= 0d || natural.x <= maximumWidth || text.textWrappingMode == TextWrappingModes.NoWrap)
                return new UiLayoutExtent(natural.x, natural.y);
            var wrapped = text.GetPreferredValues(text.text, (float)maximumWidth, 0f);
            var width = wrapped.x > maximumWidth && wrapped.x - maximumWidth < 0.0001d ? maximumWidth : wrapped.x;
            return new UiLayoutExtent(width, wrapped.y);
        }


        private static void PaintLine(TMP_Text text, UiLayoutRect bounds, Color ink)
        {
            Place(text.rectTransform, bounds);
            text.color = ink;
        }

        private static void Place(RectTransform rect, UiLayoutRect bounds) =>
            TopiaForgeAnchors.Place(rect, (float)bounds.X, (float)bounds.Y, (float)bounds.Width, (float)bounds.Height);

        private static Color ToColor(UiThemeColor value) => new Color32(value.R, value.G, value.B, byte.MaxValue);
    }

    internal sealed class TopiaForgeStepsDriver : MonoBehaviour
    {
        private Action? refresh;
        internal void Initialize(Action tick) => refresh = tick;
        private void Update() => refresh?.Invoke();
        private void OnDestroy() => refresh = null;
    }
}
