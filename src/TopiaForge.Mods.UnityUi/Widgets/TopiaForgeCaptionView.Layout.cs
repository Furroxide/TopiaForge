using System;
using System.Globalization;
using TMPro;
using TopiaForge.Mods;
using UnityEngine;

namespace TopiaForge.Mods.UnityUi
{
    internal sealed partial class TopiaForgeCaptionView
    {
        private float Arrange(in TopiaForgeCaptionContent content, float logicalWidth)
        {
            var y = LayoutHeader(content, logicalWidth, PaddingY);
            var inside = logicalWidth - 2f * PaddingX;
            Show(thinkingStatus.gameObject, content.ConcurrentThinking);
            if (content.ConcurrentThinking)
            {
                thinkingStatus.text = ThinkingStatusText(content.AnimateThinking);
                var preferred = ThinkingStatusSize(content.AnimateThinking);
                var statusHeight = Math.Max(TopiaForgeTokens.LabelSize, preferred.y);
                Place(thinkingStatus.rectTransform, PaddingX, y, inside, statusHeight);
                y += statusHeight;
                if (content.AnimateThinking) LayoutDots(preferred.x, inside, y);
                y += ContentGap;
            }
            y = LayoutBody(first, content.First, inside, y);
            if (content.AnimateThinking && !content.ConcurrentThinking)
                LayoutDots((float)MeasureLiteralLine(content.First), inside, y);
            if (!content.AnimateThinking)
                foreach (var dot in dots) Show(dot.gameObject, false);
            y = LayoutBody(second, content.Second, inside, y);

            for (var index = 0; index < tags.Length; index++)
            {
                var tag = tags[index];
                var text = index < content.Tags.Count ? content.Tags[index] : null;
                Show(tag.Plate.gameObject, text != null);
                tag.Label.text = text ?? string.Empty;
                if (text == null) continue;
                var inner = inside - 2f * ContentGap;
                var size = tag.Label.GetPreferredValues(text, inner * ratio, float.PositiveInfinity) / ratio;
                var height = Math.Max(TopiaForgeTokens.LabelSize, size.y);
                var tagWidth = Math.Min(inner, size.x);
                y += ContentGap;
                Place(tag.Plate.rectTransform, PaddingX, y, tagWidth + 2f * ContentGap, height + 2f * ContentGap);
                Place(tag.Label.rectTransform, ContentGap, ContentGap, tagWidth, height);
                y += height + 2f * ContentGap;
            }
            return y + PaddingY;
        }

        private static string ThinkingStatusText(bool animate) => animate ? "Thinking" : "… Thinking";

        private Vector2 ThinkingStatusSize(bool animate)
        {
            ref var cached = ref (animate ? ref animatedThinkingSize : ref staticThinkingSize);
            if (!cached.HasValue)
            {
                var text = ThinkingStatusText(animate);
                cached = thinkingStatus.GetPreferredValues(text, float.PositiveInfinity, float.PositiveInfinity) / ratio;
            }
            return cached.Value;
        }

        private float LayoutHeader(in TopiaForgeCaptionContent content, float logicalWidth, float y)
        {
            var x = PaddingX;
            var hasIdentity = content.Identity != null && content.Name != null;
            var hasIcon = content.Bearing != UiCaptionBearing.None || content.Kind == UiCaptionVisualKind.Listening;
            var showName = !string.IsNullOrEmpty(content.Name);
            Show(cue.gameObject, hasIcon);
            Show(swatch.Go, hasIdentity);
            Show(number.gameObject, hasIdentity);
            Show(speaker.gameObject, showName);
            if (!hasIcon && !hasIdentity && !showName) return y;
            if (hasIcon)
            {
                var mic = content.Kind == UiCaptionVisualKind.Listening;
                cue.sprite = TopiaForgeSprites.Glyph(mic ? UiGlyph.Microphone :
                    content.Bearing == UiCaptionBearing.Behind ? UiGlyph.Leave : UiGlyph.Next);
                cue.rectTransform.localRotation = Quaternion.Euler(0f, 0f,
                    !mic && content.Bearing == UiCaptionBearing.Left ? 180f : 0f);
                Place(cue.rectTransform, x, y + (SwatchSize - CueSize) * .5f, CueSize, CueSize);
                x += CueSize + ContentGap;
            }
            if (hasIdentity)
            {
                var identity = content.Palette == null ? null : UiIdentityPresentation.Resolve(content.Identity, content.Palette);
                swatch.Paint(identity, captionInk, high);
                TopiaForgeAnchors.Place(swatch.Rect, x * ratio, y * ratio, SwatchSize, SwatchSize);
                swatch.Rect.localScale = new Vector3(ratio, ratio, 1f);
                x += SwatchSize + ContentGap;
                number.text = identity?.Number.ToString(CultureInfo.InvariantCulture) ?? UiIdentityPresentation.UnknownNumber;
                Place(number.rectTransform, x, y, SwatchSize, SwatchSize);
                x += SwatchSize + ContentGap;
            }
            if (!showName) return y + SwatchSize + ContentGap;
            speaker.text = content.Name!;
            var width = logicalWidth - x - PaddingX;
            var textHeight = speaker.GetPreferredValues(speaker.text, width * ratio, float.PositiveInfinity).y / ratio;
            var header = Math.Max(SwatchSize, Math.Min(2f * TopiaForgeTokens.LabelSize, textHeight));
            Place(speaker.rectTransform, x, y, width, header);
            return y + header + ContentGap;
        }

