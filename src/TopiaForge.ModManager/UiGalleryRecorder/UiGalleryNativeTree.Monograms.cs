using System;
using System.Collections.Generic;
using TMPro;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using TopiaForge.UiGallery.Pages;
using UnityEngine;
using UnityEngine.UI;

namespace TopiaForge.ModManager
{
    internal sealed partial class UiGalleryNativeTree
    {
        internal bool TryCaptureMonograms(string fixture, RectTransform surface, RectTransform composition,
            IReadOnlyList<MonogramsPage.Sample> samples, out UiTreeCapture? result)
        {
            result = null;
            if (!MonogramsPage.IsFixture(fixture) || !surface.IsChildOf(canvas.transform) ||
                !composition.IsChildOf(surface) || samples.Count != MonogramsPage.Specs.Count) return false;
            var backdrop = AncestorFill(composition);
            Add("/", fixture, "NativeMonograms", composition, EmptyContent, new UiCaptureNodePaint(null, backdrop));
            for (var index = 0; index < samples.Count; index++)
            {
                var sample = samples[index];
                if (!ReferenceEquals(sample.Spec, MonogramsPage.Specs[index]) || sample.Widget.Go == null ||
                    !sample.Widget.Visible || !sample.Widget.Go.activeInHierarchy || sample.Widget.Scheme != Scheme ||
                    !sample.Widget.Rect.IsChildOf(composition)) return false;
                var start = observations.Count;
                if (!CaptureMonogram(sample, "/" + index + ":" + sample.Spec.Id, backdrop)) return false;
                RegisterGroup(start);
            }
            result = CompleteCapture();
            return true;
        }

