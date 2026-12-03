using System.Globalization;
using TMPro;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;

namespace TopiaForge.ModManager
{
    internal sealed partial class OwnerUiService
    {
        private sealed partial class UnityUiLayoutRenderer
        {
            private sealed partial class NativeArtLeaf
            {
                private readonly TopiaForgeRoundedImage? identityBadge;
                private readonly TMP_Text? identityBadgeNumber;

                private static TMP_Text CreateIdentityNumber(TopiaForgeContainer badge)
                {
                    var number = TopiaForgeTmp.Create(badge.CreateChildGameObject("Identity image number"));
                    TopiaForgeAnchors.Stretch(number.rectTransform);
                    number.richText = false;
                    number.parseCtrlCharacters = false;
                    number.textWrappingMode = TextWrappingModes.NoWrap;
                    number.alignment = TextAlignmentOptions.Center;
                    if (TopiaForgeFonts.For(TopiaForgeTextStyle.Label) is { } font) number.font = font;
                    number.fontStyle = TopiaForgeFonts.UseFauxBold ? FontStyles.Bold : FontStyles.Normal;
                    return number;
                }

                private void PaintIdentityBadge(UiLayoutRect box, UiThemeScheme scheme, bool visible, UiIdentityEntry? identity)
                {
                    identityBadge!.gameObject.SetActive(visible);
                    if (!visible) return;

                    var scale = ReadableGlyphScale;
                    var badge = UiIdentityPresentation.ImageBadge(box.Width, box.Height, scale);
                    var pair = scheme.GetPair(UiPaintRole.Surface);
                    PaintShape(identityBadge, badge, pair.Fill, 4f * scale);
                    identityBadgeNumber!.fontSize = TopiaForgeTokens.LabelSize * scale;
                    identityBadgeNumber.color = ColorOf(pair.On);
                    identityBadgeNumber.text = identity?.Number.ToString(CultureInfo.InvariantCulture) ?? UiIdentityPresentation.UnknownNumber;
                }
            }
        }
    }
}
