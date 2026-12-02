using System;
using System.Collections.Generic;
using TMPro;
using TopiaForge.Mods;
using UnityEngine;
using UnityEngine.UI;

namespace TopiaForge.Mods.UnityUi
{
    internal readonly struct TopiaForgeCaptionContent
    {
        internal TopiaForgeCaptionContent(string first, string? second, string? name, UiIdentityRef? identity,
            UiThemeDescriptor? palette, IReadOnlyList<string> tags, UiCaptionVisualKind kind, UiCaptionBearing bearing,
            bool animateThinking, bool concurrentThinking = false)
        {
            First = first;
            Second = second;
            Name = name;
            Identity = identity;
            Palette = palette;
            Tags = tags;
            Kind = kind;
            Bearing = bearing;
            AnimateThinking = animateThinking;
            ConcurrentThinking = concurrentThinking;
        }

        internal string First { get; }
        internal string? Second { get; }
        internal string? Name { get; }
        internal UiIdentityRef? Identity { get; }
        internal UiThemeDescriptor? Palette { get; }
        internal IReadOnlyList<string> Tags { get; }
        internal UiCaptionVisualKind Kind { get; }
        internal UiCaptionBearing Bearing { get; }
        internal bool AnimateThinking { get; }
        internal bool ConcurrentThinking { get; }

        internal TopiaForgeCaptionContent WithThinkingStatus(bool animate) =>
            new TopiaForgeCaptionContent(First, Second, Name, Identity, Palette, Tags, Kind, Bearing, animate,
                concurrentThinking: true);

        internal bool Matches(in TopiaForgeCaptionContent other) =>
            First == other.First && Second == other.Second && Name == other.Name && Equals(Identity, other.Identity) &&
            ReferenceEquals(Palette, other.Palette) && ReferenceEquals(Tags, other.Tags) &&
            Kind == other.Kind && Bearing == other.Bearing && AnimateThinking == other.AnimateThinking &&
            ConcurrentThinking == other.ConcurrentThinking;
    }

    /// <summary>A click-through, opaque card on the kit-owned band or speech-bubble canvas.</summary>
    internal sealed partial class TopiaForgeCaptionView : TopiaForgeContainer
    {
        private const float PaddingX = UiCaptionViewport.PaddingX;
        private const float PaddingY = 8f;
        private const float ContentGap = 4f;
        private const float CueSize = 20f;
        private const float SwatchSize = 24f;

        private readonly CanvasGroup visibility;
        private readonly TopiaForgeRoundedImage surface;
        private readonly TopiaForgeRoundedImage border;
        private readonly Image cue;
        private readonly TopiaForgeIdentitySwatch swatch;
        private readonly TMP_Text number;
        private readonly TMP_Text speaker;
        private readonly TMP_Text thinkingStatus;
        private readonly TMP_Text first;
        private readonly TMP_Text second;
        private readonly Tag[] tags;
        private readonly TopiaForgeRoundedImage[] dots;
        private float ratio;
        private bool large;
        private bool high;
        private Color captionInk;
        private TopiaForgeCaptionContent prepared;
        private double width;
        private double height;
        private TopiaForgeCaptionContent measuredLine;
        private double measuredLineWidth;
        private double measuredLineHeight;
        private Vector2? animatedThinkingSize;
        private Vector2? staticThinkingSize;
        private UiLayoutRect lastPosition;

        internal TopiaForgeCaptionView(TopiaForgeContainer parent, string label)
            : base(parent.Host, parent.Scheme, parent.CreateChildGameObject(label))
        {
            visibility = Go.AddComponent<CanvasGroup>();
            visibility.interactable = false;
            visibility.blocksRaycasts = false;
            surface = Graphic<TopiaForgeRoundedImage>("Caption plate");
            border = Graphic<TopiaForgeRoundedImage>("Caption boundary");
            TopiaForgeAnchors.Stretch(surface.rectTransform);
            TopiaForgeAnchors.Stretch(border.rectTransform);
            cue = Graphic<Image>("Caption cue");
            cue.preserveAspect = true;
            swatch = new TopiaForgeIdentitySwatch(this);
            number = MakeLabel(CreateChildGameObject("Caption identity number"), TopiaForgeTextStyle.Label);
            number.alignment = TextAlignmentOptions.Center;
            speaker = MakeLabel(CreateChildGameObject("Caption speaker"), TopiaForgeTextStyle.Label);
            speaker.textWrappingMode = TextWrappingModes.Normal;
            thinkingStatus = MakeLabel(CreateChildGameObject("Caption thinking status"), TopiaForgeTextStyle.Label);
            first = MakeLabel(CreateChildGameObject("Caption first line"), TopiaForgeTextStyle.Body);
            second = MakeLabel(CreateChildGameObject("Caption second line"), TopiaForgeTextStyle.Body);
            tags = new[] { NewTag("Caption tag one"), NewTag("Caption tag two") };
            dots = new[]
            {
                Graphic<TopiaForgeRoundedImage>("Thinking dot one"), Graphic<TopiaForgeRoundedImage>("Thinking dot two"),
                Graphic<TopiaForgeRoundedImage>("Thinking dot three"),
            };
            Go.SetActive(false);
        }

