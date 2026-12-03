using System;
using TMPro;
using TopiaForge.Mods;
using UnityEngine;

namespace TopiaForge.Mods.UnityUi
{
    /// <summary>Paints a fixed palette swatch and its separately readable number.</summary>
    internal sealed class TopiaForgeIdentitySwatchView : TopiaForgeContainer, ITopiaForgeThemeAware
    {
        private readonly UiIdentityRef reference;
        private readonly TopiaForgeIdentitySwatch swatch;
        private readonly TopiaForgeRoundedImage badge;
        private readonly TMP_Text number;
        private TopiaForgeResolvedTheme? paintedTheme;
        private UiPaintRole backdrop;
        private float uiScale;
        private UiIdentityEntry? identity;

        internal TopiaForgeIdentitySwatchView(TopiaForgeContainer parent, UiIdentityRef reference, UiPaintRole backdrop)
            : base(parent.Host, parent.Scheme, parent.CreateChildGameObject("Standalone identity"))
        {
            this.reference = reference;
            this.backdrop = backdrop;
            TopiaForgeAnchors.Stretch(Rect);
            swatch = new TopiaForgeIdentitySwatch(this);
            TopiaForgeAnchors.Stretch(swatch.Rect);
            badge = CreateChildGameObject("Identity number badge").AddComponent<TopiaForgeRoundedImage>();
            badge.raycastTarget = false;
            var label = new TopiaForgeContainer(Host, Scheme, badge.gameObject);
            number = TopiaForgeTmp.Create(label.CreateChildGameObject("Identity number"));
            TopiaForgeAnchors.Stretch(number.rectTransform);
            number.raycastTarget = false;
            number.richText = false;
            number.parseCtrlCharacters = false;
            number.textWrappingMode = TextWrappingModes.NoWrap;
            number.alignment = TextAlignmentOptions.Center;
            if (TopiaForgeFonts.For(TopiaForgeTextStyle.Label) is { } font) number.font = font;
            number.fontStyle = TopiaForgeFonts.UseFauxBold ? FontStyles.Bold : FontStyles.Normal;
            number.fontSize = TopiaForgeTokens.LabelSize;
            badge.SetShape(UiIdentityPresentation.SwatchRadius);
            Refresh(ResolvedTheme);
        }

        internal void ApplyBackdrop(UiPaintRole role)
        {
            if (backdrop == role) return;
            backdrop = role;
            PaintSwatch(paintedTheme!);
        }

        void ITopiaForgeThemeAware.ApplyTheme(TopiaForgeResolvedTheme theme) => Refresh(theme);

        private void Refresh(TopiaForgeResolvedTheme theme)
        {
            var scale = Host.EffectiveUiScale;
            if (ReferenceEquals(paintedTheme, theme) && uiScale == scale) return;
            paintedTheme = theme;
            uiScale = scale;
            var descriptor = theme.Descriptor ?? UiThemePackParser.Default;
            identity = UiIdentityPresentation.Resolve(reference, descriptor);
            var pair = SchemeFor(descriptor, theme).GetPair(UiPaintRole.Surface);
            var readableScale = Math.Max(1f, scale) / scale;
            var area = UiIdentityPresentation.StandaloneNumberBadge(readableScale);
            TopiaForgeAnchors.Place(badge.rectTransform, (float)area.X, (float)area.Y, (float)area.Width, (float)area.Height);
            number.fontSize = TopiaForgeTokens.LabelSize * readableScale;
            number.text = UiIdentityPresentation.StandaloneNumber(identity);
            number.color = ToColor(pair.On);
            badge.color = ToColor(pair.Fill);
            PaintSwatch(theme);
        }

        private void PaintSwatch(TopiaForgeResolvedTheme theme)
        {
            var descriptor = theme.Descriptor ?? UiThemePackParser.Default;
            var ink = SchemeFor(descriptor, theme).ResolveBoundary(backdrop);
            swatch.Paint(identity, ToColor(ink), theme.HighContrast);
        }

        private UiThemeScheme SchemeFor(UiThemeDescriptor descriptor, TopiaForgeResolvedTheme theme) =>
            descriptor.SelectScheme(Scheme == TopiaForgeScheme.Hud, theme.HighContrast);

        private static Color ToColor(UiThemeColor color) => new Color32(color.R, color.G, color.B, 255);
    }
}
