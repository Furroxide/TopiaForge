using System;
using System.Globalization;
using TMPro;
using TopiaForge.Mods;
using UnityEngine;
using UnityEngine.UI;

namespace TopiaForge.Mods.UnityUi
{
    /// <summary>One settled, click-through marker in the viewer's shared world canvas.</summary>
    internal sealed partial class TopiaForgeWorldMarkerView : TopiaForgeContainer
    {
        private readonly CanvasGroup opacity;
        private readonly TopiaForgeContainer labels;
        private readonly TopiaForgeRoundedImage shadow;
        private readonly TopiaForgeRoundedImage plate;
        private readonly TopiaForgeRoundedImage boundary;
        private readonly TMP_Text name;
        private readonly TMP_Text distance;
        private readonly TopiaForgeRoundedImage glyphPlate;
        private readonly TopiaForgeRoundedImage identityRing;
        private readonly Image glyph;
        private readonly TopiaForgeContainer badge;
        private readonly TopiaForgeRoundedImage badgePlate;
        private readonly TMP_Text number;

        private UiThemeDescriptor? paintedTheme;
        private TMP_FontAsset? registeredFont;
        private UiIdentityRef? paintedIdentity;
        private UiTone paintedTone;
        private bool highContrast;
        private float appearance;
        private float nativeUnitScale;
        private float screenUnitScale;
        private float nameHeight;
        private float distanceHeight;
        private UiLayoutDecoration decoration;
        private UiLayoutExtent labelSize;
        private float arrowDegrees;

        internal TopiaForgeWorldMarkerView(TopiaForgeContainer parent)
            : base(parent.Host, parent.Scheme, parent.CreateChildGameObject("World marker"))
        {
            TopiaForgeAnchors.Stretch(Rect);
            opacity = Go.AddComponent<CanvasGroup>();
            opacity.interactable = false;
            opacity.blocksRaycasts = false;
            labels = Stack("Marker label");
            shadow = Graphic<TopiaForgeRoundedImage>(labels, "Marker shadow");
            plate = Graphic<TopiaForgeRoundedImage>(labels, "Marker plate");
            boundary = Graphic<TopiaForgeRoundedImage>(labels, "Marker boundary");
            name = Label(labels, "Marker name");
            distance = Label(labels, "Marker distance");
            glyphPlate = Graphic<TopiaForgeRoundedImage>(this, "Marker glyph plate");
            identityRing = Graphic<TopiaForgeRoundedImage>(this, "Marker identity ring");
            glyph = Graphic<Image>(this, "Marker glyph", centred: true);
            glyph.preserveAspect = true;
            badge = Stack("Marker number badge");
            badgePlate = Graphic<TopiaForgeRoundedImage>(badge, "Marker number plate");
            number = Label(badge, "Marker identity number");
            number.alignment = TextAlignmentOptions.Center;
            Go.SetActive(false);
        }

        internal UiLayoutExtent Measure(UiWorldMarkerRequest request, UiThemeDescriptor descriptor,
            TMP_FontAsset? font, bool contrast, string? distanceText, float pixelsPerUnit, float canvasScale)
        {
            var scale = pixelsPerUnit / canvasScale;
            var typeChanged = !ReferenceEquals(paintedTheme, descriptor) || registeredFont != font ||
                nativeUnitScale != scale || screenUnitScale != pixelsPerUnit;
            if (typeChanged)
            {
                PaintTypography(name, descriptor, font, scale);
                PaintTypography(distance, descriptor, font, scale);
                PaintTypography(number, descriptor, font, scale);
                registeredFont = font;
                nativeUnitScale = scale;
                screenUnitScale = pixelsPerUnit;
            }
            if (name.font == null || distance.font == null || number.font == null) return default;

            var styleChanged = typeChanged || highContrast != contrast;
            if (styleChanged || paintedTone != request.Tone || !Equals(paintedIdentity, request.Identity))
                Paint(request, descriptor, contrast);
            highContrast = contrast;
            paintedTheme = descriptor;
            var shownDistance = distanceText ?? string.Empty;
            if (!styleChanged && name.text == request.Label && distance.text == shownDistance) return labelSize;

            name.text = request.Label;
            distance.text = shownDistance;
            var labelMetrics = name.GetPreferredValues(name.text, float.PositiveInfinity, float.PositiveInfinity);
            var rangeMetrics = shownDistance.Length == 0 ? Vector2.zero :
                distance.GetPreferredValues(shownDistance, float.PositiveInfinity, float.PositiveInfinity);
            var referenceHeight = descriptor.GetText(UiTextStyle.Label).ReferenceSize * scale;
            nameHeight = Math.Max(referenceHeight, labelMetrics.y);
            distanceHeight = shownDistance.Length == 0 ? 0f : Math.Max(referenceHeight, rangeMetrics.y);
            var width = Math.Max(labelMetrics.x, rangeMetrics.x) / scale + 2d * PaddingX;
            var height = (nameHeight + distanceHeight) / scale + 2d * PaddingY + (distanceHeight > 0 ? PaddingY : 0d);
            decoration = UiWorldMarkerProjection.LabelDecoration(descriptor, new UiLayoutExtent(width, height), contrast);
            var outline = (float)decoration.BorderWidth * scale;
            var radius = (float)decoration.CornerRadius * scale;
            plate.SetShape(radius);
            boundary.SetShape(radius, outline);
            boundary.enabled = outline > 0f;
            shadow.SetShape(radius);
            var margins = decoration.ShadowOutsets;
            shadow.enabled = margins.Left + margins.Right + margins.Top + margins.Bottom > 0d;
            labelSize = new UiLayoutExtent((width + margins.Left + margins.Right) * pixelsPerUnit,
                (height + margins.Top + margins.Bottom) * pixelsPerUnit);
            return labelSize;
        }

