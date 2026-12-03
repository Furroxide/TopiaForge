using System.Linq;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiMotionGalleryTests
    {
        private static void HudExample(FakeUiService viewer, UiThemeRef? theme, UiThemeMotion motion, bool reduced, Frames frames)
        {
            var request = MotionGalleryPages.HudTransitions(theme);
            using var surface = Open(viewer, request);
            var enter = new UiTransitionPlan(request.Enter, true, motion);
            var exit = new UiTransitionPlan(request.Exit, false, motion);

            var first = frames.Take(surface);
            Check(HudText(first).SemanticLabel == MotionGalleryPages.HudText &&
                first.Nodes.All(row => row.TransitionPhase == (reduced ? null : "entering") && row.IsRendered == reduced) &&
                (reduced || PaintMatches(first.Nodes[0], enter.Sample(0, false, 1))),
                "The authored HUD starts with complete semantics and uses its own entrance.");

            var midEnter = (int)(enter.DurationMs / 2);
            viewer.AdvanceMotion(midEnter);
            var entering = frames.Take(surface);
            Check(entering.Nodes.All(row => row.IsRendered) &&
                (reduced || PaintMatches(entering.Nodes[0], enter.Sample(midEnter, false, 1))),
                "The HUD enters with its effective palette and measured shell transform.");
            viewer.AdvanceMotion(501);
            var settled = frames.Take(surface);
            Check(settled.Nodes.All(row => row.IsRendered && row.TransitionPhase == null) &&
                settled.Nodes.Select(row => row.Kind).SequenceEqual(new[] { "Hud", "SurfaceTitle", nameof(UiText) }),
                "A settled passive HUD paints its panel, title and body text without overlay scrim or controls.");

            surface.Hide();
            var exitFirst = frames.Take(surface);
            AssertExit(exitFirst, 0);
            var midExit = (int)(exit.DurationMs / 2);
            viewer.AdvanceMotion(midExit);
            AssertExit(frames.Take(surface), midExit);
            viewer.AdvanceMotion(501);
            Check(frames.Take(surface).Nodes.All(row => !row.IsRendered && row.TransitionPhase == null),
                "Once the exit settles, the hidden HUD has no visible paint.");

            surface.Show();
            Check(surface.IsVisible && HudText(frames.Take(surface)).TransitionPhase == (reduced ? null : "entering"),
                "Showing the same accepted HUD begins a fresh entrance under the viewer's current motion preference.");
            viewer.AdvanceMotion(501);
            Check(frames.Take(surface).Nodes.All(row => row.IsRendered && row.TransitionPhase == null) && viewer.Toasts.Count == 0,
                "The second entrance settles without producing a toast.");

            void AssertExit(UiTreeCapture frame, int elapsed)
            {
                Check(!surface.IsVisible && (reduced
                    ? frame.Nodes.All(row => !row.IsRendered && row.TransitionPhase == null)
                    : frame.Nodes.Count == settled.Nodes.Count &&
                      frame.Nodes.All(row => row.IsRendered && row.IsInert == true && row.Id == null &&
                          row.SemanticLabel.Length == 0 && row.TransitionPhase == "exiting") &&
                      PaintMatches(frame.Nodes[0], exit.Sample(elapsed, false, 1))),
                    "Hiding the HUD retires semantics immediately and keeps only the themed exit paint.");
            }
        }

        private static UiCapturedNode HudText(UiTreeCapture frame) =>
            frame.Nodes.Single(row => row.Id == MotionGalleryPages.HudTextId);
    }
}
