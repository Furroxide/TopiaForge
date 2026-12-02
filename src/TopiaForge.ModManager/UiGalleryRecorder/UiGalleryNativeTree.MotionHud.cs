using TMPro;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using UnityEngine;
using UnityEngine.UI;

namespace TopiaForge.ModManager
{
    internal sealed partial class UiGalleryNativeTree
    {
        internal bool TryCaptureMotionHud(UiSurfaceRequest fixture, RectTransform surface, RectTransform composition,
            TMP_Text? title, TopiaForgeSurfaceMotion motion, bool exiting, out UiTreeCapture? result)
        {
            result = null;
            if (!UiGalleryCaptureFixture.IsMotionHudFixture(fixture.Id) || fixture.Content == null ||
                (surface != canvas.transform && !surface.IsChildOf(canvas.transform)) ||
                canvas.GetComponent<GraphicRaycaster>() is { isActiveAndEnabled: true } ||
                !motion.TryObserve(out var panel, out var aperture, out var sample) || aperture.parent != surface ||
                !composition.IsChildOf(panel) || title == null || !title.rectTransform.IsChildOf(panel) ||
                sample is { Opacity: <= 0f } || (exiting && !sample.HasValue) || !SingleChild(composition, out var native))
                return false;
            var fill = AncestorFill(composition);
            if (!fill.HasValue) return false;
            Add("/", fixture.Id, nameof(UiSurfaceKind.Hud), panel, EmptyContent, new UiCaptureNodePaint(null, fill));
            if (!Text("/title", null, "SurfaceTitle", title, fixture.Title, UiTextStyle.Heading, fill,
                    UiCaptureNodeFlags.RequiresLabel) ||
                !Visit(fixture.Content, native!, "/0", fill)) return false;
            if (sample is { } painted)
            {
                SurfaceAlpha *= painted.Opacity;
                AnnotateMotion(0, new UiCaptureMotion(painted, inert: exiting));
            }
            result = CompleteCapture(exitingHud: exiting);
            return true;
        }

        internal bool TryCaptureMotionHudNotice(UiSurfaceRequest fixture, RectTransform surface, RectTransform composition,
            RectTransform notice, UiLayoutException? failure, string? queuedNotice, TopiaForgeSurfaceMotion motion,
            bool exiting, out UiTreeCapture? result)
        {
            result = null;
            if (!UiGalleryCaptureFixture.IsMotionHudFixture(fixture.Id) ||
                (surface != canvas.transform && !surface.IsChildOf(canvas.transform)) ||
                canvas.GetComponent<GraphicRaycaster>() is { isActiveAndEnabled: true } ||
                !motion.TryObserve(out var panel, out var aperture, out var sample) || aperture.parent != surface ||
                !notice.IsChildOf(panel) || sample is { Opacity: <= 0f } || (exiting && !sample.HasValue))
                return false;

            var captured = failure != null
                ? TryCaptureLayoutNotice(fixture, surface, notice, failure, out result, queuedNotice)
                : TryCapture(fixture, surface, composition, notice, out result, queuedNotice: queuedNotice);
            if (!captured) return false;
            if (sample is { } painted)
            {
                SurfaceAlpha *= painted.Opacity;
                AnnotateMotion(0, new UiCaptureMotion(painted, inert: exiting));
                result = CompleteCapture(exitingHud: exiting);
            }
            return true;
        }
    }
}