        internal void Present(in UiWorldMarkerPlacement placement, UiLayoutRect canvas, float canvasScale,
            Sprite? mask, TopiaForgeEffectiveAccessibility accessibility, float unscaledDelta)
        {
            if (!placement.Visible) { Hide(); return; }
            if (!Go.activeSelf) Go.SetActive(true);
            var duration = paintedTheme!.Motion.FastMs * .001f;
            var animate = !accessibility.ReducedMotion && accessibility.MotionIntensity > 0f && duration > 0f;
            appearance = animate ? Math.Min(1f, appearance + Math.Max(0f, unscaledDelta) / duration) : 1f;
            var alpha = appearance * placement.Opacity;
            if (opacity.alpha != alpha) opacity.alpha = alpha;

            var sprite = placement.OnEdge ? TopiaForgeSprites.Glyph(UiGlyph.Next) : mask ?? TopiaForgeSprites.Glyph(placement.Glyph);
            if (glyph.sprite != sprite) glyph.sprite = sprite;
            var degrees = placement.OnEdge ? -placement.ArrowDegrees : 0f;
            if (degrees != arrowDegrees)
            {
                arrowDegrees = degrees;
                glyph.rectTransform.localRotation = Quaternion.Euler(0f, 0f, degrees);
            }
            PositionGraphic(glyphPlate.rectTransform, placement.GlyphBounds, canvas, canvasScale);
            PositionGraphic(glyph.rectTransform, placement.GlyphBounds, canvas, canvasScale);
            if (identityRing.enabled) PositionGraphic(identityRing.rectTransform, placement.GlyphBounds, canvas, canvasScale);
            ShowGroup(badge, placement.IdentityBounds.HasArea);
            if (placement.IdentityBounds.HasArea)
            {
                PositionGraphic(badgePlate.rectTransform, placement.IdentityBounds, canvas, canvasScale);
                PositionGraphic(number.rectTransform, placement.IdentityBounds, canvas, canvasScale);
            }
            ShowGroup(labels, !placement.GlyphOnly);
            if (!placement.GlyphOnly) PlaceLabels(placement.LabelBounds, canvas, canvasScale);
        }

        internal void Hide()
        {
            appearance = 0f;
            if (Go != null && Go.activeSelf) Go.SetActive(false);
        }

        private void Paint(UiWorldMarkerRequest request, UiThemeDescriptor descriptor, bool contrast)
        {
            paintedTone = request.Tone;
            paintedIdentity = request.Identity;
            var scheme = descriptor.SelectScheme(hud: true, highContrast: contrast);
            var pair = scheme.GetPair(UiPaintRole.Surface);
            var tone = scheme.ResolveForeground(request.Tone, UiPaintRole.Surface);
            var identity = UiIdentityPresentation.Resolve(request.Identity, descriptor);
            var hasBadge = request.Identity != null;
            var colour = identity?.Color ?? UiIdentityPresentation.UnknownColor;
            var glyphBackground = hasBadge ? identity?.PatternInk ?? UiThemeColors.MoreReadableExtreme(colour) : pair.Fill;

            name.color = distance.color = number.color = Colour(pair.On);
            plate.color = badgePlate.color = Colour(pair.Fill);
            shadow.color = new Color(0f, 0f, 0f, .4f);
            boundary.color = Colour(hasBadge ? UiThemeColors.RepairForeground(colour, pair.Fill, contrast ? 4.5d : 3d) : tone);
            glyphPlate.color = Colour(glyphBackground);
            glyphPlate.SetShape(PaddingY * nativeUnitScale);
            glyph.color = Colour(hasBadge ? colour : tone);
            identityRing.enabled = hasBadge;
            identityRing.color = Colour(colour);
            identityRing.SetShape(PaddingY * nativeUnitScale, UiIdentityPresentation.SwatchEdge(contrast) * nativeUnitScale);
            badgePlate.SetShape(PaddingY * nativeUnitScale);
            number.text = hasBadge ? identity?.Number.ToString(CultureInfo.InvariantCulture) ?? UiIdentityPresentation.UnknownNumber : string.Empty;
        }

        private static void PaintTypography(TMP_Text label, UiThemeDescriptor descriptor, TMP_FontAsset? font, float scale)
        {
            var role = descriptor.GetText(UiTextStyle.Label);
            label.font = font ?? TopiaForgeFonts.ForThemeRole(role.Font, TopiaForgeTextStyle.Label) ?? label.font;
            var face = label.font != null ? label.font.faceInfo : default;
            var metrics = TopiaForgeTypographyMetrics.Resolve(role, 1f, face.pointSize, face.ascentLine, face.descentLine, face.scale);
            label.fontSize = metrics.PointSize * scale;
            label.characterSpacing = metrics.CharacterSpacing;
            label.fontStyle = TopiaForgeFonts.UseFauxBold ? FontStyles.Bold : FontStyles.Normal;
        }

        private static Color Colour(UiThemeColor value) => new Color32(value.R, value.G, value.B, 255);

        private static void ShowGroup(TopiaForgeContainer group, bool visible)
        {
            if (group.Go.activeSelf != visible) group.Go.SetActive(visible);
        }
    }
}
