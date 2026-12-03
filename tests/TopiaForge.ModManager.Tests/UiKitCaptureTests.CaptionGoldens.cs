using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;
using TopiaForge.Mods.Testing;
using TopiaForge.Mods.UnityUi;
using TopiaForge.UiGallery;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiKitCaptureTests
    {
        private const string CaptionGoldenPath = "tests/fixtures/ui-kit/k3-caption-captures.json";
        private static readonly Vec3 CaptionEye = new Vec3(0, 1.6f, 0);
        private static readonly UiCaptureCamera CaptionCameraForward = new UiCaptureCamera(CaptionEye, 0, 0);
        private static readonly UiCaptureCamera CaptionCameraLeft = new UiCaptureCamera(CaptionEye, -70, 0);
        private static readonly UiCaptureCamera CaptionCameraRight = new UiCaptureCamera(CaptionEye, 70, 0);
        private static readonly UiCaptureCamera CaptionCameraTurned = new UiCaptureCamera(CaptionEye, 180, 0);

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_FillOpacity")]
        private static extern float? CaptionFillOpacity(UiCapturedNode node);

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "CaptureCaptionTree")]
        private static extern UiTreeCapture CaptureCaptionTree(FakeUiService viewer, UiCaptureViewport viewport);

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "ConfigureCaptionViewer")]
        private static extern void ConfigureCaptionViewer(FakeUiService viewer, UiCaptureCamera? camera, bool captions,
            bool bubbles, bool large, bool speakerNames);

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "BeginThinkingCaption")]
        private static extern IDisposable? BeginFakeGalleryThinking(FakeUiService viewer, UiCaptionRequest request, object key);

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_UiContractVersion")]
        private static extern void SetCaptionPeerVersion(FakePlayerState state, int version);

        internal static void WriteCaptionGoldenManifest(string outputPath) =>
            File.WriteAllText(outputPath, CreateCaptionGoldenManifest(), new UTF8Encoding(false));

        internal static void VerifyCaptionGoldenManifest()
        {
            VerifyCaptionViewerPrivacyAndRate();
            var expected = File.ReadAllText(Path.Combine(Program.FindRepoRoot(), CaptionGoldenPath));
            var actual = CreateCaptionGoldenManifest();
            if (expected == actual) return;

            using var baseline = JsonDocument.Parse(expected);
            using var candidate = JsonDocument.Parse(actual);
            var previous = baseline.RootElement.GetProperty("cases");
            foreach (var item in candidate.RootElement.GetProperty("cases").EnumerateObject())
                Check(previous.TryGetProperty(item.Name, out var value) && JsonElement.DeepEquals(value, item.Value),
                    "K3 Gallery caption capture changed for " + item.Name + ". Check text, geometry and palette.");
            Check(false, "K3 Gallery caption coverage changed.");
        }

        private static string CreateCaptionGoldenManifest()
        {
            var root = Program.FindRepoRoot();
            var survival = File.ReadAllText(Path.Combine(root, GalleryPath, "ui", "themes", "survival-identities.json"));
            var cases = new SortedDictionary<string, GoldenCase>(StringComparer.Ordinal);
            foreach (var useSample in new[] { false, true })
                foreach (var hudShell in new[] { false, true })
                    foreach (var (width, height) in new[] { (1920, 1080), (2560, 1440) })
                        foreach (var scale in new[] { 1, 2 })
                            foreach (var contrast in new[] { false, true })
                                foreach (var reduced in new[] { false, true })
                                    foreach (var guest in new[] { false, true })
                                    {
                                        var name = string.Create(CultureInfo.InvariantCulture,
                                            $"{(useSample ? "survival" : "kit")}/{(hudShell ? "hud" : "paper")}/{width}x{height}/{scale}x/" +
                                            $"{(contrast ? "contrast" : "normal")}/{(reduced ? "reduced" : "full")}/{(guest ? "guest-local" : "host-local")}");
                                        var viewport = new UiCaptureViewport(width, height);
                                        var pixels = UiHudViewport.ScreenScale(width, height) * scale;
                                        var preferences = new UiAccessibilityPreferences(contrast, scale, reduced);
                                        using var context = new FakeModContext();
                                        using var players = new FakePlayerDirectory { IsAuthoritative = !guest };
                                        using var playerDirectory = context.Extensions.Register<IPlayerDirectory>(players).Value!;
                                        GalleryDecorationAssets.Install(context.Ui);
                                        Check(context.Ui.AddThemeFixture(survival).Succeeded, "The real Gallery Survival identity palette validates.");
                                        context.Scenes.Load("Caption Gallery");
                                        context.LocalPlayer.Snapshot = new PlayerSnapshot(CaptionEye, new Ray(CaptionEye, new Vec3(0, 0, 1)));
                                        var source = context.Entities.Create("Caption fixture prop", new Vec3(0, 0, 6));
                                        context.Physics.RaycastHit = new PhysicsHit(source, source.Position, new Vec3(0, 0, -1), 6f);
                                        using var presentation = GalleryPresentation.Open(context, PresentationPage.Captions,
                                            useSample ? IdentityGalleryPages.SampleTheme : null, preferences, new FakeGalleryCaptionPreview(context.Ui));
                                        Check(presentation != null, name + " opens the real caption launcher.");
                                        var launcher = context.Ui.Surfaces.Single(surface => surface.Id == CaptionGalleryPages.Id);
                                        var frames = new List<UiTreeCapture>
                {
                    CaptureForFixture(launcher, viewport, "Rest", 0f, hudShell),
                };
                                        foreach (var example in Enum.GetValues<CaptionExample>())
                                            Check(frames[0].Nodes.Any(node => node.Id == CaptionGalleryPages.ButtonId(example) && node.IsRendered),
                                                name + " keeps the " + example + " action visible.");
                                        CaptureCaptionExamples(context, viewport, launcher, source, useSample, hudShell, pixels, height, reduced, frames);
                                        cases.Add(name, CaptionGoldenCase(name, frames));
                                    }

            return JsonSerializer.Serialize(new { schema = 1, cases },
                new JsonSerializerOptions(CaptureJson) { WriteIndented = true, NewLine = "\n" }) + "\n";
        }

        private static void CaptureCaptionExamples(FakeModContext context, UiCaptureViewport viewport, FakeUiSurface launcher,
            FakeEntity source, bool useSample, bool hudShell, float pixels, int height, bool reduced,
            List<UiTreeCapture> frames)
        {
            var ui = context.Ui;
            UiTreeCapture Take()
            {
                var frame = CaptureCaptionTree(ui, viewport);
                frames.Add(frame);
                return frame;
            }

            void Press(CaptionExample example) =>
                Check(launcher.ActivateButton(CaptionGalleryPages.ButtonId(example)).Succeeded, "The caption action is usable.");

            void Step(double seconds) => context.AdvanceFrame(TimeSpan.FromSeconds(seconds));
            var kit = UiThemePackParser.Default;
            var kitSurface = kit.SelectScheme(hud: true, ui.Accessibility.HighContrast).GetPair(UiPaintRole.Surface).Fill;

            CaptureAutomaticCaptionExamples(ui, Press, Take, Step, reduced);

            Press(CaptionExample.Speech);
            var speech = Take();
            var band = CaptionPart(speech, "CaptionBand");
            var text = CaptionPart(speech, "CaptionText");
            var swatch = CaptionPart(speech, "CaptionIdentitySwatch");
            var identity = CaptionPart(speech, "CaptionIdentityNumber");
            Check(band.FillColor == kitSurface.ToString() && CaptionFillOpacity(band) == 1f && band.ThemeId == kit.Id &&
                CaptionPart(speech, "CaptionSpeaker").Text == "Survey robot:" && text.Text == "The relay is back online." &&
                speech.Nodes.Where(node => node.Kind == "CaptionTagText").Select(node => node.Text).SequenceEqual(new[] { "radio", "survey" }) &&
                swatch.Identity == (useSample ? "pine" : "sky") && identity.Identity == swatch.Identity &&
                identity.Text == swatch.IdentityNumber?.ToString(CultureInfo.InvariantCulture),
                "Caption surfaces stay on opaque kit HUD paint and preserve the authored identity number, speaker and tags.");
            Check(band.Width <= 360f * pixels + .002f && Math.Abs(band.Y + band.Height - (.88f * height - 16f * pixels)) < .002f,
                "The band gives the reserved subtitle area its scaled gap and limits line width.");

            using (var lowerHud = Make(ui, new UiSurfaceRequest("caption-reservation-probe", "Route watch", "",
                UiSurfaceKind.Hud, 240f, 112f, new UiText("On route", UiTextStyle.Label)).WithHudAnchor(UiHudAnchor.Bottom)
                .WithHudVisibility(UiHudVisibility.Always)))
            {
                var hud = lowerHud.Capture(viewport);
                frames.Add(hud);
                var root = hud.Nodes[0];
                Check(root.Y + root.Height <= band.Y - 8f * pixels + .002f,
                    "A bottom HUD reserves the full caption band and the gap.");
            }
            Step(5.1);

            Press(CaptionExample.Sound);
            var sound = Take();
            Check(CaptionPart(sound, "CaptionText").Text == "[warning bell rings]" &&
                sound.Nodes.All(node => node.Kind != "CaptionSpeaker"), "Sound uses bracketed words without a speaker.");
            Step(5.1);

            Press(CaptionExample.Queue);
            var pair = Take();
            var shown = pair.Nodes.Where(node => node.Kind == "CaptionBand").ToArray();
            Check(shown.Length == 2 && shown[0].Y < shown[1].Y &&
                pair.Nodes.Where(node => node.Kind == "CaptionText").Select(node => node.Text)
                    .SequenceEqual(new[] { "The lower path is clear.", "I have the spare battery." }),
                "The caption band reads top to bottom with the newest of two speakers at the bottom.");
            Step(1);
            Check(Take().Nodes.Count(node => node.Kind == "CaptionBand") == 2, "Queued captions respect the minimum time.");
            Step(3.1);
            var waiting = Take();
            Check(waiting.Nodes.Where(node => node.Kind == "CaptionText").Select(node => node.Text)
                    .SequenceEqual(new[] { "Leave it beside the lift.", "On my way." }),
                "Queued captions keep their authored order after both current readings finish.");
            Step(6);

            Press(CaptionExample.LongLine);
            var pages = new List<string>();
            for (var page = 0; page < 32; page++)
            {
                var frame = Take();
                var lines = frame.Nodes.Where(node => node.Kind == "CaptionText").ToArray();
                if (lines.Length == 0) break;
                Check(lines.Length <= 2 && lines.All(line => !line.Clipped),
                    "Every long caption page contains at most two fully readable lines.");
                pages.AddRange(lines.Select(line => line.Text));
                Step(CaptionPart(frame, "CaptionBand").RemainingSeconds!.Value + .01);
            }
            Check(pages.Count > 2 && string.Join(" ", pages) == CaptionGalleryPages.LongLine,
                "The long authored line retains every word across pages without truncation.");

            ConfigureCaptionViewer(ui, CaptionCameraForward, captions: true, bubbles: true, large: false, speakerNames: true);
            Press(CaptionExample.Anchored);
            frames.Add(CaptureForFixture(launcher, viewport, "Rest", 0f, hudShell));
            var anchored = Take();
            var anchor = CaptionPart(anchored, "CaptionBubble");
            Check(anchor.Y + anchor.Height <= CaptionPart(anchored, "CaptionBand").Y &&
                anchored.Nodes.Count(node => node.Kind == "CaptionDirection") == 0 && CaptionFillOpacity(anchor) == 1f,
                "The visible bubble stays above the band and the source head, without an off-screen cue.");
            var standardHeight = anchored.Nodes.First(node => node.Kind == "CaptionText").TextHeightPixels;

            foreach (var (camera, direction) in new[]
            {
                (CaptionCameraRight, "Left"), (CaptionCameraLeft, "Right"), (CaptionCameraTurned, "Behind"),
            })
            {
                ConfigureCaptionViewer(ui, camera, captions: true, bubbles: true, large: false, speakerNames: true);
                var offscreen = Take();
                Check(offscreen.Nodes.All(node => node.Kind != "CaptionBubble") &&
                    CaptionPart(offscreen, "CaptionDirection").SemanticLabel == direction,
                    "The readable direction cue follows the actual viewer projection and offscreen speakers have no bubble.");
            }

            ConfigureCaptionViewer(ui, CaptionCameraForward, captions: true, bubbles: true, large: false, speakerNames: true);
            ui.SetLineOfSight(static (_, _) => true);
            var occluded = Take();
            Check(occluded.Nodes.All(node => node.Kind != "CaptionBubble") &&
                occluded.Nodes.Any(node => node.Kind == "CaptionBand"), "An injected solid wall hides only the bubble.");
            ui.SetLineOfSight(null);
            source.Position = new Vec3(0, 0, 18);
            var receding = Take();
            var faded = CaptionPart(receding, "CaptionBubble");
            Check((reduced ? CaptionFillOpacity(faded) == 1f : CaptionFillOpacity(faded) is > .45f and < .55f) &&
                Math.Abs(faded.Width - anchor.Width) < .002f && Math.Abs(faded.Height - anchor.Height) < .002f,
                "The world bubble fades only by opacity, and reduced motion snaps that transition.");
            source.Position = new Vec3(0, 0, 21);
            Check(Take().Nodes.All(node => node.Kind != "CaptionBubble"), "Bubbles are hidden beyond the audible range.");
            source.Position = new Vec3(0, 0, 6);

            ConfigureCaptionViewer(ui, CaptionCameraForward, captions: false, bubbles: true, large: true, speakerNames: false);
            var bubblesOnly = Take();
            Check(bubblesOnly.Nodes.All(node => node.Kind is not ("CaptionBand" or "CaptionSpeaker" or "CaptionIdentitySwatch" or "CaptionIdentityNumber")) &&
                bubblesOnly.Nodes.Any(node => node.Kind == "CaptionBubble") &&
                bubblesOnly.Nodes.First(node => node.Kind == "CaptionText").TextHeightPixels > standardHeight,
                "The viewer can hide names and the band while keeping the larger, readable world bubble.");
            ConfigureCaptionViewer(ui, CaptionCameraForward, captions: true, bubbles: false, large: true, speakerNames: true);
            var large = Take();
            Check(large.Nodes.All(node => node.Kind != "CaptionBubble") &&
                large.Nodes.First(node => node.Kind == "CaptionText").TextHeightPixels > standardHeight,
                "Large caption text stays readable in the band without requiring a bubble.");

            ConfigureCaptionViewer(ui, CaptionCameraForward, captions: true, bubbles: true, large: false, speakerNames: true);
            const string nextLine = "Meet at the lift.";
            Check(((IUiService)ui).Captions.Show(new UiCaptionRequest(nextLine).WithSource(source)).Succeeded,
                "A second caption can come from the same world source.");
            var sameSource = Take();
            var bubbles = sameSource.Nodes.Where(node => node.Kind == "CaptionBubble").ToArray();
            Check(sameSource.Nodes.Count(node => node.Kind == "CaptionBand") == 2 &&
                bubbles.Length == 1 && bubbles[0].SemanticLabel == nextLine,
                "Only the newest world bubble is shown for a single live source.");
            source.Destroy();
            Check(Take().Nodes.All(node => node.Kind is not ("CaptionBubble" or "CaptionDirection")),
                "Despawn releases the source projection while the words remain readable in the band.");

            Step(13);
            Check(Take().Nodes.Count == 0, "The staged anchored lines retire after their reading time.");
            Check(((IUiService)ui).Captions.Show(new UiCaptionRequest("Temporary scene caption").WithMinimumDuration(15)).Succeeded,
                "The present scene accepts its own provisional caption.");
            context.Scenes.Load("Caption Gallery next");
            Check(Take().Nodes.Count == 0, "Scene changes never replay the prior scene's captions.");
            CapturePrivateVoiceReservation(context, viewport, frames, pixels, height);
        }

        private static UiCapturedNode CaptionPart(UiTreeCapture frame, string kind) => frame.Nodes.Single(node => node.Kind == kind);

        private static GoldenCase CaptionGoldenCase(string name, List<UiTreeCapture> frames)
        {
            using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var groups = 0;
            for (var index = 0; index < frames.Count; index++)
            {
                var frame = frames[index];
                var issues = frame.CheckAccessibility();
                Check(issues.Count == 0, name + " snapshot " + index + " has " +
                    string.Join(", ", issues.Select(issue => issue.Kind + " at " + issue.Path)));
                groups += frame.Nodes.Count(node => node.IsRendered);
                digest.AppendData(JsonSerializer.SerializeToUtf8Bytes(frame.Nodes.Select(node => new
                {
                    facts = GoldenNode(node),
                    node.State,
                    node.StateText,
                    node.Identity,
                    node.IdentityNumber,
                    node.IdentityPattern,
                    FillOpacity = CaptionFillOpacity(node),
                    RemainingSeconds = node.RemainingSeconds is double remaining ? Math.Round(remaining, 4) : (double?)null,
                    node.Fraction,
                }), CaptureJson));
            }

            return new GoldenCase(frames.Count, groups, Convert.ToHexString(digest.GetHashAndReset()));
        }
    }
}
