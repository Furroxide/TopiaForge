using System.Globalization;
using TopiaForge.Mods;
using UnityEngine;
using UnityEngine.UI;

namespace TopiaForge.Mods.UnityUi
{
    /// <summary>Paints the winning viewer-local decoration inside an existing pooled name tag.</summary>
    internal sealed class TopiaForgeNametagDecorationPaint
    {
        private readonly Image marker;
        private readonly TopiaForgeIdentitySwatch swatch;
        private readonly TopiaForgeLabel number;
        private bool hasIdentity;
        private UiIdentityEntry? identity;
        private UiGlyph? glyph;

        internal TopiaForgeNametagDecorationPaint(TopiaForgeContainer head)
        {
            marker = head.CreateChildGameObject("Tag marker").AddComponent<Image>();
            marker.transform.SetSiblingIndex(0);
            marker.raycastTarget = false;
            marker.preserveAspect = true;
            var markerSize = marker.gameObject.AddComponent<LayoutElement>();
            markerSize.minWidth = markerSize.preferredWidth = 16f;
            markerSize.minHeight = markerSize.preferredHeight = 16f;
            swatch = new TopiaForgeIdentitySwatch(head).FixedWidth(18f).FixedHeight(18f);
            swatch.Go.transform.SetSiblingIndex(1);
            number = head.Label(string.Empty, TopiaForgeTextStyle.Label).NoWrap().PlainText();
            number.Go.transform.SetSiblingIndex(2);
            marker.gameObject.SetActive(false);
            swatch.Go.SetActive(false);
            number.Go.SetActive(false);
        }

        internal void Update(bool showIdentity, UiIdentityEntry? entry, UiGlyph? nextGlyph, TopiaForgeResolvedTheme theme)
        {
            if (nextGlyph != glyph)
            {
                glyph = nextGlyph;
                marker.sprite = nextGlyph.HasValue ? TopiaForgeSprites.Glyph(nextGlyph.Value) : null;
                marker.color = theme.Text;
                marker.gameObject.SetActive(nextGlyph.HasValue);
            }
            if (showIdentity == hasIdentity && SameIdentity(entry, identity)) return;
            hasIdentity = showIdentity;
            identity = entry;
            number.SetText(showIdentity
                ? entry?.Number.ToString(CultureInfo.InvariantCulture) ?? UiIdentityPresentation.UnknownNumber
                : string.Empty);
            swatch.Go.SetActive(showIdentity);
            number.Go.SetActive(showIdentity);
            if (showIdentity) swatch.Paint(entry, theme.Text, theme.HighContrast);
        }

        internal void ApplyTheme(TopiaForgeResolvedTheme theme)
        {
            if (glyph.HasValue) marker.color = theme.Text;
            if (hasIdentity) swatch.Paint(identity, theme.Text, theme.HighContrast);
        }

        private static bool SameIdentity(UiIdentityEntry? left, UiIdentityEntry? right) =>
            left is { } first && right is { } second
                ? first.Number == second.Number && first.Pattern == second.Pattern && first.Color.Equals(second.Color)
                : left.HasValue == right.HasValue;
    }
}
