using System;
using System.Globalization;
using TopiaForge.Mods;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager
{
    internal static partial class UiGalleryCaptureFixture
    {
        internal static bool IsMotionFixture(string id) =>
            id is MotionGalleryPages.SwitcherSurface or MotionGalleryPages.StaggerSurface;

        internal static bool IsMotionHudFixture(string id) => id == MotionGalleryPages.HudSurface;

        private static UiSurfaceRequest? MatchMotion(string owner, UiWireEnvelope? envelope, UiSurfaceRequest request,
            UiThemeDescriptor? declared)
        {
            if (request.Kind == UiSurfaceKind.Hud) return MatchMotionHud(owner, envelope, request, declared);
            if (owner != Owner || envelope != null || request.Kind != UiSurfaceKind.Window || !IsMotionFixture(request.Id) ||
                !MatchesMotionTheme(request, declared)) return null;
            var stagger = request.Id == MotionGalleryPages.StaggerSurface;
            var content = stagger ? MotionGalleryPages.StaggerContent(MotionLayout.Row, 0, Ignore, Ignore) :
                MotionGalleryPages.SwitcherContent(UiTransition.Fade, 0, false, true, Ignore, Ignore, Ignore, Ignore);
            var expected = new UiSurfaceRequest(request.Id, stagger ? "Staggered layouts" : "Switcher presets",
                "", UiSurfaceKind.Window, 760f, 430f, content);
            if (request.Dismissible != expected.Dismissible || !SameStatusSurface(request, expected, remote: false) ||
                !SameNode(request.Content, expected.Content)) return null;
            return request.Theme == null ? expected : expected.WithTheme(request.Theme);
        }

        private static UiSurfaceRequest? MatchMotionHud(string owner, UiWireEnvelope? envelope,
            UiSurfaceRequest request, UiThemeDescriptor? declared)
        {
            var remote = envelope != null;
            var themeId = DeclaredThemeId(declared);
            var kit = request.Theme == null && themeId == null;
            var survival = owner == Owner && themeId == FoundationPages.SurvivalTheme.Id &&
                (request.Theme == null || Equals(request.Theme, FoundationPages.SurvivalTheme));
            if (remote)
            {
                if (owner != UiPresentationTheme.ReceiverOwner || envelope!.OwnerPackageId != RemoteFixtureOwner || !kit ||
                    envelope.ThemeId != null || !IsTransportId(request.Id, "remote-")) return null;
            }
            else if (!IsMotionHudFixture(request.Id) || owner is not (Owner or RemoteFixtureOwner) || !(kit || survival))
            {
                return null;
            }

            var expected = MotionGalleryPages.HudTransitions(request.Theme);
            return request.Dismissible == expected.Dismissible && request.ExplicitTransition == expected.ExplicitTransition &&
                SameStatusSurface(request, expected, remote) && SameNode(request.Content, expected.Content) ? expected : null;
        }

        internal static bool MatchesRetainedMotionHud(UiSurfaceRequest fixture, UiNode? content,
            UiThemeDescriptor? original, UiThemeDescriptor? declared, UiWireEnvelope? owner, UiWireEnvelope? latest)
        {
            if (!IsMotionHudFixture(fixture.Id) || !SameDescriptor(original, declared) || !SameNode(content, fixture.Content))
                return false;
            return owner == null ? latest == null :
                latest != null && owner.OwnerPackageId == latest.OwnerPackageId && owner.Generation == latest.Generation &&
                owner.ThemeId == latest.ThemeId && owner.PackageDigest.Span.SequenceEqual(latest.PackageDigest.Span) &&
                owner.DescriptorDigest.Span.SequenceEqual(latest.DescriptorDigest.Span);
        }

        internal static UiSurfaceRequest? MatchRetainedMotion(UiSurfaceRequest fixture, UiNode? content,
            UiThemeDescriptor? original, UiThemeDescriptor? declared)
        {
            if (!IsMotionFixture(fixture.Id) || !SameDescriptor(original, declared) || !MatchesMotionTheme(fixture, declared))
                return null;
            UiNode expected;
            if (fixture.Id == MotionGalleryPages.SwitcherSurface)
            {
                if (!UiLayoutTree.TryFind(content, MotionGalleryPages.SwitcherId, out var found, out _) ||
                    found is not UiAnimatedSwitcher switcher || !TryRevision(switcher.Key, out var revision)) return null;
                expected = MotionGalleryPages.SwitcherContent(switcher.Enter, revision,
                    switcher.Child is UiText { Text: MotionGalleryPages.LongCopy }, switcher.Child != null,
                    Ignore, Ignore, Ignore, Ignore);
            }
            else
            {
                if (!UiLayoutTree.TryFind(content, MotionGalleryPages.StaggerId, out var found, out _) ||
                    found is not UiStaggered stagger || !TryRevision(stagger.Key, out var revision)) return null;
                MotionLayout? layout = stagger.Child switch
                {
                    UiRow => MotionLayout.Row,
                    UiColumn => MotionLayout.Column,
                    UiWrap => MotionLayout.Wrap,
                    UiGrid => MotionLayout.Grid,
                    _ => null,
                };
                if (!layout.HasValue) return null;
                expected = MotionGalleryPages.StaggerContent(layout.Value, revision, Ignore, Ignore);
            }
            return SameNode(content, expected) ? StatusProjection(fixture, expected) : null;
        }

        private static bool MatchesMotionTheme(UiSurfaceRequest request, UiThemeDescriptor? descriptor) =>
            request.Theme == null ? DeclaredThemeId(descriptor) == null :
            Equals(request.Theme, FoundationPages.SurvivalTheme) && descriptor?.Id == FoundationPages.SurvivalTheme.Id;

        private static bool TryRevision(string key, out int revision) =>
            int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out revision);

        private static bool SameMotionSwitcher(UiAnimatedSwitcher first, UiAnimatedSwitcher second) =>
            first.Key == second.Key && first.Enter == second.Enter && first.Exit == second.Exit &&
            Equals(first.Cue, second.Cue) && SameOptionalNode(first.Child, second.Child);

        private static void Ignore() { }
        private static void Ignore(string value) { }
    }
}
