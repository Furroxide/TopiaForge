using System;
using System.Globalization;
using TMPro;
using TopiaForge.Mods;
using UnityEngine;
using UnityEngine.UI;

namespace TopiaForge.Mods.UnityUi
{
    internal sealed partial class TopiaForgeParticipantView
    {
        internal const float PaddingX = UiIdentityPresentation.ParticipantPaddingX;
        internal const float PaddingY = UiIdentityPresentation.ParticipantPaddingY;
        internal const float ItemGap = UiIdentityPresentation.ParticipantGap;
        internal const float SwatchSize = UiIdentityPresentation.SwatchSize;
        internal const float StateGlyphSize = UiIdentityPresentation.StateGlyphSize;
        internal const float MinimumHeight = SwatchSize + 2f * PaddingY;
        private const string Ellipsis = "…";

        private Vector2 numberSize;
        private Vector2 nameSize;
        private Vector2 selfSize;
        private Vector2 stateSize;
        private float ellipsisWidth;
        private float lastWidth;
        private float lastHeight;
        private bool needsArrange = true;

        private float Readability => Math.Max(1f, uiScale) / uiScale;
        private float Gap => ItemGap * Readability;
        private float SwatchWidth => SwatchSize * Readability;
        private float GlyphWidth => StateGlyphSize * Readability;
        private float FixedWidth
        {
            get
            {
                var parts = (identityRef != null ? 2 : 0) + (displayNameBody.Length != 0 ? 1 : 0) +
                    (selfLabel.Length != 0 ? 1 : 0) + (StateGlyph.HasValue ? 2 : 0);
                return 2f * PaddingX * Readability + Math.Max(0, parts - 1) * Gap + numberSize.x + selfSize.x + stateSize.x +
                    (identityRef != null ? SwatchWidth : 0f) + (StateGlyph.HasValue ? GlyphWidth : 0f);
            }
        }

        private float MinimumWidth => FixedWidth + Math.Min(nameSize.x, ellipsisWidth);
        private float PreferredHeight => 2f * PaddingY * Readability +
            Math.Max(SwatchWidth, Math.Max(Math.Max(numberSize.y, nameSize.y), Math.Max(selfSize.y, stateSize.y)));

        internal UiLayoutExtent Measure(float availableWidth)
        {
            RefreshTheme(ResolvedTheme);
            return new UiLayoutExtent(Math.Max(MinimumWidth, Math.Min(availableWidth, FixedWidth + nameSize.x)), PreferredHeight);
        }

        internal bool Arrange(float width, float height)
        {
            RefreshTheme(ResolvedTheme);
            if (width < MinimumWidth || height < PreferredHeight) return false;
            if (!needsArrange && lastWidth == width && lastHeight == height) return true;

            lastWidth = width;
            lastHeight = height;
            needsArrange = false;

            var x = PaddingX * Readability;
            swatch.SetShown(identityRef != null);
            SetShown(numberText, identityRef != null);
            if (identityRef != null)
            {
                Place(swatch.Rect, x, height, SwatchWidth, SwatchWidth);
                x += SwatchWidth + Gap;
                Place(numberText.rectTransform, x, height, numberSize.x, numberSize.y);
                x += numberSize.x + Gap;
            }

            var showName = displayNameBody.Length != 0;
            SetShown(nameText, showName);
            if (showName)
            {
                var available = width - FixedWidth;
                var used = style == UiParticipantStyle.Row ? available : Math.Min(available, nameSize.x);
                nameText.text = FitName(used);
                Place(nameText.rectTransform, x, height, used, nameSize.y);
                x += used + Gap;
            }
            else nameText.text = string.Empty;

            SetShown(selfText, selfLabel.Length != 0);
            if (selfLabel.Length != 0)
            {
                Place(selfText.rectTransform, x, height, selfSize.x, selfSize.y);
                x += selfSize.x + Gap;
            }

            SetShown(stateIcon, StateGlyph.HasValue);
            SetShown(stateText, StateGlyph.HasValue);
            muteBackground.enabled = muteStroke.enabled = ShowsCrossedSpeaker;
            if (StateGlyph.HasValue)
            {
                Place(stateIcon.rectTransform, x, height, GlyphWidth, GlyphWidth);
                muteBackground.rectTransform.sizeDelta = new Vector2(GlyphWidth * 1.08f, GlyphWidth * .26f);
                muteStroke.rectTransform.sizeDelta = new Vector2(GlyphWidth * 1.08f, GlyphWidth * .12f);
                Place(stateText.rectTransform, x + GlyphWidth + Gap, height, stateSize.x, stateSize.y);
            }

            var decoration = Decoration(width, height);
            fill.SetShape((float)decoration.CornerRadius);
            edge.enabled = decoration.BorderWidth > 0d;
            edge.SetShape((float)decoration.CornerRadius, (float)decoration.BorderWidth);
            shadow.enabled = decoration.ShadowX != 0d || decoration.ShadowY != 0d;
            shadow.SetShape((float)decoration.CornerRadius);
            shadow.rectTransform.anchoredPosition = new Vector2((float)decoration.ShadowX, (float)-decoration.ShadowY);
            return true;
        }

        private void RefreshMetrics()
        {
            numberSize = TextSize(numberText, numberText.text);
            nameSize = TextSize(nameText, displayNameBody);
            selfSize = TextSize(selfText, selfLabel);
            stateSize = TextSize(stateText, stateText.text);
            ellipsisWidth = displayNameBody.Length == 0 ? 0f : TextSize(nameText, Ellipsis).x;
            needsArrange = true;
        }

        private string FitName(float width)
        {
            if (nameSize.x <= width) return displayNameBody;
            // Measure truncation with the actual face and keep combining sequences and surrogate pairs together.
            var boundaries = StringInfo.ParseCombiningCharacters(displayNameBody);
            var low = 0;
            var high = boundaries.Length - 1;
            var fitted = Ellipsis;
            while (low < high)
            {
                var middle = (low + high + 1) / 2;
                var candidate = displayNameBody.Substring(0, boundaries[middle]) + Ellipsis;
                if (TextSize(nameText, candidate).x <= width)
                {
                    low = middle;
                    fitted = candidate;
                }
                else high = middle - 1;
            }
            return fitted;
        }

        private static Vector2 TextSize(TMP_Text label, string text)
        {
            if (text.Length == 0) return default;
            var size = label.GetPreferredValues(text, float.PositiveInfinity, float.PositiveInfinity);
            return new Vector2(MathF.Ceiling(size.x), MathF.Ceiling(size.y));
        }

        private static void Place(RectTransform rect, float x, float rowHeight, float width, float height) =>
            TopiaForgeAnchors.Place(rect, x, (rowHeight - height) / 2f, width, height);

        private static void SetShown(Graphic graphic, bool shown)
        {
            if (graphic.gameObject.activeSelf != shown) graphic.gameObject.SetActive(shown);
        }
    }
}
