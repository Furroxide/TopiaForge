using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.UiGallery;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiKitCaptureTests
    {
        private const string IdentityGoldenPath = "tests/fixtures/ui-kit/k3-identity-captures.json";
        private const string ParticipantMarkup = "A <b>Scout</b>";
        private const string LongParticipantName = "Morgan of the northern watch with the field recovery and supply team";
        private static readonly ParticipantId[] IdentityParticipants =
        {
            new("gallery-voice-reference-idle"), new("gallery-voice-reference-speaking"),
            new("gallery-voice-reference-muted"), new("gallery-voice-reference-moderated"),
            new("gallery-voice-reference-local"), new("gallery-voice-reference-departed"),
            new("gallery-voice-reference-unlisted"),
        };
        private static readonly UiParticipantStyle[] IdentityParticipantStyles =
            { UiParticipantStyle.Chip, UiParticipantStyle.Row, UiParticipantStyle.Compact };
        private static readonly (int Width, int Height)[] IdentityViewports = { (1920, 1080), (2560, 1440) };
        private static readonly UiSurfaceKind[] IdentityKinds = { UiSurfaceKind.Window, UiSurfaceKind.Hud };

        internal static void WriteIdentityGoldenManifest(string outputPath) =>
            File.WriteAllText(outputPath, CreateIdentityGoldenManifest(), new UTF8Encoding(false));

        internal static void VerifyIdentityGoldenManifest()
        {
            var expected = File.ReadAllText(Path.Combine(Program.FindRepoRoot(), IdentityGoldenPath));
            var actual = CreateIdentityGoldenManifest();
            if (expected == actual) return;
            using var baseline = JsonDocument.Parse(expected);
            using var candidate = JsonDocument.Parse(actual);
            foreach (var section in new[] { "cases", "diagnostics", "reports" })
            {
                var previous = baseline.RootElement.GetProperty(section);
                foreach (var item in candidate.RootElement.GetProperty(section).EnumerateObject())
                    Check(previous.TryGetProperty(item.Name, out var value) && JsonElement.DeepEquals(value, item.Value),
                        "K3 Gallery identity capture changed for " + item.Name + ". Review its paint, state and geometry.");
            }
            Check(false, "K3 Gallery identity package facts or capture coverage changed.");
        }

        private static string CreateIdentityGoldenManifest()
        {
            var assets = new GalleryArtFixtures();
            var cases = new SortedDictionary<string, GoldenCase>(StringComparer.Ordinal);
            var diagnostics = new SortedDictionary<string, GoldenCase>(StringComparer.Ordinal);
            using var sourceLife = new FakeModLifetime();
            var source = new FakeUiService(sourceLife);
            assets.Install(source);
            var kit = UiThemePackParser.Default;
            var sample = ThemeForWire(source, IdentityGalleryPages.SampleTheme)!;
            VerifyIdentityPaletteReport(kit, IdentityGalleryPalette.For(false));
            VerifyIdentityPaletteReport(sample, IdentityGalleryPalette.For(true));
            VerifyIdentityWireAndPrivacy(assets);
            VerifyIdentityFallbackLifecycle(assets);

            foreach (var useSample in new[] { false, true })
                foreach (var kind in IdentityKinds)
                    foreach (var guest in new[] { false, true })
                        foreach (var participants in new[] { false, true })
                        {
                            using var life = new FakeModLifetime();
                            var viewer = new FakeUiService(life);
                            assets.Install(viewer);
                            SeedIdentityRoster(viewer, guest);
                            var palette = useSample ? sample : kit;
                            var request = participants
                                ? IdentityGalleryPages.Participants(kind, useSample, IdentityParticipants)
                                : IdentityGalleryPages.Palette(kind, useSample, IdentityParticipants[0]);
                            using var surface = guest ? OpenIdentityGuest(viewer, source, request) : Make(viewer, request);
                            viewer.CompletePendingThemeRegistrations();

                            foreach (var size in IdentityViewports)
                                foreach (var scale in new[] { 1, 2 })
                                    foreach (var high in new[] { false, true })
                                    {
                                        var viewport = new UiCaptureViewport(size.Width, size.Height);
                                        var offsetScale = IdentityCaptureScale(size.Width, size.Height, scale);
                                        foreach (var reduced in new[] { false, true })
                                        {
                                            Check(viewer.ApplyAccessibility(new UiAccessibilityPreferences(high, scale, reduced)).Succeeded,
                                                "Apply this viewer's identity capture preferences.");
                                            var suffix = IdentityCaseSuffix(kind, size, scale, high, guest, reduced);
                                            var theme = useSample ? sample.Id : "kit";
                                            var capture = surface.Capture(viewport);
                                            if (participants) VerifyParticipantBoard(capture, guest);
                                            else VerifyIdentitySwatches(capture, palette, high, offsetScale);
                                            var caseId = (participants ? "participants/" : "swatches/") + theme + "/" + suffix;
                                            cases.Add(caseId, CaptureCase(caseId, surface, viewport, "Rest", null, offsetScale, GoldenIdentityNode));
                                        }
                                    }
                        }

            CaptureIdentityFallbacks(assets, source, diagnostics);
            CaptureIdentitySwatchesWithoutRoster(assets, kit, sample, diagnostics);
            return JsonSerializer.Serialize(new
            {
                schema = 2,
                source = "FakeUiService headless captured trees",
                fixture = "IdentityGalleryPages",
                transport = "Host-authored UI trees use the real v4 codec and the receiving viewer resolves participant state locally.",
                geometry = "Shared reference layout, estimated text metrics and the admitted package mask metadata.",
                reportSource = "Source-linked IdentityGalleryReport toolkit calls and the shared captured-tree accessibility checks.",
                reportChrome = "Kit Paper and HUD chrome with Kit or Survival comparison data, reference typography and scroll geometry.",
                packageManifestSha256 = assets.ManifestSha256,
                maskBundleSha256 = assets.BundleSha256,
                palettes = new[] { PaletteReport(kit), PaletteReport(sample) },
                cases,
                diagnostics,
                reports = CaptureIdentityReport(),
            }, new JsonSerializerOptions
            {
                WriteIndented = true,
                NewLine = "\n",
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            }) + "\n";
        }

        private static string IdentityCaseSuffix(UiSurfaceKind kind, (int Width, int Height) size, int scale,
            bool high, bool guest, bool reduced) => FormattableString.Invariant(
                $"{(kind == UiSurfaceKind.Hud ? "hud" : "paper")}/{(high ? "high" : "standard")}/{size.Width}x{size.Height}/{scale}/{(guest ? "guest-received" : "host-local")}/{(reduced ? "reduced" : "full")}");

        private static float IdentityCaptureScale(int width, int height, int scale) =>
            (float)Math.Sqrt(width / 1920d * (height / 1080d)) * scale;

        private static void CaptureIdentityFallbacks(GalleryArtFixtures assets, FakeUiService source,
            SortedDictionary<string, GoldenCase> diagnostics)
        {
            foreach (var kind in IdentityKinds)
            {
                using var hostLife = new FakeModLifetime();
                using var guestLife = new FakeModLifetime();
                var host = new FakeUiService(hostLife);
                var guest = new FakeUiService(guestLife);
                assets.Install(host);
                SeedIdentityRoster(host, guest: false);
                SeedIdentityRoster(guest, guest: true);
                var request = IdentityGalleryPages.PaletteFallback(kind, IdentityParticipants[0]);
                Check(host.CreateSurface(request).ErrorCode == ModErrorCode.InvalidArgument,
                    "An unknown identity is refused before first admission.");
                Check(host.Themes.UseTheme(IdentityGalleryPages.SampleTheme).Succeeded,
                    "Admit the palette-change example with Survival's declared palette.");
                using var retained = Make(host, request);
                host.CompletePendingThemeRegistrations();
                var admitted = retained.Content!;
                var expected = ThemeForWire(source, IdentityGalleryPages.SampleTheme)!;
                using var missingPalette = OpenIdentityGuest(guest, source, request, expected);
                foreach (var size in IdentityViewports)
                    foreach (var scale in new[] { 1, 2 })
                        foreach (var high in new[] { false, true })
                            foreach (var reduced in new[] { false, true })
                            {
                                var viewport = new UiCaptureViewport(size.Width, size.Height);
                                var prefs = new UiAccessibilityPreferences(high, scale, reduced);
                                var offsetScale = IdentityCaptureScale(size.Width, size.Height, scale);
                                Check(host.ApplyAccessibility(prefs).Succeeded && guest.ApplyAccessibility(prefs).Succeeded,
                                    "Apply accessibility for both palette fallback viewers.");
                                var suffix = IdentityCaseSuffix(kind, size, scale, high, false, reduced);
                                var remoteSuffix = IdentityCaseSuffix(kind, size, scale, high, true, reduced);
                                var ready = retained.Capture(viewport);
                                Check(Row(ready, IdentityGalleryPages.FallbackSwatchId) is { IdentityNumber: 1, IdentityPattern: "grid", UsedFallback: false },
                                    "The initial palette-change swatch shows its admitted number and pattern.");
                                Record("ready/" + suffix, retained);
                                Check(host.Themes.UseTheme(FoundationPages.SurvivalTheme).Succeeded,
                                    "Selecting the original Survival theme leaves the already-admitted reference alive.");
                                host.CompletePendingThemeRegistrations();
                                retained.SetBody(IdentityGalleryPages.FallbackChanged);
                                Check(ReferenceEquals(retained.Content, admitted) && retained.IsVisible && retained.SetContent(admitted).Succeeded,
                                    "The fallback retains the same tree even when its identity is absent from the replacement palette.");
                                VerifyMissing(retained.Capture(viewport));
                                VerifyMissing(missingPalette.Capture(viewport));
                                Record("palette-changed/" + suffix, retained);
                                Record("package-missing/" + remoteSuffix, missingPalette);
                                Check(host.Themes.UseTheme(IdentityGalleryPages.SampleTheme).Succeeded, "Restore the Survival identity palette.");
                                host.CompletePendingThemeRegistrations();
                                retained.SetBody(IdentityGalleryPages.FallbackStart);

                                void Record(string name, FakeUiSurface surface) =>
                                    diagnostics.Add(name, CaptureCase(name, surface, viewport, "Rest", null, offsetScale, GoldenIdentityNode));
                            }
            }

            static void VerifyMissing(UiTreeCapture capture)
            {
                var id = IdentityGalleryPages.FallbackSwatchId;
                Check(Row(capture, id) is { Identity: "mist", IdentityNumber: null, IdentityPattern: null, UsedFallback: true } &&
                    Child(capture, id, "IdentityNumber").Text == "?" &&
                    Child(capture, id, "IdentitySwatch").FillColor == UiIdentityPresentation.UnknownColor.ToString(),
                    "The retained reference uses the neutral swatch and question-mark number.");
            }
        }

        private static FakeUiSurface OpenIdentityGuest(FakeUiService viewer, FakeUiService source, UiSurfaceRequest request,
            UiThemeDescriptor? effectiveTheme = null)
        {
            var theme = effectiveTheme ?? (request.Theme == null ? null : ThemeForWire(source, request.Theme));
            var (bytes, envelope) = WriteIdentityFixture(source, request, theme);
            var reader = new WorldWireReader();
            reader.Reset(bytes);
            var content = UiWireCodec.ReadWithEnvelope(reader, (_, _) => { }, IdentityEpoch, out var received);
            UiWireCodec.End(reader);
            Check(content != null && received != null && received.OwnerPackageId == envelope.OwnerPackageId && received.ThemeId == envelope.ThemeId,
                "Decode the same v4 fixture and bind its declared palette.");
            var incoming = new UiSurfaceRequest(request.Id, request.Title, request.Body, request.Kind, request.Width, request.Height, content);
            if (request.Kind == UiSurfaceKind.Hud)
                incoming = incoming.WithHudAnchor(request.HudAnchor).WithHudVisibility(request.HudVisibility);
            return Make(CreateReceivedSurface(viewer, incoming, received!));
        }

        private const string IdentityEpoch = "gallery-identity-epoch";

        private static (byte[] Bytes, UiWireEnvelope Envelope) WriteIdentityFixture(FakeUiService source,
            UiSurfaceRequest request, UiThemeDescriptor? theme = null)
        {
            var content = UiImageProjection.Rewrite(request.Content, image =>
            {
                var art = ThemeForWire(source, new UiThemeRef(image.Image.PackId))!;
                var declared = UiImageProjection.Find(art, image.Image.ImageId)!;
                var size = UiImageProjection.ResolveFrame(image, declared);
                return image.WithWireMetadata(size.Width, size.Height, art.Digest.Span);
            })!;
            Check(UiWireCodec.RequiredContractVersion(content) == UiWireCodec.IdentityContractVersion,
                "The identity Gallery requests exercise contract v4.");
            var zero = new byte[32];
            var envelope = new UiWireEnvelope("io.github.furroxide.topiaforge.uigallery", zero, 1, theme?.Id,
                theme == null ? zero : theme.Digest.Span);
            var writer = new WorldWireWriter();
            UiWireCodec.Write(writer, content, IdentityEpoch, envelope);
            return (writer.Segment.ToArray(), envelope);
        }

        private static void SeedIdentityRoster(FakeUiService viewer, bool guest, bool mutedGuest = false)
        {
            var local = guest ? (mutedGuest ? 3 : 0) : 4;
            var names = new[] { ParticipantMarkup, LongParticipantName, "Taylor", "Jamie", "Casey", "Riley" };
            for (var index = 0; index < names.Length; index++)
                viewer.SetParticipant(IdentityParticipants[index], names[index], isLocal: index == local, isHost: index == 4);
            viewer.SetHeard(IdentityParticipants[1], !guest);
            viewer.SetMutedByYou(IdentityParticipants[2], true);
            viewer.SetMutedByHost(IdentityParticipants[3], true);
            viewer.SetVoiceOff(!guest);
            viewer.RemoveParticipant(IdentityParticipants[5]);
        }

        private static void VerifyIdentityWireAndPrivacy(GalleryArtFixtures assets)
        {
            using var authorLife = new FakeModLifetime();
            using var viewerLife = new FakeModLifetime();
            using var ownLife = new FakeModLifetime();
            var author = new FakeUiService(authorLife);
            var bystander = new FakeUiService(viewerLife);
            var mutedGuest = new FakeUiService(ownLife);
            assets.Install(author);
            SeedIdentityRoster(author, guest: false);
            SeedIdentityRoster(bystander, guest: true);
            SeedIdentityRoster(mutedGuest, guest: true, mutedGuest: true);
            var request = IdentityGalleryPages.Participants(UiSurfaceKind.Window, false, IdentityParticipants);
            using var host = Make(author, request);
            using var remote = OpenIdentityGuest(bystander, author, request);
            using var own = OpenIdentityGuest(mutedGuest, author, request);
            var row = IdentityGalleryPages.ParticipantIdFor(UiParticipantStyle.Row, 3);
            Check(Row(host.Capture(Viewport), row).State == "MutedByHost" &&
                Row(remote.Capture(Viewport), row).State == "Idle" &&
                Row(own.Capture(Viewport), row).State == "MutedByHost",
                "Only the host and the muted viewer resolve host mute from the exact same tree.");
            var speaking = IdentityGalleryPages.ParticipantIdFor(UiParticipantStyle.Row, 1);
            Check(Row(host.Capture(Viewport), speaking).State == "Talking" &&
                Row(remote.Capture(Viewport), speaking).State == "Idle",
                "The same decoded participant stays quiet for a viewer who does not hear the speaker.");
            var before = WriteIdentityFixture(author, request).Bytes;
            author.SetHeard(IdentityParticipants[1], false);
            author.SetMutedByHost(IdentityParticipants[3], false);
            author.SetVoiceOff(false);
            Check(Row(host.Capture(Viewport), speaking).State == "Idle",
                "A local playback change updates the publisher's existing participant readout.");
            Check(before.AsSpan().SequenceEqual(WriteIdentityFixture(author, request).Bytes),
                "Changing the publisher's local voice facts cannot change the transmitted UI tree.");

            var same = remote.Content!;
            for (var index = 0; index < 256; index++) _ = remote.SetContent(same);
            var allocation = GC.GetAllocatedBytesForCurrentThread();
            var succeeded = true;
            for (var index = 0; index < 4096; index++) succeeded &= remote.SetContent(same).Succeeded;
            Check(succeeded && GC.GetAllocatedBytesForCurrentThread() == allocation,
                "The unchanged receiving participant page allocates zero bytes while reapplying its tree.");
        }

        private static void VerifyIdentityFallbackLifecycle(GalleryArtFixtures assets)
        {
            foreach (var kind in IdentityKinds)
            {
                using var context = new FakeModContext();
                assets.Install(context.Ui);
                SeedIdentityRoster(context.Ui, guest: false);
                var preferences = new UiAccessibilityPreferences(uiScale: 1.25f);
                Check(context.Ui.Themes.UseTheme(FoundationPages.SurvivalTheme).Succeeded &&
                    context.Ui.ApplyAccessibility(preferences).Succeeded, "Set the Gallery owner's prior preferences.");
                using var demo = GalleryIdentityFallback.Open(context, kind, IdentityParticipants[0],
                    new UiAccessibilityPreferences(highContrast: true, uiScale: 2f)) ??
                    throw new InvalidOperationException("Expected the Gallery fallback preview.");
                context.Ui.CompletePendingThemeRegistrations();
                var surface = context.Ui.Surfaces.Single();
                var content = surface.Content;
                Check(demo.IsVisible && surface.Request.Kind == kind && surface.Request.Theme == null &&
                    context.Ui.Themes.SelectedTheme?.Id == IdentityGalleryPages.SampleTheme.Id &&
                    surface.Body == IdentityGalleryPages.FallbackStart,
                    "The real F8 controller opens one inheriting preview with the Survival palette.");
                Check(demo.SwitchOnce() && !demo.SwitchOnce() &&
                    context.Ui.Themes.SelectedTheme?.Id == FoundationPages.SurvivalTheme.Id &&
                    surface.Body == IdentityGalleryPages.FallbackChanged,
                    "The real F8 controller changes the palette once on its live preview.");
                context.Ui.CompletePendingThemeRegistrations();
                Check(ReferenceEquals(content, surface.Content) &&
                    Child(surface.Capture(Viewport), IdentityGalleryPages.FallbackSwatchId, "IdentityNumber").Text == "?",
                    "The F8 palette change keeps its admitted tree and displays the neutral identity.");
                demo.Dispose();
                demo.Dispose();
                Check(context.Ui.Surfaces.Count == 0 && context.Ui.Accessibility.UiScale == preferences.UiScale &&
                    !context.Ui.Accessibility.HighContrast &&
                    context.Ui.Themes.SelectedTheme?.Id == FoundationPages.SurvivalTheme.Id,
                    "Closing the F8 palette demo restores the previous Gallery scope and accessibility.");
            }
        }
    }
}
