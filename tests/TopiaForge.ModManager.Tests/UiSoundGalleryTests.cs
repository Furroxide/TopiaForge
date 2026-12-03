using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.TestSupport;
using TopiaForge.UiGallery;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager.Tests
{
    internal static class UiSoundGalleryTests
    {
        private const string Golden = "tests/fixtures/ui-kit/k4-sound-captures.json";
        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true,
            NewLine = "\n",
        };

        internal static void Run()
        {
            TargetedCueAudience();
            Check(File.ReadAllText(Path.Combine(Program.FindRepoRoot(), Golden)) == CaptureManifest(),
                "The sound Gallery manifest must match every captured accessible tree.");
            Console.WriteLine("K4 sound Gallery passed local and targeted routing, keyed cues, stingers, both caption settings and zero settled Fake allocations.");
        }

        internal static void WriteManifest(string path) =>
            File.WriteAllText(path, CaptureManifest(), new UTF8Encoding(false));

        private static string CaptureManifest()
        {
            var definitions = FixtureDefinitions();
            var cases = new SortedDictionary<string, SoundGolden>(StringComparer.Ordinal);
            foreach (var sample in new[] { false, true })
                foreach (var hud in new[] { false, true })
                    foreach (var (width, height) in new[] { (1920, 1080), (2560, 1440) })
                        foreach (var scale in new[] { 1f, 2f })
                            foreach (var contrast in new[] { false, true })
                                foreach (var reduced in new[] { false, true })
                                    foreach (var guest in new[] { false, true })
                                    {
                                        var id = FormattableString.Invariant(
                                            $"{(sample ? "survival" : "kit")}/{(hud ? "hud" : "paper")}/{width}x{height}/{scale}x/{(contrast ? "contrast" : "normal")}/{(reduced ? "reduced" : "full")}/{(guest ? "guest-local" : "host-local")}");
                                        using var players = new FakePlayerDirectory();
                                        var viewerId = guest ? players.Add(new ParticipantId("sound-guest"), "Sound guest").Id : players.Local!.Id;
                                        var viewer = players.State(viewerId).Ui;
                                        Install(viewer, definitions);
                                        Ready(viewer.ApplyAccessibility(new UiAccessibilityPreferences(contrast, scale, reduced)));
                                        var theme = sample ? SoundGalleryPages.StingerTheme : null;
                                        var viewport = new UiCaptureViewport(width, height);
                                        using var observations = new Observations(id, viewport, hud, theme?.Id ?? UiThemePackParser.Default.Id);
                                        Exercise(viewer, theme, guest, observations);
                                        cases.Add(id, observations.Result());
                                    }

            return JsonSerializer.Serialize(new { schema = 1, caseCount = cases.Count, snapshots = cases.Values.Sum(x => x.Snapshots), cases }, Json) + "\n";
        }

        private static void Exercise(FakeUiService viewer, UiThemeRef? theme, bool guest, Observations observations)
        {
            var preview = new GallerySoundPreview(viewer);
            viewer.CompletePendingThemeRegistrations();
            using var surface = (FakeUiSurface)Ready(viewer.CreateSurface(preview.Request(theme)));
            preview.Follow(surface);
            observations.TakeSurface(surface);
            Check(viewer.PlayedSounds.Count == 0, "The first switcher revision plays nothing.");

            Ready(surface.ActivateButton("sound-alert"));
            observations.TakeSurface(surface);
            observations.CheckChips(viewer);
            Check(viewer.PlayedSounds.Count == 1 && viewer.PlayedSounds[0] is { Category: "alert", Source: "play", Audible: true },
                "The alert's public local entry is recorded while captions are off.");
            viewer.AdvanceMotion(51);
            viewer.PlayerSettings = new FakeUiPlayerSettings(uiVolume: guest ? 0f : 1f, soundCaptions: true);

            Ready(surface.ActivateButton("sound-feedback"));
            observations.TakeSurface(surface);
            observations.CheckChips(viewer, "♪ soft click");
            Check(viewer.PlayedSounds.Count == 2 && viewer.PlayedSounds[1].Audible == !guest,
                "A muted viewer still admits a cue and shows its caption.");
            Ready(surface.ActivateButton("sound-feedback"));
            Check(viewer.PlayedSounds.Count == 2, "An immediate duplicate respects the shared 50 ms window.");
            viewer.AdvanceMotion(51);
            Ready(surface.ActivateButton("sound-feedback"));
            observations.CheckChips(viewer, "♪ soft click ×2");

            Ready(surface.ActivateButton("sound-notification"));
            observations.TakeSurface(surface);
            observations.CheckChips(viewer, "♪ soft click ×2", "♪ horn");
            Check(viewer.PlayedSounds.Count == 4 && viewer.PlayedSounds[3].Category == "notification",
                "The notification button plays the declared wave-start asset.");
            viewer.AdvanceMotion(51);

            Ready(surface.ActivateButton("sound-switch"));
            observations.TakeSurface(surface);
            Check(viewer.PlayedSounds.Count == 5 &&
                viewer.PlayedSounds[4] is { Source: "switcher:sound-cue-switcher", SoundId: "switch.click" },
                "A committed key change plays its cue once, even when motion is reduced.");
            viewer.AdvanceMotion(51);

            Ready(surface.ActivateButton("sound-stinger"));
            observations.TakeSurface(surface);
            observations.TakeStinger(viewer);
            observations.CheckChips(viewer, "♪ soft click ×3", "♪ horn ×2");
            Check(viewer.PlayedSounds.Count == 6 &&
                viewer.PlayedSounds[5] is { Source: "stinger:stinger.wave", SoundId: "wave.start" },
                "The style's admitted sound starts only when the stinger appears.");

            viewer.AdvanceMotion(2_000);
            observations.CheckChips(viewer);
            Ready(surface.ActivateButton("sound-cap"));
            observations.TakeSurface(surface);
            observations.CheckChips(viewer, "♪ soft click +1", "♪ horn", "♪ warning chime");
            Check(viewer.PlayedSounds.Count == 10 && viewer.PlayedSounds[^1] is { SoundId: "caption.tap" } &&
                viewer.PlayedSounds[^1].Audible == !guest,
                "The fourth cue retains the ordinary audible policy without surfacing its label.");
            viewer.AdvanceMotion(51);
            Ready(surface.ActivateButton("sound-feedback"));
            observations.CheckChips(viewer, "♪ soft click ×2 +1", "♪ horn", "♪ warning chime");
            viewer.AdvanceMotion(1_949);
            observations.CheckChips(viewer, "♪ soft click ×2 +1");
            Ready(viewer.Sounds.Play(SoundGalleryPages.CaptionTap));
            observations.CheckChips(viewer, "♪ soft click ×2 +1", "♪ second click");
            viewer.AdvanceMotion(51);
            observations.CheckChips(viewer, "♪ second click");
        }

        private static void TargetedCueAudience()
        {
            using var players = new FakePlayerDirectory();
            var target = players.Add(new ParticipantId("target"), "Target");
            var bystander = players.Add(new ParticipantId("other"), "Bystander");
            var author = players.State(players.Local!.Id).Ui;
            var viewer = players.State(target.Id).Ui;
            var other = players.State(bystander.Id).Ui;
            var definitions = FixtureDefinitions();
            Install(author, definitions);
            Install(viewer, definitions);
            Install(other, definitions);
            viewer.PlayerSettings = new FakeUiPlayerSettings(feedback: 0);
            SetVersion(players.State(target.Id), UiWireCodec.IdentityContractVersion);
            Check(target.Ui.PlaySound(SoundGalleryPages.Feedback).ErrorCode == ModErrorCode.Unavailable &&
                viewer.PlayedSounds.Count == 0, "A v4 Fake guest is refused before playback.");
            SetVersion(players.State(target.Id), UiWireCodec.PolishContractVersion);
            Ready(target.Ui.PlaySound(SoundGalleryPages.Feedback));
            Check(viewer.PlayedSounds.Single() is { Source: "player:target", Audible: false } &&
                author.PlayedSounds.Count == 0 && other.PlayedSounds.Count == 0, "Only the addressed viewer plays using its own settings.");
            var before = viewer.PlayedSounds;
            var bytes = AllocationProbe.Measure("settled Fake sound history", () => _ = viewer.PlayedSounds, 4096, warmups: 64);
            Check(bytes == 0 && ReferenceEquals(before, viewer.PlayedSounds), "Settled sound inspection is allocation-free.");
            players.IsAuthoritative = false;
            Check(target.Ui.PlaySound(SoundGalleryPages.Alert).ErrorCode == ModErrorCode.NotAuthoritative, "Participants cannot play remote cues.");
            players.Remove(target.Id);
            Check(target.Ui.PlaySound(SoundGalleryPages.Alert).ErrorCode == ModErrorCode.NotFound &&
                viewer.PlayedSounds.Count == 1, "A retained departed-player handle cannot replay audio.");
        }

        private static string[] FixtureDefinitions()
        {
            var themeDir = Path.Combine(Program.FindRepoRoot(), "mods", "TopiaForge.UiGallery", "ui", "themes");
            return new[] { "survival.json", "gallery-sounds.json" }.Select(path => File.ReadAllText(Path.Combine(themeDir, path))).ToArray();
        }

        private static void Install(FakeUiService viewer, string[] definitions)
        {
            GalleryDecorationAssets.Install(viewer);
            foreach (var data in definitions) Ready(viewer.AddThemeFixture(data));
            viewer.CompletePendingThemeRegistrations();
        }

        private static T Ready<T>(OperationResult<T> result) where T : notnull =>
            result.TryGetValue(out var value) ? value : throw new InvalidOperationException(result.ErrorMessage);

        private static void Check(bool good, string reason)
        {
            if (!good) throw new InvalidOperationException(reason);
        }

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_UiContractVersion")]
        private static extern void SetVersion(FakePlayerState state, int version);

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "CaptureForFixture")]
        private static extern UiTreeCapture CaptureSurface(FakeUiSurface surface, UiCaptureViewport viewport, string state,
            float scrollOffset, bool? hudScheme);

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "CaptureToasts")]
        private static extern UiTreeCapture CaptureChips(FakeUiService viewer, UiCaptureViewport viewport);

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "CaptureStinger")]
        private static extern UiTreeCapture CaptureStinger(FakeUiService viewer, UiCaptureViewport viewport);

        private sealed record SoundGolden(int Snapshots, int Rows, string TreeSha256);

        private sealed class Observations(string profile, UiCaptureViewport viewport, bool hud, string theme) : IDisposable
        {
            private readonly IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            private int count;
            private int rows;

            internal void TakeSurface(FakeUiSurface surface)
            {
                var tree = CaptureSurface(surface, viewport, "Rest", 0f, hud);
                Check(tree.Nodes.Count > 0 && tree.Nodes[0].ThemeId == theme, "The sound page uses the chosen viewer theme.");
                Add(tree);
            }

            internal void TakeStinger(FakeUiService viewer)
            {
                var tree = CaptureStinger(viewer, viewport);
                Check(tree.Nodes.Any(row => row.Kind == "Stinger" && row.ThemeId == "survival"), "The wave style draws in its owning theme.");
                Add(tree);
            }

            internal void CheckChips(FakeUiService viewer, params string[] expected)
            {
                var tree = CaptureChips(viewer, viewport);
                var labels = tree.Nodes.Where(row => row.Kind == "SoundCaptionLabel").ToArray();
                Check(labels.Select(row => row.SemanticLabel).SequenceEqual(expected) &&
                    labels.All(row => row.ThemeId == UiThemePackParser.Default.Id && !row.Clipped),
                    profile + " renders exactly the accessible cue labels in the fixed kit palette.");
                Add(tree);
            }

            private void Add(UiTreeCapture tree)
            {
                var issues = tree.CheckAccessibility();
                Check(issues.Count == 0, profile + " inaccessible sound frame " + count + " " +
                    string.Join(", ", issues.Select(issue => issue.Kind + " " + issue.Path)));
                count++;
                rows += tree.Nodes.Count;
                hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(tree.Nodes.Select(row => new
                {
                    row.Path,
                    row.Id,
                    row.Kind,
                    row.Text,
                    row.SemanticLabel,
                    row.ThemeId,
                    row.State,
                    row.InkColor,
                    row.FillColor,
                    row.Clipped,
                    row.IsRendered,
                    row.TransitionPhase,
                    x = Math.Round(row.X, 3),
                    y = Math.Round(row.Y, 3),
                    width = Math.Round(row.Width, 3),
                    height = Math.Round(row.Height, 3),
                })));
            }

            internal SoundGolden Result() => new SoundGolden(count, rows, Convert.ToHexString(hash.GetHashAndReset()));
            public void Dispose() => hash.Dispose();
        }
    }
}
