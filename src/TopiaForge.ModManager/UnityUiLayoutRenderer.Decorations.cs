using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using UnityEngine;
using UnityEngine.UI;

namespace TopiaForge.ModManager
{
    internal sealed partial class OwnerUiService
    {
        private sealed partial class UnityUiLayoutRenderer
        {
            private sealed class NativeDecorationPaint
            {
                private readonly TopiaForgeDecorationGraphic graphic;
                private Mask? mask;

                private NativeDecorationPaint(TopiaForgeContainer host, TopiaForgeRoundedImage border)
                {
                    graphic = AddGraphic<TopiaForgeDecorationGraphic>(host, "Style artwork");
                    graphic.rectTransform.SetSiblingIndex(border.rectTransform.GetSiblingIndex());
                    TopiaForgeAnchors.Stretch(graphic.rectTransform);
                }

                internal static UiThemeDecoration? Apply(ref NativeDecorationPaint? paint, TopiaForgeContainer host,
                    TopiaForgeRoundedImage fill, TopiaForgeRoundedImage border, UiSurfaceArtwork? assets,
                    UiThemeDescriptor? declared, UiThemeDecoration? artwork, UiThemeScheme colors, UiPaintRole role)
                {
                    var sprite = artwork == null ? null : assets?.ResolveDecoration(declared, artwork);
                    if (sprite == null || artwork == null)
                    {
                        paint?.Clear();
                        return null;
                    }

                    paint ??= new NativeDecorationPaint(host, border);
                    paint.Show(host, fill, border, sprite, artwork, ColorOf(UiDecorationContrast.Tint(artwork, colors, role)));
                    return artwork;
                }

                private void Show(TopiaForgeContainer host, TopiaForgeRoundedImage fill, TopiaForgeRoundedImage border,
                    Sprite sprite, UiThemeDecoration artwork, Color tint)
                {
                    if (artwork.Mode == UiThemeDecorationMode.Frame)
                    {
                        if (graphic.rectTransform.parent != host.Rect)
                        {
                            graphic.rectTransform.SetParent(host.Rect, worldPositionStays: false);
                            graphic.rectTransform.SetSiblingIndex(border.rectTransform.GetSiblingIndex());
                            TopiaForgeAnchors.Stretch(graphic.rectTransform);
                        }
                        if (mask != null) mask.enabled = false;
                    }
                    else
                    {
                        if (mask == null)
                        {
                            mask = fill.gameObject.AddComponent<Mask>();
                            mask.showMaskGraphic = true;
                        }
                        mask.enabled = true;
                        if (graphic.rectTransform.parent != fill.rectTransform)
                        {
                            graphic.rectTransform.SetParent(fill.rectTransform, worldPositionStays: false);
                            TopiaForgeAnchors.Stretch(graphic.rectTransform);
                        }
                    }

                    graphic.SetArtwork(sprite, artwork, tint);
                    graphic.enabled = true;
                }

                private void Clear()
                {
                    graphic.enabled = false;
                    graphic.ClearArtwork();
                    if (mask != null) mask.enabled = false;
                }
            }
        }
    }
}
