using System;
using System.IO;
using TopiaForge.Mods;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager.Tests
{
    internal static class UiGalleryStepsLogPolicyTests
    {
        internal static void Run()
        {
            var sample = UiThemePackParser.Parse(File.ReadAllBytes(Path.Combine(Program.FindRepoRoot(),
                "mods", "TopiaForge.UiGallery", "ui", "themes", "survival-identities.json"))).Value!;
            const string owner = UiGalleryCaptureFixture.Owner;
            foreach (var kind in new[] { UiSurfaceKind.Window, UiSurfaceKind.Hud })
            {
                var horizontal = StepsLogGalleryPages.Steps(kind, UiAxis.Horizontal, 41.25, true);
                var clock = ((UiSteps)horizontal.Content!).Steps[1].Countdown!;
                UiClockBinding.Bind(horizontal.Content, "fixture-clock");
                Require(UiGalleryCaptureFixture.Match(owner, false, null, horizontal, sample)?.Content is UiSteps staged &&
                    ReferenceEquals(staged.Steps[1].Countdown, clock), "The exact Steps recipe keeps its bound epoch at the recorder.");
                Require(UiGalleryCaptureFixture.Match(owner, false, null, horizontal) == null &&
                    UiGalleryCaptureFixture.Match("unrelated.owner", false, null, horizontal, sample) == null,
                    "A missing exact sample declaration or unrelated owner cannot arm the Steps recorder.");
                var vertical = StepsLogGalleryPages.Steps(kind, UiAxis.Vertical, 0);
                Require(UiGalleryCaptureFixture.Match(owner, false, null, vertical)?.Id == StepsLogGalleryPages.VerticalId,
                    "The exact untimed vertical fixture is admitted.");

                foreach (var newest in new[] { false, true })
                {
                    var initial = StepsLogGalleryPages.Log(kind, newest, true, append: static () => { });
                    var appended = StepsLogGalleryPages.Log(kind, newest, true, appended: true);
                    var bounded = StepsLogGalleryPages.Log(kind, newest, true, bounded: true, appended: true);
                    Require(UiGalleryCaptureFixture.Match(owner, false, null, initial, sample)?.Id == initial.Id &&
                        UiGalleryCaptureFixture.Match(owner, false, null, initial) == null,
                        "The recorder accepts the full canonical local Log with its own declared sample palette.");
                    Require((UiGalleryCaptureFixture.MatchAppendedLog(initial, appended.Content, sample) != null) ==
                        (kind == UiSurfaceKind.Window) &&
                        UiGalleryCaptureFixture.MatchAppendedLog(initial, bounded.Content, sample) == null &&
                        UiGalleryCaptureFixture.MatchAppendedLog(initial, initial.Content, sample) == null,
                        "The retained local capture accepts only the exact append replacement in a window.");
                }
            }

            Console.WriteLine("Gallery Steps and Log recorder policy passed the bound countdown, precise palettes and canonical append.");
        }

        private static void Require(bool passed, string message)
        {
            if (!passed) throw new InvalidOperationException(message);
        }
    }
}
