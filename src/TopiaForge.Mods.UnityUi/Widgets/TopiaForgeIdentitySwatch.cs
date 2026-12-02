using TopiaForge.Mods;
using UnityEngine;
using UnityEngine.UI;

namespace TopiaForge.Mods.UnityUi
{
    /// <summary>Paints a palette identity with an independent border and a contrast-safe pattern.</summary>
    internal sealed class TopiaForgeIdentitySwatch : TopiaForgeContainer
    {
        private const float Radius = UiIdentityPresentation.SwatchRadius;
        private readonly TopiaForgeRoundedImage fill;
        private readonly TopiaForgeRoundedImage edge;
        private readonly TopiaForgeIdentityPatternGraphic pattern;

        internal TopiaForgeIdentitySwatch(TopiaForgeContainer parent)
            : base(parent.Host, parent.Scheme, parent.CreateChildGameObject("Identity swatch"))
        {
            fill = CreateGraphic<TopiaForgeRoundedImage>("Identity fill");
            pattern = CreateGraphic<TopiaForgeIdentityPatternGraphic>("Identity pattern");
            edge = CreateGraphic<TopiaForgeRoundedImage>("Identity edge");
            fill.SetShape(Radius);
        }

        internal void Paint(UiIdentityEntry? identity, Color textInk, bool highContrast)
        {
            var border = UiIdentityPresentation.SwatchEdge(highContrast);
            fill.color = ToColor(identity?.Color ?? UiIdentityPresentation.UnknownColor);
            edge.color = textInk;
            edge.SetShape(Radius, border);
            var mark = identity?.Pattern ?? UiIdentityPattern.Solid;
            var ink = identity?.PatternInk ?? UiThemeColors.MoreReadableExtreme(UiIdentityPresentation.UnknownColor);
            pattern.SetPattern(mark, ToColor(ink));
            TopiaForgeAnchors.Stretch(pattern.rectTransform, border + 1f, border + 1f, border + 1f, border + 1f);
        }

        private T CreateGraphic<T>(string name) where T : Graphic
        {
            var graphic = CreateChildGameObject(name).AddComponent<T>();
            graphic.raycastTarget = false;
            TopiaForgeAnchors.Stretch(graphic.rectTransform);
            return graphic;
        }

        private static Color ToColor(UiThemeColor color) => new Color32(color.R, color.G, color.B, 255);
    }
}
