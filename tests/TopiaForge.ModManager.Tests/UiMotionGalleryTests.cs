using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.UiGallery;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiMotionGalleryTests
    {
        private const string Manifest = "tests/fixtures/ui-kit/k4-motion-captures.json";
        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        };

        private const BindingFlags Internals = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly PropertyInfo MotionValue = typeof(UiCapturedNode).GetProperty("Motion", Internals)!;
        private static readonly PropertyInfo MotionSample = Nullable.GetUnderlyingType(MotionValue.PropertyType)!
            .GetProperty("Sample", Internals)!;

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "CaptureForFixture")]
        private static extern UiTreeCapture CaptureForFixture(FakeUiSurface surface, UiCaptureViewport viewport,
            string state, float scrollOffset, bool? hudScheme);

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_FillOpacity")]
        private static extern float? Opacity(UiCapturedNode row);

        internal static void Run()
        {
            MotionLifecycleAndCapacity();
            var expected = File.ReadAllText(Path.Combine(Program.FindRepoRoot(), Manifest));
            var actual = CaptureManifest();
            if (expected != actual)
            {
                using var baseline = JsonDocument.Parse(expected);
                using var candidate = JsonDocument.Parse(actual);
                foreach (var group in new[] { "cases", "hudCases" })
                {
                    var oldCases = baseline.RootElement.GetProperty(group);
                    foreach (var test in candidate.RootElement.GetProperty(group).EnumerateObject())
                        Check(oldCases.TryGetProperty(test.Name, out var prior) && JsonElement.DeepEquals(prior, test.Value),
                            "Motion capture changed for " + group + "/" + test.Name + ".");
                }
                Check(false, "Motion capture metadata or case coverage changed.");
            }
            Console.WriteLine("K4 Gallery motion checks passed, including 64 HUD profiles and 512 HUD snapshots.");
        }

        internal static void WriteManifest(string path) => File.WriteAllText(path, CaptureManifest(), new UTF8Encoding(false));

        private static string CaptureManifest()
        {
            var path = Path.Combine(Program.FindRepoRoot(), "mods/TopiaForge.UiGallery/ui/themes/survival.json");
            var survival = File.ReadAllText(path);
            using var json = JsonDocument.Parse(survival);
            var motion = json.RootElement.GetProperty("motion");
            var survivalMotion = new UiThemeMotion(motion.GetProperty("fastMs").GetSingle(),
                motion.GetProperty("baseMs").GetSingle(), motion.GetProperty("slowMs").GetSingle(),
                motion.GetProperty("ease").GetString() == "outBack" ? UiThemeEase.OutBack : UiThemeEase.OutCubic);
            var cases = new SortedDictionary<string, GoldenCase>(StringComparer.Ordinal);
            var hudCases = new SortedDictionary<string, GoldenCase>(StringComparer.Ordinal);
            foreach (var sample in new[] { false, true })
                foreach (var hud in new[] { false, true })
                    foreach (var (width, height) in new[] { (1920, 1080), (2560, 1440) })
                        foreach (var scale in new[] { 1f, 2f })
                            foreach (var contrast in new[] { false, true })
                                foreach (var reduced in new[] { false, true })
                                    foreach (var guest in new[] { false, true })
                                    {
                                        var name = FormattableString.Invariant($"{(sample ? "survival" : "kit")}/{(hud ? "hud" : "paper")}/{width}x{height}/{scale}x/{(contrast ? "contrast" : "normal")}/{(reduced ? "reduced" : "full")}/{(guest ? "guest-local" : "host-local")}");
                                        using var session = new FakePlayerDirectory();
                                        var id = guest ? session.Add(new ParticipantId("motion-viewer"), "Viewer").Id : session.Local!.Id;
                                        var viewer = session.State(id).Ui;
                                        GalleryDecorationAssets.Install(viewer);
                                        Ready(viewer.AddThemeFixture(survival));
                                        UiThemeRef? theme = sample ? new UiThemeRef("survival") : null;
                                        Ready(viewer.Themes.UseTheme(theme));
                                        viewer.CompletePendingThemeRegistrations();
                                        Ready(viewer.ApplyAccessibility(new UiAccessibilityPreferences(contrast, scale, reduced)));

                                        using var frames = new Frames(name, new UiCaptureViewport(width, height), hud,
                                            sample ? "survival" : UiThemePackParser.Default.Id);
                                        var timing = sample ? survivalMotion : UiThemePackParser.Default.Motion;
                                        SwitcherExamples(viewer, theme, timing, reduced, frames);
                                        StaggerExamples(viewer, theme, reduced, frames);
                                        cases.Add(name, frames.Result());
                                        if (hud)
                                        {
                                            using var hudFrames = new Frames(name, new UiCaptureViewport(width, height), hud: null,
                                                sample ? "survival" : UiThemePackParser.Default.Id);
                                            HudExample(viewer, theme, timing, reduced, hudFrames);
                                            hudCases.Add(name, hudFrames.Result());
                                        }
                                    }

            return JsonSerializer.Serialize(new
            {
                schema = 1,
                caseCount = cases.Count,
                snapshots = cases.Values.Sum(row => row.Snapshots),
                cases,
                hudCaseCount = hudCases.Count,
                hudSnapshots = hudCases.Values.Sum(row => row.Snapshots),
                hudCases,
            }, new JsonSerializerOptions(Json) { WriteIndented = true, NewLine = "\n" }) + "\n";
        }

        private static void SwitcherExamples(FakeUiService viewer, UiThemeRef? theme, UiThemeMotion tokens,
            bool reduced, Frames frames)
        {
            var preview = new GalleryMotionPreview(stagger: false);
            using var surface = Open(viewer, preview.Request(theme));
            preview.Follow(surface);
            Check(Text(frames.Take(surface)).TransitionPhase == null, "The first Gallery switcher revision is settled.");
            foreach (var preset in Enum.GetValues<UiTransition>())
            {
                Ready(surface.ChangeDropdown(MotionGalleryPages.PresetField, preset.ToString()));
                Check(Text(frames.Take(surface)).TransitionPhase == null, "Changing only the preset leaves the key settled.");
                Ready(surface.ActivateButton(MotionGalleryPages.ChangeKey));
                var entry = frames.Take(surface);
                var current = Text(entry);
                var characterCount = new UiTypewriterText(current.Text).CharacterCount;
                var enter = new UiTransitionPlan(preset, true, tokens, characterCount);
                var exit = new UiTransitionPlan(preset, false, tokens);

                if (reduced || preset == UiTransition.None)
                {
                    Check(current.TransitionPhase == null && entry.Nodes.All(row => row.IsInert != true),
                        "An instant preset or reduced motion suppresses old paint.");
                }
                else
                {
                    var initial = enter.Sample(0f, false, 1f);
                    Check(current.TransitionPhase == "entering" && current.TransitionProgress == 0f &&
                        PaintMatches(current, initial) && current.Text == current.SemanticLabel &&
                        current.VisibleCharacters == initial.VisibleCharacters,
                        "The committed first frame matches the theme plan and keeps the complete accessible copy.");
                    var previous = entry.Nodes.Single(row => row.IsInert == true && row.Kind == nameof(UiText));
                    Check(previous.TransitionPhase == "exiting" && previous.IsRendered && previous.SemanticLabel.Length == 0 &&
                        previous.X >= current.X - .002f && previous.Y >= current.Y - .002f &&
                        previous.X + previous.Width <= current.X + current.Width + .002f &&
                        previous.Y + previous.Height <= current.Y + current.Height + .002f,
                        "The previous text is inert and drawn only inside the current aperture.");

                    var middle = (int)(Math.Min(enter.DurationMs, exit.DurationMs) / 2f);
                    viewer.AdvanceMotion(middle);
                    var halfway = frames.Take(surface);
                    var entering = Text(halfway);
                    var exiting = halfway.Nodes.Single(row => row.IsInert == true && row.Kind == nameof(UiText));
                    var incoming = enter.Sample(middle, false, 1f);
                    var outgoing = exit.Sample(middle, false, 1f);
                    Check(Near(entering.TransitionProgress, incoming.Progress) && PaintMatches(entering, incoming) &&
                        Near(exiting.TransitionProgress, outgoing.Progress) && PaintMatches(exiting, outgoing),
                        "The enter and exit clocks sample the selected theme independently.");
                    Ready(surface.ActivateButton(MotionGalleryPages.KeepKey));
                    var same = Text(frames.Take(surface));
                    Check(same.Text != entering.Text && same.TransitionProgress == entering.TransitionProgress,
                        "An in-flight equal-key revision keeps its progress and replaces the full text in place.");
                    if (same.VisibleCharacters is { } visible)
                        Check(visible <= new UiTypewriterText(same.Text).CharacterCount, "A live typewriter count fits the replacement text.");
                }

                viewer.AdvanceMotion(501);
                Check(Text(frames.Take(surface)).TransitionPhase == null, "Every preset retires within its bounded duration.");
            }

            Ready(surface.ChangeDropdown(MotionGalleryPages.PresetField, nameof(UiTransition.Fade)));
            Ready(surface.ActivateButton(MotionGalleryPages.ToggleChild));
            Check(frames.Take(surface).Nodes.All(row => row.Id != MotionGalleryPages.TextId),
                "A null commit removes the semantic child.");
            viewer.AdvanceMotion(501);
            Ready(surface.ActivateButton(MotionGalleryPages.ToggleChild));
            Check(Text(frames.Take(surface)).TransitionPhase == (reduced ? null : "entering"),
                "Restoring a present child starts its appearance with the same key.");
        }

        private static void StaggerExamples(FakeUiService viewer, UiThemeRef? theme, bool reduced, Frames frames)
        {
            var preview = new GalleryMotionPreview(stagger: true);
            using var surface = Open(viewer, preview.Request(theme));
            preview.Follow(surface);
            foreach (var layout in Enum.GetValues<MotionLayout>())
            {
                Ready(surface.ChangeDropdown(MotionGalleryPages.LayoutField, layout.ToString()));
                Ready(surface.ActivateButton(MotionGalleryPages.Replay));
                var initial = frames.Take(surface);
                for (var index = 0; index < 4; index++)
                {
                    var item = initial.Nodes.Single(row => row.Id == MotionGalleryPages.StaggerItemId(index));
                    Check(string.Equals(item.Text, item.SemanticLabel, StringComparison.OrdinalIgnoreCase) && item.TransitionPhase == (reduced ? null : "entering") &&
                        (reduced ? item.IsRendered : !item.IsRendered && item.TransitionProgress == 0f),
                        $"Stagger starts with shared semantic text and presents in source order. {layout} item {index} used " +
                        $"'{item.Text}'/'{item.SemanticLabel}', {item.TransitionPhase}/{item.TransitionProgress}, {item.IsRendered}.");
                }

                viewer.AdvanceMotion(101);
                var next = frames.Take(surface);
                Check(next.Nodes.Single(row => row.Id == MotionGalleryPages.StaggerItemId(0)).IsRendered &&
                    next.Nodes.Single(row => row.Id == MotionGalleryPages.StaggerItemId(1)).IsRendered &&
                    next.Nodes.Single(row => row.Id == MotionGalleryPages.StaggerItemId(2)).IsRendered == reduced,
                    "Only due stagger items have paint before the next source slot.");
                viewer.AdvanceMotion(700);
                Check(frames.Take(surface).Nodes.All(row => row.TransitionPhase == null), "The Gallery stagger settles.");
            }
        }

        private static UiCapturedNode Text(UiTreeCapture frame) =>
            frame.Nodes.Single(row => row.Id == MotionGalleryPages.TextId);

        private static UiTransitionSample? ObservedMotion(UiCapturedNode row) => MotionValue.GetValue(row) is { } value
            ? (UiTransitionSample)MotionSample.GetValue(value)! : null;

        private static bool PaintMatches(UiCapturedNode row, UiTransitionSample expected) =>
            ObservedMotion(row) is { } sample && Near(sample.Scale, expected.Scale) && Near(sample.OffsetX, expected.OffsetX) &&
            Near(sample.OffsetY, expected.OffsetY) && Near(Opacity(row), expected.Opacity);

        private static bool Near(float? actual, float expected) =>
            actual is { } value && Math.Abs(value - expected) < .0001f;

        private static FakeUiSurface Open(FakeUiService ui, UiSurfaceRequest request) =>
            (FakeUiSurface)Ready(ui.CreateSurface(request));

        private static T Ready<T>(OperationResult<T> result) where T : notnull =>
            result.TryGetValue(out var value) ? value : throw new InvalidOperationException(result.ErrorMessage);

        private static void Check(bool that, string reason)
        {
            if (!that) throw new InvalidOperationException(reason);
        }

        private sealed record GoldenCase(int Snapshots, int Rows, string TreeSha256);

        private sealed class Frames : IDisposable
        {
            private readonly IncrementalHash digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            private readonly string name;
            private readonly UiCaptureViewport viewport;
            private readonly bool? hud;
            private readonly string theme;
            private int snapshots;
            private int rows;

            internal Frames(string name, UiCaptureViewport viewport, bool? hud, string theme)
            {
                this.name = name;
                this.viewport = viewport;
                this.hud = hud;
                this.theme = theme;
            }

            internal UiTreeCapture Take(FakeUiSurface surface)
            {
                var frame = CaptureForFixture(surface, viewport, "Rest", 0f, hud);
                var issues = frame.CheckAccessibility();
                Check(issues.Count == 0, name + " captured inaccessible motion at snapshot " + snapshots + " " +
                    string.Join(", ", issues.Select(issue => issue.Kind + " " + issue.Path)));
                Check(frame.Nodes[0].ThemeId == theme, name + " uses the actual selected theme pack.");
                snapshots++;
                rows += frame.Nodes.Count;
                digest.AppendData(JsonSerializer.SerializeToUtf8Bytes(frame.Nodes.Select(row => new
                {
                    row.Path,
                    row.Id,
                    row.Kind,
                    row.Text,
                    row.SemanticLabel,
                    row.TransitionPhase,
                    row.TransitionProgress,
                    row.IsInert,
                    row.VisibleCharacters,
                    row.IsRendered,
                    x = Math.Round(row.X, 3),
                    y = Math.Round(row.Y, 3),
                    width = Math.Round(row.Width, 3),
                    height = Math.Round(row.Height, 3),
                    textHeight = Math.Round(row.TextHeightPixels, 3),
                    row.ThemeId,
                    row.InkColor,
                    row.FillColor,
                    Opacity = Opacity(row),
                    transform = ObservedMotion(row) is { } sample ? new { sample.Scale, sample.OffsetX, sample.OffsetY, sample.Waiting } : null,
                    row.Clipped,
                    row.UsedFallback,
                    row.Occluded,
                }), Json));
                return frame;
            }

            internal GoldenCase Result() => new GoldenCase(snapshots, rows, Convert.ToHexString(digest.GetHashAndReset()));
            public void Dispose() => digest.Dispose();
        }
    }
}
