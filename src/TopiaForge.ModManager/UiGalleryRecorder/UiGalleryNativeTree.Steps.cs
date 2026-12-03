using System.Globalization;
using TMPro;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using UnityEngine;
using UnityEngine.UI;

namespace TopiaForge.ModManager
{
    internal sealed partial class UiGalleryNativeTree
    {
        private bool CaptureSteps(UiSteps source, RectTransform root, string path, UiThemeColor? backdrop)
        {
            if (root.childCount != source.Steps.Count) return false;
            Add(path, source.Id, nameof(UiSteps), root, State(UiCaptureNodeFlags.RequiresLabel, "Steps"), default);
            for (var i = 0; i < source.Steps.Count; i++)
            {
                var name = "Step " + (i + 1).ToString(CultureInfo.InvariantCulture);
                if (root.GetChild(i) is not RectTransform step || step.name != name ||
                    !CaptureStep(source.Steps[i], UiStepPresentation.For(source.Steps[i].Status, i),
                        step, ChildPath(path, i), backdrop)) return false;
            }

            return true;
        }

        private bool CaptureStep(UiStep source, UiStepPresentation presentation, RectTransform slot, string path, UiThemeColor? backdrop)
        {
            if (ChildGraphic<TopiaForgeRoundedImage>(slot, "Step fill") is not { isActiveAndEnabled: true } plate)
                return false;
            var fill = Over(plate, backdrop);
            var decoration = Decoration(slot, plate, "Step boundary", "Step shadow");
            var group = observations.Count;
            var content = new UiCaptureNodeContent(string.Empty, source.Label + " " + presentation.Word, 0f, 0f,
                UiCaptureNodeFlags.RequiresLabel | UiCaptureNodeFlags.RequiresNonColorCue | UiCaptureNodeFlags.HasNonColorCue,
                state: source.Status.ToString(), stateText: presentation.Word);
            Add(path, null, nameof(UiStep), plate.rectTransform, content,
                new UiCaptureNodePaint(null, fill, decoration.CornerRadius, decoration.BorderWidth, decoration.ShadowX, decoration.ShadowY));
            if (ChildGraphic<TopiaForgeRoundedImage>(slot, "Step boundary") is { isActiveAndEnabled: true } edge)
                Add(path + "/edge", null, "StepBoundary", edge.rectTransform, ArtEdge, ArtPaint(edge, backdrop));

            if (!GuideText(slot, "Step label", path + "/label", "StepLabel", source.Label, UiTextStyle.Label, fill) ||
                !GuideText(slot, "Step status", path + "/status", "StepStatus", presentation.Word, UiTextStyle.Caption, fill) ||
                !GuideText(slot, "Step detail", path + "/detail", "StepDetail", source.Detail, UiTextStyle.Caption, fill) ||
                !GuideText(slot, "Step number", path + "/number", "StepNumber", presentation.Number, UiTextStyle.Label, fill) ||
                !GuideMark<Image>(slot, "Step glyph", path + "/glyph", "StepGlyph", presentation.Glyph.HasValue, fill,
                    presentation.Glyph) ||
                !GuideMark<TopiaForgeRoundedImage>(slot, "Step dash", path + "/dash", "StepDash", presentation.Dash, fill) ||
                !GuideMark<TopiaForgeRoundedImage>(slot, "Step active ring", path + "/ring", "StepActiveRing",
                    presentation.Active && !Accessibility.ReducedMotion && Accessibility.MotionIntensity > 0d, fill))
                return false;

            if (source.Countdown is { } timer && !CaptureStepTimer(timer, slot, path, fill)) return false;
            RegisterGroup(group);
            return true;
        }

        private bool CaptureStepTimer(UiCountdown source, RectTransform slot, string path, UiThemeColor? fill)
        {
            if (!double.IsFinite(clockTime) || clockTime < 0d || source.ClockEpoch == null) return false;
            var remaining = UiStepPresentation.Remaining(source, clockTime, clockEpoch);
            var seconds = UiCountdownFormatting.WholeSeconds(remaining);
            var digits = UiCountdownFormatting.Digits(seconds, source.Format);
            var status = UiStatusPresentation.For(source, remaining);
            var label = UiStepPresentation.CountdownLabel(source);
            var timerPath = path + "/countdown";
            var count = ChildGraphic<TMP_Text>(slot, "Step countdown digits");
            if (count == null || count.text != digits || fill is not UiThemeColor background ||
                !ReadPaint(count, out var ink) ||
                !ReadStatusText(timerPath + "/digits", count, digits, UiTextStyle.Mono, ink, background, out var measured) ||
                !GuideText(slot, "Step countdown label", timerPath + "/label", "StepCountdownLabel", label, UiTextStyle.Label, fill) ||
                !GuideMark<Image>(slot, "Step countdown cue", timerPath + "/cue", "StepCountdownCue", status.Glyph.HasValue,
                    fill, status.Glyph)) return false;

            Add(timerPath, source.Id, nameof(UiCountdown), count.rectTransform, StatusContent(
                UiCountdownFormatting.Text(label, seconds, source.Format), status, seconds: seconds), default);
            return StoreStatusText(timerPath + "/digits", null, "StepCountdownDigits", measured,
                state: status.Level.ToString(), seconds: seconds);
        }

        private bool GuideText(RectTransform parent, string name, string path, string kind, string? value,
            UiTextStyle style, UiThemeColor? fill, bool inspectEllipsis = false)
        {
            var label = ChildGraphic<TMP_Text>(parent, name);
            if (string.IsNullOrEmpty(value)) return label is not { isActiveAndEnabled: true };
            return label is { isActiveAndEnabled: true, richText: false, parseCtrlCharacters: false } &&
                Text(path, null, kind, label, value, style, fill, UiCaptureNodeFlags.RequiresLabel, inspectEllipsis: inspectEllipsis);
        }

        private bool GuideMark<T>(RectTransform parent, string name, string path, string kind, bool visible,
            UiThemeColor? fill, UiGlyph? glyph = null) where T : Graphic
        {
            var mark = ChildGraphic<T>(parent, name);
            if (!visible) return mark is not { isActiveAndEnabled: true };
            if (mark is not { isActiveAndEnabled: true } ||
                glyph.HasValue && (mark is not Image image || image.sprite == null || image.sprite != TopiaForgeSprites.Glyph(glyph.Value)))
                return false;
            return AddStatusPaint(path, null, kind, mark, Bounds(mark.rectTransform), ArtMark, ArtPaint(mark, fill));
        }
    }
}
