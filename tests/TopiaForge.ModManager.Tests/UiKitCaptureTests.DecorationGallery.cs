using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiKitCaptureTests
    {
        private const string DecorationGalleryManifest = "tests/fixtures/ui-kit/k4-decoration-captures.json";

        internal static void WriteDecorationGalleryManifest(string outputPath) =>
            File.WriteAllText(outputPath, CaptureDecorationGallery());

        private static void VerifyDecorationGalleryManifest()
        {
            var expected = File.ReadAllText(Path.Combine(Program.FindRepoRoot(), DecorationGalleryManifest)).Replace("\r\n", "\n");
            Check(expected == CaptureDecorationGallery(), "The actual decoration Gallery composition matches its headless manifest.");
        }

        private static string CaptureDecorationGallery()
        {
            var profiles = new SortedDictionary<string, string>(StringComparer.Ordinal);
            var packPath = Path.Combine(Program.FindRepoRoot(), "mods/TopiaForge.UiGallery/ui/themes");
            var acceptance = new AcceptanceGalleryPackage();
            foreach (var theme in new[] { DecorationGalleryPages.Stock, FoundationPages.SurvivalTheme })
            {
                var definition = File.ReadAllText(Path.Combine(packPath, theme.Id + ".json"));
                using var hostLifetime = new FakeModLifetime();
                using var guestLifetime = new FakeModLifetime();
                var host = new FakeUiService(hostLifetime);
                var guest = new FakeUiService(guestLifetime);
                Install(host);
                Install(guest);

                OperationResult<IUiSurface>? rejected = null;
                var authored = DecorationGalleryPages.CreateWindow(theme, () =>
                    rejected = host.CreateSurface(DecorationGalleryPages.LowContrastHud()));
                var pairedPalette = theme == DecorationGalleryPages.Stock ? acceptance.DecorationDescriptor : acceptance.SurvivalDescriptor;
                VerifyDecorationFixtureAdmission(definition, authored, pairedPalette);
                using var local = Make(host, authored);
                var palette = ThemeForWire(host, theme)!;
                Check(palette.MinimumWireVersion == 5, "The actual art pack requires K4 wire support.");
                var (content, envelope) = ReceiveArt(authored.Content!, palette);
                var targeted = new UiSurfaceRequest("remote-27", authored.Title, authored.Body, authored.Kind,
                    authored.Width, authored.Height, content);
                using var remote = Make(CreateReceivedSurface(guest, targeted, envelope));

                foreach (var (width, height) in new[] { (1920, 1080), (2560, 1440) })
                    foreach (var scale in new[] { 1f, 2f })
                        foreach (var contrast in new[] { false, true })
                            foreach (var reduced in new[] { false, true })
                            {
                                var preferences = new UiAccessibilityPreferences(contrast, scale, reduced);
                                Check(host.ApplyAccessibility(preferences).Succeeded && guest.ApplyAccessibility(preferences).Succeeded,
                                    "Apply independent host and guest capture settings.");
                                var viewport = new UiCaptureViewport(width, height);
                                foreach (var hudScheme in new[] { false, true })
                                    foreach (var (surface, viewer) in new[] { (local, "host"), (remote, "guest") })
                                    {
                                        var key = FormattableString.Invariant(
                                            $"{theme.Id}/{(hudScheme ? "hud" : "paper")}/{width}x{height}/{scale}x/{(contrast ? "contrast" : "normal")}/{(reduced ? "reduced" : "full")}/{viewer}");
                                        var tree = CaptureForFixture(surface, viewport, "Rest", 0, hudScheme);
                                        var issues = tree.CheckAccessibility();
                                        Check(issues.Count == 0, key + ": " + string.Join(", ", issues.Select(issue => issue.Kind + " " + issue.Path)));
                                        Check(tree.Nodes[0].ThemeId == theme.Id && !tree.Nodes[0].UsedFallback,
                                            key + ": the exact admitted pack supplies the active palette.");
                                        foreach (var (node, mode) in DecorationRows)
                                        {
                                            var row = Row(tree, node);
                                            Check(row.IsRendered && !row.Clipped && row.DecorationMode == (contrast ? null : mode), key + ": " + node);
                                            if (contrast && node is "decoration-box-frame" or "decoration-box-band" or "decoration-box-background")
                                            {
                                                var physicalScale = height / 1080f * scale;
                                                Check(Nearly(row.Height, 24f * physicalScale) && Nearly(row.BorderWidthPixels!.Value, 3f * physicalScale),
                                                    key + ": strong Box borders preserve the measured extent.");
                                            }
                                        }

                                        var tilt = Row(tree, "decoration-badge-tilt").TiltDegrees;
                                        Check(tilt == (contrast ? null : -8f), key + ": badge tilt follows viewer contrast.");
                                        var projected = tree.Nodes.Select(row => new
                                        {
                                            row.Path,
                                            row.Id,
                                            row.Kind,
                                            row.SemanticLabel,
                                            row.Text,
                                            row.ThemeId,
                                            row.InkColor,
                                            row.FillColor,
                                            row.DecorationMode,
                                            row.DecorationImageId,
                                            row.TiltDegrees,
                                            row.BorderWidthPixels,
                                            row.IsRendered,
                                            row.Clipped,
                                            x = Math.Round(row.X, 3),
                                            y = Math.Round(row.Y, 3),
                                            width = Math.Round(row.Width, 3),
                                            height = Math.Round(row.Height, 3),
                                        });
                                        profiles.Add(key, Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(projected))));
                                    }
                            }

                var activation = local.ActivateButton("decoration-reject");
                Check(activation.Succeeded &&
                    rejected is { ErrorCode: ModErrorCode.InvalidArgument } failure &&
                    failure.ErrorMessage.Contains("plain and decorated fill", StringComparison.Ordinal),
                    $"Gallery contrast button ({theme.Id}) should reject the HUD: activation {activation.ErrorCode} {activation.ErrorMessage}, HUD {rejected?.ErrorCode} {rejected?.ErrorMessage}.");

                void Install(FakeUiService ui)
                {
                    GalleryDecorationAssets.Install(ui);
                    Check(ui.AddThemeFixture(definition).Succeeded, "Read the actual Gallery theme data.");
                    if (theme != DecorationGalleryPages.Stock)
                        Check(ui.AddThemeFixture(File.ReadAllText(Path.Combine(packPath, "decoration-preview.json"))).Succeeded,
                            "The kit palette is available for the contrast rejection.");
                    var preload = ui.Themes.PreloadAsync(theme);
                    ui.CompletePendingThemeRegistrations();
                    Check(preload.GetAwaiter().GetResult().Succeeded, "Preload the actual decorated Gallery pack.");
                }
            }

            return JsonSerializer.Serialize(new { schema = 1, caseCount = profiles.Count, profiles },
                new JsonSerializerOptions { WriteIndented = true, NewLine = "\n" }) + "\n";
        }

        private static void VerifyDecorationFixtureAdmission(string definition, UiSurfaceRequest authored, UiThemeDescriptor descriptor)
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(definition);
            Check(UiGalleryCaptureFixture.Match(UiGalleryCaptureFixture.Owner, false, null, authored, descriptor)?.Id ==
                DecorationGalleryPages.SurfaceId &&
                UiGalleryCaptureFixture.Match(UiGalleryCaptureFixture.RemoteFixtureOwner, false, null, authored, descriptor)?.Id ==
                DecorationGalleryPages.SurfaceId, "F8 and the F7 host admit only the exact authored decoration fixture.");

            var (content, _) = ReceiveArt(authored.Content!, descriptor);
            var remote = new UiSurfaceRequest("remote-27", authored.Title, authored.Body, authored.Kind,
                authored.Width, authored.Height, content);
            var envelope = new UiWireEnvelope(UiGalleryCaptureFixture.RemoteFixtureOwner, new byte[32], 1,
                descriptor.Id, descriptor.Digest.Span);
            var foreign = new UiWireEnvelope(UiGalleryCaptureFixture.Owner, new byte[32], 1,
                descriptor.Id, descriptor.Digest.Span);
            var wrongHash = new UiWireEnvelope(UiGalleryCaptureFixture.RemoteFixtureOwner, new byte[32], 1,
                descriptor.Id, SHA256.HashData(bytes));
            var reshaped = new UiSurfaceRequest(remote.Id, remote.Title, remote.Body, remote.Kind, remote.Width + 1f, remote.Height, content);
            Check(UiGalleryCaptureFixture.Match(UiPresentationTheme.ReceiverOwner, true, envelope, remote, descriptor)?.Id ==
                DecorationGalleryPages.SurfaceId &&
                UiGalleryCaptureFixture.Match(UiPresentationTheme.ReceiverOwner, true, foreign, remote, descriptor) == null &&
                UiGalleryCaptureFixture.Match(UiPresentationTheme.ReceiverOwner, true, wrongHash, remote, descriptor) == null &&
                UiGalleryCaptureFixture.Match(UiPresentationTheme.ReceiverOwner, true, envelope, reshaped, descriptor) == null,
                "A guest decoration capture needs the exact shape, admitted resource digest and authenticated producer.");
        }

        private static readonly (string Id, string Mode)[] DecorationRows =
        {
            ("decoration-card-band", "band"), ("decoration-card-frame", "frame"), ("decoration-card-background", "background"),
            ("decoration-box-frame", "frame"), ("decoration-box-band", "band"), ("decoration-box-background", "background"),
            ("decoration-badge-frame", "frame"), ("decoration-badge-tilt", "frame"),
        };
    }
}