        private float LayoutBody(TMP_Text label, string? text, float width, float y)
        {
            Show(label.gameObject, text != null);
            label.text = text ?? string.Empty;
            if (text == null) return y;
            var reference = large ? TopiaForgeTokens.TitleSize : TopiaForgeTokens.BodySize;
            var preferredHeight = label.GetPreferredValues(text, float.PositiveInfinity, float.PositiveInfinity).y / ratio;
            var height = Math.Max(reference, preferredHeight);
            Place(label.rectTransform, PaddingX, y, width, height);
            return y + height;
        }

        private void LayoutDots(float textWidth, float width, float bottom)
        {
            var offset = textWidth + ContentGap;
            var x = PaddingX + Math.Min(width - 24f, offset);
            for (var index = 0; index < dots.Length; index++)
            {
                var dot = dots[index];
                Show(dot.gameObject, true);
                Place(dot.rectTransform, x + 8f * index, bottom - 7f, 5f, 5f);
            }
        }

        private void Place(RectTransform rect, float x, float y, float width, float height) =>
            TopiaForgeAnchors.Place(rect, x * ratio, y * ratio, Math.Max(0f, width * ratio), height * ratio);

        private Tag NewTag(string name)
        {
            var container = Stack(name);
            var plate = container.Go.AddComponent<TopiaForgeRoundedImage>();
            plate.raycastTarget = false;
            var label = MakeLabel(container.CreateChildGameObject("Tag text"), TopiaForgeTextStyle.Label);
            label.textWrappingMode = TextWrappingModes.Normal;
            return new Tag(plate, label);
        }

        internal static TMP_Text MakeLabel(GameObject go, TopiaForgeTextStyle role)
        {
            var text = TopiaForgeTmp.Create(go);
            text.font = TopiaForgeFonts.For(role) ?? text.font;
            text.fontSize = TopiaForgeTokens.SizeOf(role);
            text.raycastTarget = false;
            text.richText = false;
            text.parseCtrlCharacters = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.alignment = TextAlignmentOptions.Left;
            return text;
        }

        internal static void SetType(TMP_Text label, TopiaForgeTextStyle style, float scale)
        {
            var role = style switch
            {
                TopiaForgeTextStyle.Title => UiTextStyle.Title,
                TopiaForgeTextStyle.Label => UiTextStyle.Label,
                _ => UiTextStyle.Body,
            };
            var descriptor = UiThemePackParser.Default.GetText(role);
            label.font = TopiaForgeFonts.For(style) ?? label.font;
            label.fontSize = TopiaForgeTokens.SizeOf(style) * scale;
            if (label.font != null)
            {
                var face = label.font.faceInfo;
                var metrics = TopiaForgeTypographyMetrics.Resolve(descriptor, 1f, face.pointSize, face.ascentLine, face.descentLine, face.scale);
                label.fontSize = metrics.PointSize * scale;
                label.characterSpacing = metrics.CharacterSpacing;
            }
            label.fontStyle = TopiaForgeFonts.UseFauxBold ? FontStyles.Bold : FontStyles.Normal;
        }

        private readonly struct Tag
        {
            internal Tag(TopiaForgeRoundedImage plate, TMP_Text label) { Plate = plate; Label = label; }
            internal TopiaForgeRoundedImage Plate { get; }
            internal TMP_Text Label { get; }
        }
    }
}
