using System;
using TMPro;
using TopiaForge.Mods;
using UnityEngine;
using UnityEngine.UI;

namespace TopiaForge.Mods.UnityUi
{
    internal sealed class TopiaForgeMonogram : TopiaForgeWidget, ITopiaForgeThemeAware
    {
        private readonly TopiaForgeRgba tile;
        private readonly TopiaForgeRgba ink;
        private readonly RectTransform square;
        private readonly Image fill;
        private readonly Image ring;
        private readonly TopiaForgeLabel label;
        private readonly Sprite normalRing;
        private readonly Sprite highRing;

        internal static TopiaForgeWidget Create(TopiaForgeContainer parent, string letter, float size,
            TopiaForgeRgba tile, TopiaForgeRgba ink)
        {
            if (letter == null) throw new ArgumentNullException(nameof(letter));
            if (letter.Length != 1 || !(letter[0] >= 'A' && letter[0] <= 'Z' || letter[0] >= 'a' && letter[0] <= 'z'
                || letter[0] >= '0' && letter[0] <= '9' || letter[0] == '?'))
                throw new ArgumentException("Use one ASCII letter, digit or question mark.", nameof(letter));
            if (!float.IsFinite(size) || size < 36f) throw new ArgumentOutOfRangeException(nameof(size));
            ValidateColor(tile, nameof(tile));
            ValidateColor(ink, nameof(ink));
            return new TopiaForgeMonogram(parent, letter, size, tile, ink);
        }

        private static void ValidateColor(TopiaForgeRgba color, string name)
        {
            if (!float.IsFinite(color.R) || !float.IsFinite(color.G) || !float.IsFinite(color.B)
                || color.R < 0f || color.R > 1f || color.G < 0f || color.G > 1f || color.B < 0f || color.B > 1f || color.A != 1f)
                throw new ArgumentOutOfRangeException(name, "Use finite RGB channels from zero to one and alpha one.");
        }

        private TopiaForgeMonogram(TopiaForgeContainer parent, string letter, float size, TopiaForgeRgba tile, TopiaForgeRgba ink)
            : base(parent.Host, parent.Scheme, parent.CreateChildGameObject("Monogram"))
        {
            this.tile = tile;
            this.ink = ink;
            this.Fixed(size, size).Flex(0f, 0f).Size(size, size);
            var squareObject = new GameObject("Square", typeof(RectTransform));
            square = (RectTransform)squareObject.transform;
            square.SetParent(Rect, false);
            square.anchorMin = square.anchorMax = square.pivot = new Vector2(0f, 1f);
            square.anchoredPosition = Vector2.zero;
            square.sizeDelta = new Vector2(size, size);
            var radius = size >= 56f ? TopiaForgeRadius.Control : TopiaForgeRadius.Chip;
            fill = Graphic("Fill", TopiaForgeSprites.Fill(radius));
            normalRing = TopiaForgeSprites.Ring(radius, TopiaForgeTokens.BorderStandard);
            highRing = TopiaForgeSprites.Ring(radius, TopiaForgeTokens.BorderStrong);
            ring = Graphic("Ring", normalRing);
            label = parent.Label(letter, TopiaForgeTextStyle.Heading).PlainText().NoWrap().AlignCenter().Free();
            label.Rect.SetParent(square, false);
            label.Stretch();
            label.SetMonogramSize(size * 0.5f);
            var text = label.Go.GetComponent<TextMeshProUGUI>();
            text.enableAutoSizing = false;
            text.raycastTarget = false;
            ApplyTheme(Theme);
        }

        public void ApplyTheme(TopiaForgeResolvedTheme theme)
        {
            var minimum = TopiaForgeOnColors.LabelRatio(theme.HighContrast);
            var fallback = theme.HighContrast || !Readable(tile, ink, minimum);
            var background = tile;
            var foreground = ink;
            var boundary = default(TopiaForgeRgba);
            var strong = theme.HighContrast;
            if (fallback)
            {
                background = Rgba(theme.Backplate(UiPaintRole.Surface));
                foreground = Rgba(theme.ForegroundOn(UiPaintRole.Surface, UiTone.Neutral));
                boundary = Rgba(theme.BoundaryOn(UiPaintRole.Surface));
                if (!Readable(background, foreground, minimum))
                {
                    var safe = UiThemePackParser.Default.SelectScheme(theme.Scheme == TopiaForgeScheme.Hud, true);
                    background = Rgba(safe.GetPair(UiPaintRole.Surface).Fill);
                    foreground = Rgba(safe.ResolveForeground(UiTone.Neutral, UiPaintRole.Surface));
                    boundary = Rgba(safe.ResolveBoundary(UiPaintRole.Surface));
                    strong = true;
                }
            }
            fill.color = ColorOf(background);
            ring.color = ColorOf(boundary);
            ring.sprite = strong ? highRing : normalRing;
            ring.enabled = fallback;
            label.SetResolvedInk(ColorOf(foreground));
        }

        private static bool Readable(TopiaForgeRgba background, TopiaForgeRgba foreground, float minimum) =>
            TopiaForgeContrast.Ratio(TopiaForgeContrast.Quantize(background), TopiaForgeContrast.Quantize(foreground)) >= minimum;

        private static TopiaForgeRgba Rgba(Color value) => new TopiaForgeRgba(value.r, value.g, value.b);
        private static TopiaForgeRgba Rgba(UiThemeColor value) => new TopiaForgeRgba(value.R / 255f, value.G / 255f, value.B / 255f);
        private static Color ColorOf(TopiaForgeRgba value) => new Color(value.R, value.G, value.B, value.A);

        private Image Graphic(string name, Sprite sprite)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(square, false);
            var graphic = go.AddComponent<Image>();
            graphic.sprite = sprite;
            graphic.type = Image.Type.Sliced;
            graphic.raycastTarget = false;
            TopiaForgeAnchors.Stretch((RectTransform)go.transform);
            go.AddComponent<LayoutElement>().ignoreLayout = true;
            return graphic;
        }
    }
}