        internal void Configure(float scale, bool large, bool high)
        {
            if (ratio == scale && this.large == large && this.high == high) return;
            ratio = scale;
            this.large = large;
            this.high = high;
            width = measuredLineWidth = 0d;
            animatedThinkingSize = staticThinkingSize = null;
            SetType(first, large ? TopiaForgeTextStyle.Title : TopiaForgeTextStyle.Body, ratio);
            SetType(second, large ? TopiaForgeTextStyle.Title : TopiaForgeTextStyle.Body, ratio);
            SetType(speaker, TopiaForgeTextStyle.Label, ratio);
            SetType(thinkingStatus, TopiaForgeTextStyle.Label, ratio);
            SetType(number, TopiaForgeTextStyle.Label, ratio);

            var scheme = UiThemePackParser.Default.SelectScheme(hud: true, highContrast: high);
            var pair = scheme.GetPair(UiPaintRole.Surface);
            captionInk = ColorOf(pair.On);
            speaker.color = thinkingStatus.color = first.color = second.color = number.color = cue.color = captionInk;
            surface.color = ColorOf(pair.Fill);
            surface.SetShape(12f * ratio);
            border.color = ColorOf(scheme.ResolveBoundary(UiPaintRole.Surface));
            border.SetShape(12f * ratio, (high ? 3f : 2f) * ratio);
            var tagPair = scheme.GetPair(UiPaintRole.Raised);
            foreach (var tag in tags)
            {
                SetType(tag.Label, TopiaForgeTextStyle.Label, ratio);
                tag.Label.color = ColorOf(tagPair.On);
                tag.Plate.color = ColorOf(tagPair.Fill);
                tag.Plate.SetShape(4f * ratio);
            }
            foreach (var dot in dots) dot.SetShape(2.5f * ratio);
        }

        internal double MeasureLiteralLine(string text) =>
            first.GetPreferredValues(text, float.PositiveInfinity, float.PositiveInfinity).x / ratio;

        internal double MeasureWithThinking(in TopiaForgeCaptionContent line, double logicalWidth, bool animate)
        {
            if (width == logicalWidth && prepared.Matches(line.WithThinkingStatus(animate))) return height;
            return MeasureLine(line, logicalWidth) + Math.Max(TopiaForgeTokens.LabelSize, ThinkingStatusSize(animate).y) + ContentGap;
        }

        internal double MeasureLine(in TopiaForgeCaptionContent line, double logicalWidth)
        {
            if (measuredLineWidth == logicalWidth && measuredLine.Matches(line)) return measuredLineHeight;
            measuredLine = line;
            measuredLineWidth = logicalWidth;
            return measuredLineHeight = Prepare(line, logicalWidth);
        }

        internal double Prepare(in TopiaForgeCaptionContent content, double logicalWidth)
        {
            if (width == logicalWidth && prepared.Matches(content)) return height;
            width = logicalWidth;
            prepared = content;
            height = Arrange(content, (float)logicalWidth);
            return height;
        }

        internal void Present(in UiLayoutRect bounds, in UiLayoutRect canvas, float canvasScale, float alpha, double time)
        {
            if (!bounds.HasArea) { Hide(); return; }
            var placement = new UiLayoutRect((bounds.X - canvas.X) / canvasScale, (bounds.Y - canvas.Y) / canvasScale,
                bounds.Width / canvasScale, bounds.Height / canvasScale);
            if (lastPosition.X != placement.X || lastPosition.Y != placement.Y ||
                lastPosition.Width != placement.Width || lastPosition.Height != placement.Height)
            {
                lastPosition = placement;
                TopiaForgeAnchors.Place(Rect, (float)placement.X, (float)placement.Y, (float)placement.Width, (float)placement.Height);
            }
            if (visibility.alpha != alpha) visibility.alpha = alpha;
            if (prepared.AnimateThinking) PulseDots(time);
            Show(Go, true);
        }

        internal void Hide() => Show(Go, false);

        internal void Clear()
        {
            if (prepared.First == null && !Go.activeSelf) return;
            width = height = measuredLineWidth = measuredLineHeight = 0d;
            prepared = measuredLine = default;
            speaker.text = thinkingStatus.text = first.text = second.text = number.text = string.Empty;
            foreach (var tag in tags) tag.Label.text = string.Empty;
            Hide();
        }

        private void PulseDots(double time)
        {
            for (var index = 0; index < dots.Length; index++)
            {
                var ink = captionInk;
                ink.a = .55f + .45f * MathF.Sin((float)(time % 10d) * 6f - index * 1.4f);
                if (dots[index].color != ink) dots[index].color = ink;
            }
        }

        private static void Show(GameObject view, bool value)
        {
            if (view.activeSelf != value) view.SetActive(value);
        }

        private T Graphic<T>(string name) where T : Graphic
        {
            var graphic = CreateChildGameObject(name).AddComponent<T>();
            graphic.raycastTarget = false;
            return graphic;
        }

        private static Color ColorOf(UiThemeColor value) => new Color32(value.R, value.G, value.B, 255);
    }
}
