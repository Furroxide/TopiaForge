using TopiaForge.Mods;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager
{
    internal static partial class UiGalleryCaptureFixture
    {
        internal static bool IsStepsLogFixture(string id) =>
            id is StepsLogGalleryPages.HorizontalId or StepsLogGalleryPages.VerticalId or
                StepsLogGalleryPages.OldestLogId or StepsLogGalleryPages.NewestLogId;

        private static UiSurfaceRequest? MatchStepsLog(string owner, UiWireEnvelope? envelope, UiSurfaceRequest request,
            UiThemeDescriptor? declared)
        {
            if (owner != Owner || envelope != null || !IsStepsLogFixture(request.Id) ||
                request.Kind is not (UiSurfaceKind.Window or UiSurfaceKind.Hud)) return null;
            if (!MatchStepsLogTheme(request, declared, out var sample)) return null;
            switch (request.Id)
            {
                case StepsLogGalleryPages.HorizontalId:
                case StepsLogGalleryPages.VerticalId:
                    if (request.Content is not UiSteps { Steps.Count: >= 2 } steps) return null;
                    var vertical = request.Id == StepsLogGalleryPages.VerticalId;
                    var origin = vertical ? 0d : (steps.Steps[1].Countdown?.EndsAt ?? 0d) - StepsLogGalleryPages.CountdownDuration;
                    if (!double.IsFinite(origin) || origin < 0d) return null;
                    var expected = StepsLogGalleryPages.Steps(request.Kind, vertical ? UiAxis.Vertical : UiAxis.Horizontal, origin, sample);
                    // The matched tree's countdown has the same clock binding as its native view.
                    return MatchGuideSurface(request, expected) && SameNode(steps, expected.Content) ? request : null;
                default:
                    var initial = StepsLogGalleryPages.Log(request.Kind, request.Id == StepsLogGalleryPages.NewestLogId,
                        sample, append: static () => { });
                    return MatchGuideSurface(request, initial) && SameNode(request.Content, initial.Content) ? initial : null;
            }
        }

        internal static UiSurfaceRequest? MatchAppendedLog(UiSurfaceRequest initial, UiNode? content, UiThemeDescriptor? declared)
        {
            if (initial.Kind != UiSurfaceKind.Window ||
                initial.Id is not (StepsLogGalleryPages.OldestLogId or StepsLogGalleryPages.NewestLogId) ||
                !MatchStepsLogTheme(initial, declared, out var sample)) return null;
            var expected = StepsLogGalleryPages.Log(initial.Kind, initial.Id == StepsLogGalleryPages.NewestLogId, sample, appended: true);
            return SameNode(content, expected.Content) ? expected : null;
        }

        private static bool MatchStepsLogTheme(UiSurfaceRequest request, UiThemeDescriptor? declared, out bool sample)
        {
            sample = Equals(request.Theme, IdentityGalleryPages.SampleTheme);
            return sample ? declared?.Id == IdentityGalleryPages.SampleTheme.Id : request.Theme == null && UsesKitIdentities(declared);
        }

        private static bool MatchGuideSurface(UiSurfaceRequest request, UiSurfaceRequest expected) =>
            request.Dismissible == expected.Dismissible && SameStatusSurface(request, expected, remote: false);

        private static bool SameSteps(UiSteps left, UiSteps right) =>
            left.Direction == right.Direction && SameEntries(left.Steps, right.Steps, static (first, second) =>
                first.Label == second.Label && first.Status == second.Status && first.Detail == second.Detail &&
                SameOptionalNode(first.Countdown, second.Countdown));

        private static bool SameLog(UiLog left, UiLog right) =>
            left.NewestFirst == right.NewestFirst && left.VisibleRows == right.VisibleRows && left.Origin == right.Origin &&
            SameEntries(left.Entries, right.Entries, static (first, second) =>
                first.Id == second.Id && first.At == second.At && first.Text == second.Text && first.Tone == second.Tone &&
                Equals(first.Speaker, second.Speaker) && SameEntries(first.Tags, second.Tags, static (a, b) => a.Equals(b)));
    }
}
