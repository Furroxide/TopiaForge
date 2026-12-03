using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.UiGallery;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiWorldMarkerGalleryTests
    {
        private const string SurvivalPath = "ui/themes/survival-identities.json";
        private static readonly JsonSerializerOptions CaptureJson = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true,
            NewLine = "\n",
        };

        internal static void WriteGoldenManifest(string path) => File.WriteAllText(path, CreateGoldenManifest());

        private static void VerifyGoldenManifest()
        {
            var expected = File.ReadAllText(Path.Combine(Program.FindRepoRoot(), GoldenPath));
            var actual = CreateGoldenManifest();
            if (expected == actual) return;
            using var baseline = JsonDocument.Parse(expected);
            using var candidate = JsonDocument.Parse(actual);
            var previous = baseline.RootElement.GetProperty("cases");
            foreach (var view in candidate.RootElement.GetProperty("cases").EnumerateObject())
                Check(previous.TryGetProperty(view.Name, out var expectedView) && JsonElement.DeepEquals(expectedView, view.Value),
                    "Inspect the changed world marker projection or Guide tree before recording " + view.Name + ".");
            Check(false, "World marker capture metadata or matrix coverage changed.");
        }

        private static string CreateGoldenManifest()
        {
            var source = Path.Combine(Program.FindRepoRoot(), "mods", "TopiaForge.UiGallery");
            var manifest = File.ReadAllBytes(Path.Combine(source, "topiaforge.mod.json"));
            var packBytes = File.ReadAllBytes(Path.Combine(source, SurvivalPath));
            var packText = File.ReadAllText(Path.Combine(source, SurvivalPath));
            var sample = UiThemePackParser.Parse(packBytes).Value!;
            var catalogue = UiThemeCatalogueParser.ParseManifest(manifest).Value!;
            Check(catalogue.Themes.Any(entry => entry.Id == WorldMarkerGalleryPages.Theme(true)!.Id && entry.Definition == SurvivalPath),
                "Headless markers use the Gallery's declared Survival identity pack.");
            var kit = UiThemePackParser.Default;
            var cases = new SortedDictionary<string, GoldenCase>(StringComparer.Ordinal);
            foreach (var survival in new[] { false, true })
                foreach (var guest in new[] { false, true })
                    foreach (var (width, height) in new[] { (1920, 1080), (2560, 1440) })
                        foreach (var scale in new[] { 1f, 2f })
                            foreach (var high in new[] { false, true })
                                foreach (var reduced in new[] { false, true })
                                {
                                    using var context = new FakeModContext();
                                    Fixtures(context);
                                    GalleryDecorationAssets.Install(context.Ui);
                                    Check(context.Ui.AddThemeFixture(packText).Succeeded, "Register the exact Gallery sample theme.");
                                    var viewport = new UiCaptureViewport(width, height);
                                    var frame = guest ? new UiCaptureCamera(Origin + new Vec3(.25f, .15f, .4f), 2, -1) :
                                        new UiCaptureCamera(Origin, 0, 0);
                                    var mode = new UiAccessibilityPreferences(high, scale, reduced);
                                    var descriptor = survival ? sample : kit;
                                    var name = FormattableString.Invariant($"{(survival ? "survival" : "kit")}/hud/{(high ? "high" : "standard")}/{width}x{height}/{scale}/{(guest ? "remote-guest-local" : "host-local")}/{(reduced ? "reduced" : "full")}");
                                    foreach (var page in Enum.GetValues<WorldMarkerGalleryPage>())
                                    {
                                        context.Ui.SetLineOfSight(page == WorldMarkerGalleryPage.Walls ? static (_, _) => true : null);
                                        using var preview = GalleryWorldMarkers.Open(context, page, survival, mode);
                                        Check(preview?.IsShowing == true, "Open the authored Gallery marker setup " + page + " at " + name + ".");
                                        context.Ui.CompletePendingThemeRegistrations();
                                        var guide = context.Ui.Surfaces.Single();
                                        var original = Record(page.ToString().ToLowerInvariant(), descriptor, guide);
                                        CheckBoard(page, original, survival);
                                        if (page != WorldMarkerGalleryPage.Palette) continue;
                                        Check(preview!.SwitchOnce() && !preview.SwitchOnce() && preview.IsShowing,
                                            "The Gallery switches the retained marker palette exactly once.");
                                        context.Ui.CompletePendingThemeRegistrations();
                                        var fallback = Record("palette-fallback", survival ? kit : sample, guide).Single();
                                        Check(fallback is { Visible: true, IdentityNumber: null } && fallback.Identity == original[0].Identity &&
                                            fallback.X == original[0].X && fallback.Y == original[0].Y,
                                            "The authored identity disappears from the palette while the same marker stays put.");
                                    }

                                    Check(context.Ui.Themes.UseTheme(WorldMarkerGalleryPages.Theme(survival)).Succeeded &&
                                        context.Ui.ApplyAccessibility(mode).Succeeded, "Select the independent avatar viewer profile.");
                                    context.Ui.CompletePendingThemeRegistrations();
                                    AvatarChecks(context.Ui, guest, id => Record(id, descriptor, null));

                                    IReadOnlyList<UiCapturedMarker> Record(string id, UiThemeDescriptor paint, FakeUiSurface? guide)
                                    {
                                        var observations = context.Ui.CaptureMarkers(frame, viewport);
                                        foreach (var marker in observations)
                                            CheckMarker(marker, width, height, scale, paint, high);
                                        var tree = guide?.Capture(viewport);
                                        if (tree != null)
                                            Check(tree.CheckAccessibility().Count == 0 &&
                                                tree.Nodes.Any(node => node.Id == "world-marker-instructions" && node.IsRendered && !string.IsNullOrEmpty(node.Text)),
                                                "The native Gallery guide fixture has a visible and accessible instruction in " + name + " " + id + ".");

                                        var nodes = tree?.Nodes.Select(node => new
                                        {
                                            node.Id,
                                            node.Kind,
                                            node.Text,
                                            node.InkColor,
                                            node.FillColor,
                                            node.IsRendered,
                                            X = Round(node.X),
                                            Y = Round(node.Y),
                                            Width = Round(node.Width),
                                            Height = Round(node.Height),
                                        });
                                        var digest = Hash(JsonSerializer.SerializeToUtf8Bytes(new
                                        {
                                            Guide = nodes,
                                            MarkerPaint = MarkerPaint(paint, high),
                                            Authored = context.Ui.Markers.Select(marker => new
                                            {
                                                marker.Request.Label,
                                                marker.Request.Glyph,
                                                marker.Request.Tone,
                                                marker.Request.ThroughWalls,
                                            }),
                                            Markers = observations.Select(marker => new
                                            {
                                                marker.Label,
                                                marker.Visible,
                                                marker.HiddenReason,
                                                marker.OnEdge,
                                                Arrow = Round(marker.ArrowDegrees),
                                                Opacity = Round(marker.Opacity),
                                                marker.DistanceText,
                                                marker.GlyphOnly,
                                                X = Round(marker.X),
                                                Y = Round(marker.Y),
                                                marker.Identity,
                                                marker.IdentityNumber,
                                            }),
                                        }, CaptureJson));
                                        cases.Add(name + "/" + id, new GoldenCase(digest, observations.Count, observations.Count(marker => marker.Visible)));
                                        return observations;
                                    }
                                }

            Check(cases.Count == 512, "Markers capture eight states across both palettes, contrasts, resolutions, scales, viewers and motion profiles.");
            foreach (var pair in cases.Where(pair => pair.Key.Contains("/full/", StringComparison.Ordinal)))
                Check(pair.Value == cases[pair.Key.Replace("/full/", "/reduced/", StringComparison.Ordinal)],
                    "Settled world marker observations match across motion profiles.");
            foreach (var pair in cases.Where(pair => pair.Key.EndsWith("/survey", StringComparison.Ordinal) &&
                pair.Key.Contains("/host-local/", StringComparison.Ordinal)))
                Check(pair.Value.Sha256 != cases[pair.Key.Replace("/host-local/", "/remote-guest-local/", StringComparison.Ordinal)].Sha256,
                    "Independent host and guest cameras produce distinct survey geometry.");
            return JsonSerializer.Serialize(new
            {
                schema = 1,
                source = "WorldMarkerGalleryPages and FakeUiService captured observations",
                viewer = "Gallery runs locally on each viewer with independent camera and occlusion inputs.",
                theme = "Markers always use the viewer's HUD scheme.",
                packageManifestSha256 = Hash(manifest),
                kitDescriptorSha256 = Hash(kit.Digest.Span, alreadyHash: true),
                sampleDefinitionSha256 = Hash(packBytes),
                sampleDescriptorSha256 = Hash(sample.Digest.Span, alreadyHash: true),
                cases,
            }, CaptureJson) + "\n";
        }

        private static string Hash(ReadOnlySpan<byte> bytes, bool alreadyHash = false) =>
            Convert.ToHexString(alreadyHash ? bytes : SHA256.HashData(bytes));

        private static double Round(float value) => Math.Round(value, 3, MidpointRounding.AwayFromZero);

        private sealed record GoldenCase(string Sha256, int MarkerCount, int VisibleCount);
    }
}