        private bool CaptureMonogram(MonogramsPage.Sample sample, string path, UiThemeColor? backdrop)
        {
            var root = sample.Widget.Rect;
            var square = root.Find("Square") as RectTransform;
            var fill = square?.Find("Fill")?.GetComponent<Image>();
            var ring = square?.Find("Ring")?.GetComponent<Image>();
            var label = square?.Find("Label")?.GetComponent<TMP_Text>();
            if (fill == null || ring == null || label == null || label.font == null ||
                !MonogramShape(fill, ring, out var radius, out var border)) return false;
            var scale = MonogramScale(square!);
            var paint = ToRgb(EffectiveColor(fill));
            var passive = !fill.raycastTarget && !ring.raycastTarget && !label.raycastTarget;
            var flags = passive ? UiCaptureNodeFlags.None : UiCaptureNodeFlags.InvalidLayout;
            var fillVisible = fill.isActiveAndEnabled && !fill.canvasRenderer.cull;
            var ringVisible = ring.isActiveAndEnabled && !ring.canvasRenderer.cull;
            var fillFlags = UiCaptureNodeFlags.Decorative;
            var ringFlags = UiCaptureNodeFlags.Decorative | UiCaptureNodeFlags.BoundaryMark;
            if (!fillVisible || !MonogramOpaque(fill)) fillFlags |= UiCaptureNodeFlags.InvalidLayout;
            if (ring.enabled && (!ringVisible || !MonogramOpaque(ring))) ringFlags |= UiCaptureNodeFlags.InvalidLayout;
            Add(path, sample.Spec.Id, "Monogram", root, State(flags | UiCaptureNodeFlags.Decorative),
                new UiCaptureNodePaint(null, backdrop, radius * scale, ring.isActiveAndEnabled ? border * scale : 0f));
            Add(path + "/fill", null, "MonogramFill", fill.rectTransform, State(fillFlags),
                new UiCaptureNodePaint(null, paint, radius * scale), visible: fillVisible);
            Add(path + "/ring", null, "MonogramRing", ring.rectTransform,
                State(ringFlags),
                new UiCaptureNodePaint(ToRgb(EffectiveColor(ring)), backdrop, radius * scale, border * scale),
                visible: ringVisible);

            // Only the source-owned literal may leave the process, even if a native label was replaced.
            var literal = label.text == sample.Spec.Letter && !label.richText && !label.enableAutoSizing &&
                label.textWrappingMode == TextWrappingModes.NoWrap && (label.fontStyle & FontStyles.UpperCase) == 0;
            if (!literal) flags |= UiCaptureNodeFlags.InvalidLayout;
            var height = 0f;
            var textScale = MonogramScale(label.rectTransform);
            var bounds = Bounds(label.rectTransform);
            var clipped = false;
            var visibleQuad = false;
            label.ForceMeshUpdate();
            var info = label.textInfo;
            if (label.isActiveAndEnabled && info.characterCount == 0) return false;
            for (var line = 0; line < info.lineCount; line++)
                height = Mathf.Max(height, (info.lineInfo[line].ascender - info.lineInfo[line].descender) * textScale);
            for (var index = 0; index < info.characterCount; index++)
            {
                var character = info.characterInfo[index];
                if (!character.isVisible) continue;
                var ink = AtPoints(ScreenPoint(label.rectTransform.TransformPoint(character.bottomLeft)),
                    ScreenPoint(label.rectTransform.TransformPoint(character.topRight)));
                visibleQuad |= ink.Width > 0f && ink.Height > 0f;
                clipped |= !ClipContains(bounds, ink);
            }
            var glyphVisible = label.isActiveAndEnabled && !label.canvasRenderer.cull && visibleQuad;
            if (!glyphVisible || !MonogramOpaque(label)) flags |= UiCaptureNodeFlags.InvalidLayout;
            var face = label.font.faceInfo;
            fonts.Add(new UiGalleryFontFact(path + "/glyph", face.familyName, face.styleName, label.fontSize * textScale,
                face.ascentLine, face.descentLine, height));
            Observe(path + "/glyph", sample.Spec.Id, "MonogramGlyph", bounds, Clip(label.rectTransform, bounds),
                new UiCaptureNodeContent(literal ? sample.Spec.Letter : string.Empty, sample.Spec.Letter, height,
                    sample.Spec.Size * .5f * PixelsPerUnit, flags, passive ? "pass-through" : "blocks-input"),
                new UiCaptureNodePaint(ToRgb(EffectiveColor(label)), paint),
                visible: glyphVisible,
                intended: label.gameObject.activeInHierarchy, contentClipped: clipped);
            return true;
        }

        private static bool MonogramOpaque(Graphic graphic)
        {
            var alpha = EffectiveColor(graphic).a * graphic.canvasRenderer.GetInheritedAlpha();
            return alpha >= .999f && alpha <= 1f;
        }

        private static bool MonogramShape(Image fill, Image ring, out float radius, out float border)
        {
            radius = border = 0f;
            if (fill.type != Image.Type.Sliced || ring.enabled && ring.type != Image.Type.Sliced) return false;
            foreach (var candidate in new[] { TopiaForgeRadius.Chip, TopiaForgeRadius.Control })
            {
                if (fill.sprite != TopiaForgeSprites.Fill(candidate)) continue;
                radius = (float)candidate;
                foreach (var thickness in new[] { TopiaForgeTokens.BorderStandard, TopiaForgeTokens.BorderStrong })
                    if (ring.sprite == TopiaForgeSprites.Ring(candidate, thickness))
                    { border = thickness; return true; }
            }
            return false;
        }

        // Measure across the full element. A one-point span amplifies screen-coordinate rounding
        // at fractional canvas scales enough to misclassify an otherwise exact heading height.
        private float MonogramScale(RectTransform rect) => rect.rect.height <= 0f ? 0f :
            Vector2.Distance(ScreenPoint(rect.TransformPoint(Vector3.zero)),
                ScreenPoint(rect.TransformPoint(new Vector3(0f, rect.rect.height, 0f)))) / rect.rect.height;
    }
}
