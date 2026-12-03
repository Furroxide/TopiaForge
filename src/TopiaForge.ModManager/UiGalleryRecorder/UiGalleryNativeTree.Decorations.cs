using System;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using UnityEngine;

namespace TopiaForge.ModManager
{
    internal sealed partial class UiGalleryNativeTree
    {
        private UiThemeDecoration? VisibleDecoration(RectTransform parent, UiThemeDecorationMode? mode = null)
        {
            var graphic = parent.Find("Style artwork")?.GetComponent<TopiaForgeDecorationGraphic>();
            if (graphic == null || !graphic.isActiveAndEnabled || graphic.canvasRenderer.cull ||
                graphic.canvasRenderer.GetInheritedAlpha() <= 0f || EffectiveColor(graphic).a <= 0f ||
                graphic.Artwork is not { } artwork || mode.HasValue && mode.Value != artwork.Mode)
                return null;

            var rect = graphic.rectTransform;
            Span<Rect> regions = stackalloc Rect[TopiaForgeDecorationGraphic.MaximumPaintRegions];
            var count = graphic.ReadPaintRegions(regions);
            for (var index = 0; index < count; index++)
            {
                var bounds = ProjectDecorationRegion(rect, regions[index]);
                if (Clip(rect, bounds).HasVisibleArea) return artwork;
            }
            return null;
        }

        private float ObservedTilt(RectTransform owner, RectTransform paint, UiCaptureRect bounds)
        {
            var tilt = -Mathf.DeltaAngle(0f, owner.localEulerAngles.z);
            return tilt != 0f && paint.gameObject.activeInHierarchy && Clip(paint, bounds).HasVisibleArea ? tilt : 0f;
        }

        private UiCaptureRect ProjectDecorationRegion(RectTransform rect, Rect region)
        {
            var bottomLeft = ScreenPoint(rect.TransformPoint(new Vector3(region.xMin, region.yMin)));
            var topLeft = ScreenPoint(rect.TransformPoint(new Vector3(region.xMin, region.yMax)));
            var topRight = ScreenPoint(rect.TransformPoint(new Vector3(region.xMax, region.yMax)));
            var bottomRight = ScreenPoint(rect.TransformPoint(new Vector3(region.xMax, region.yMin)));
            var left = Mathf.Min(Mathf.Min(bottomLeft.x, topLeft.x), Mathf.Min(topRight.x, bottomRight.x));
            var right = Mathf.Max(Mathf.Max(bottomLeft.x, topLeft.x), Mathf.Max(topRight.x, bottomRight.x));
            var top = Mathf.Min(Mathf.Min(bottomLeft.y, topLeft.y), Mathf.Min(topRight.y, bottomRight.y));
            var bottom = Mathf.Max(Mathf.Max(bottomLeft.y, topLeft.y), Mathf.Max(topRight.y, bottomRight.y));
            return new UiCaptureRect(left, top, right - left, bottom - top);
        }
    }
}
