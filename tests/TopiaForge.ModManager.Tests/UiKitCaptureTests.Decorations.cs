using System;
using System.Linq;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiKitCaptureTests
    {
        private const string DecorationBundle = "ui/art/decorations.bundle";
        private const string DecorationBundleDigest = "e6734a35e8d86cb844c579a3780cc25b2306dd312e362a09faed6f97b09c8eb5";
        private static readonly UiThemeRef DecorationTheme = new UiThemeRef("decoration-proof");
        private static readonly UiThemeRef PlainDecorationTheme = new UiThemeRef("decoration-plain");
        private static readonly UiStyleRef Dotted = new UiStyleRef("card.dotted");
        private static readonly UiStyleRef TiltedCard = new UiStyleRef("card.tilted");
        private static readonly UiStyleRef TiltedBadge = new UiStyleRef("badge.tilted");
        private static readonly UiStyleRef PlainBadge = new UiStyleRef("badge.plain");

        internal static void RunDecorationCaptureTests()
        {
            FrameFixturesUseObservedSliceBorders();
            CapturesReadyDecorationForBothViewers();
            RetainedTreesReportTypedDecorationFailures();
            DecoratedFillKeepsARequiredOpaqueTextBackplate();
            TiltedPaintCannotCoverAProtectedLabel();
            VerifyDecorationGalleryManifest();
            Console.WriteLine("Fake decoration capture passed viewer palettes, scales, geometry, diagnostics and unchanged reapplication.");
        }

        private static void CapturesReadyDecorationForBothViewers()
        {
            var captures = 0;
            foreach (var kind in new[] { UiSurfaceKind.Window, UiSurfaceKind.Hud })
            {
                using var hostLifetime = new FakeModLifetime();
                using var guestLifetime = new FakeModLifetime();
                var host = new FakeUiService(hostLifetime);
                var guest = new FakeUiService(guestLifetime);
                InstallDecorationFixtures(host);
                InstallDecorationFixtures(guest);
                var content = DecorationCaptureContent();
                var request = DecorationRequest("decorations", content, kind).WithTheme(DecorationTheme);
                using var local = Make(host, request);
                var palette = ThemeForWire(host, DecorationTheme)!;
                Check(palette.MinimumWireVersion == 5, "The decorated palette is authenticated as version five data.");
                var (receivedContent, envelope) = ReceiveArt(content, palette);
                using var remote = Make(CreateReceivedSurface(guest, DecorationRequest("decorations", receivedContent, kind), envelope));

                Check(local.Capture(Viewport).Nodes.All(node => node.DecorationMode == null && node.TiltDegrees == null) &&
                    remote.Capture(Viewport).Nodes.All(node => node.DecorationImageId == null && node.TiltDegrees == null),
                    "A pending pack supplies no artwork or tilt to either viewer.");
                host.CompletePendingThemeRegistrations();
                guest.CompletePendingThemeRegistrations();

                foreach (var (viewport, screenScale) in new[] { (Viewport, 1f), (new UiCaptureViewport(2560, 1440), 4f / 3f) })
                    foreach (var scale in new[] { 1f, 2f })
                        foreach (var reduced in new[] { false, true })
                            foreach (var high in new[] { false, true })
                            {
                                var preferences = new UiAccessibilityPreferences(highContrast: high, uiScale: scale, reducedMotion: reduced);
                                Check(host.ApplyAccessibility(preferences).Succeeded && guest.ApplyAccessibility(preferences).Succeeded,
                                    "Apply independent viewer settings.");
                                foreach (var capture in new[] { local.Capture(viewport), remote.Capture(viewport) })
                                {
                                    CheckAppliedDecorations(capture, scale * screenScale, high,
                                        $"{kind} scale {scale} high {high} reduced {reduced}");
                                    captures++;
                                }
                            }

                var unchanged = true;
                for (var index = 0; index < 512; index++) unchanged &= local.SetContent(content).Succeeded;
                var before = GC.GetAllocatedBytesForCurrentThread();
                for (var index = 0; index < 4_096; index++) unchanged &= local.SetContent(content).Succeeded;
                Check(unchanged && GC.GetAllocatedBytesForCurrentThread() == before,
                    "A settled decorated Fake surface can reapply the exact composition without allocating.");
            }
            Console.WriteLine($"{captures} Fake decoration captures and 0 B across each 4,096-call settled reapplication.");
        }

        private static void CheckAppliedDecorations(UiTreeCapture tree, float physicalScale, bool high, string fixture)
        {
            var issues = tree.CheckAccessibility();
            Check(issues.Count == 0, fixture + ": " + string.Join(", ", issues.Select(issue => issue.Kind + " " + issue.Path)));
            Check(tree.Nodes[0].ThemeId == DecorationTheme.Id && !tree.Nodes[0].UsedFallback,
                "The viewer uses the authenticated decoration theme.");
            var band = Row(tree, "banded-card");
            var bandText = Row(tree, "band-text");
            var dots = Row(tree, "dotted-card");
            var frame = Row(tree, "framed-card");
            var framedBadge = Row(tree, "framed-badge");
            var box = Row(tree, "dotted-box");
            var tilted = Row(tree, "tilted-badge");
            var plain = Row(tree, "plain-badge");
            var tiltedLabel = Child(tree, "tilted-badge", "BadgeLabel");
            var plainLabel = Child(tree, "plain-badge", "BadgeLabel");
            Check(box.IsRendered && Nearly(box.Width, 96f * physicalScale) && Nearly(box.Height, 34f * physicalScale) &&
                box.Decorative && box.SemanticLabel.Length == 0,
                $"{fixture}: the decorative box retains its measured dimensions, got {box.Width} × {box.Height} at {physicalScale}.");
            Check(tiltedLabel.IsRendered && !tiltedLabel.Clipped && tiltedLabel.SemanticLabel == "Stored" &&
                tiltedLabel.TiltDegrees == null && tiltedLabel.DecorationImageId == null &&
                Nearly(tiltedLabel.TextHeightPixels, plainLabel.TextHeightPixels),
                "A tilted badge keeps the fully accessible label and its role height.");

            if (high)
            {
                Check(tree.Nodes.All(row => row.DecorationMode == null && row.DecorationImageId == null && row.TiltDegrees == null) &&
                    Nearly(bandText.Y - band.Y, 8f * physicalScale) &&
                    Nearly(tilted.Width, plain.Width) && Nearly(tilted.Height, plain.Height) &&
                    Nearly(Child(tree, "tilted-badge", "BadgeBoundary").BorderWidthPixels!.Value, 3f * physicalScale) &&
                    Nearly(frame.BorderWidthPixels!.Value, 3f * physicalScale) &&
                    Nearly(Child(tree, "framed-badge", "BadgeBoundary").BorderWidthPixels!.Value, 3f * physicalScale),
                    "High contrast removes visual art, band inset and tilt and restores strong plain Card and Badge frames.");
                return;
            }

            Check(band is { DecorationMode: "band", DecorationImageId: "band.diagonal", IsRendered: true } &&
                Nearly(bandText.Y - band.Y, 18.5f * physicalScale) &&
                dots is { DecorationMode: "background", DecorationImageId: "background.dots", IsRendered: true } &&
                box is { DecorationMode: "background", DecorationImageId: "background.dots" } &&
                Row(tree, "dotted-text").ContrastRatio >= 4.5f,
                "Ready cards and boxes expose the applied art and keep text outside the measured band.");
            Check(frame is { DecorationMode: "frame", DecorationImageId: "frame.panel", BorderWidthPixels: 0, IsRendered: true } &&
                framedBadge is { DecorationMode: "frame", DecorationImageId: "frame.panel", BorderWidthPixels: 0, IsRendered: true } &&
                !tree.Nodes.Any(node => node.Path == framedBadge.Path + "/edge") &&
                Row(tree, "frame-text").ContrastRatio >= 4.5f && Child(tree, "framed-badge", "BadgeLabel").SemanticLabel == "Seal",
                "The observed sprite borders replace both plain frame strokes and preserve their semantic text.");
            Check(tilted is { TiltDegrees: 12f, IsRendered: true } &&
                tilted.Width > plain.Width && tilted.Height > plain.Height &&
                CenterY(tiltedLabel) - CenterY(tilted) > CenterY(plainLabel) - CenterY(plain) + physicalScale,
                "A positive tilt rotates the badge and its right-hand label clockwise around the arranged center.");
        }

        private static void RetainedTreesReportTypedDecorationFailures()
        {
            using var life = new FakeModLifetime();
            var ui = new FakeUiService(life);
            InstallDecorationFixtures(ui);
            Check(ui.Themes.UseTheme(PlainDecorationTheme).Succeeded, "Select the plain version of the named styles.");
            ui.CompletePendingThemeRegistrations();
            var activated = 0;
            var input = new UiCard(new UiButton("action", "Open", () => activated++), style: TiltedCard, id: "with-input");
            var unsafeInk = new UiCard(new UiText("Low signal", tone: UiTone.Danger, id: "weak-ink"),
                style: Dotted, id: "ink-card");
            using var inputSurface = Make(ui, DecorationRequest("input-reflow", input));
            using var inkSurface = Make(ui, DecorationRequest("ink-reflow", unsafeInk, UiSurfaceKind.Hud));
            Check(inputSurface.Capture(Viewport).CheckAccessibility().Count == 0 &&
                inkSurface.Capture(Viewport).CheckAccessibility().Count == 0,
                "Both compositions are readable and valid under their current plain styles.");
            Check(ui.Themes.UseTheme(DecorationTheme).Succeeded, "Resolve the same named styles to the decoration theme.");
            ui.CompletePendingThemeRegistrations();

            foreach (var high in new[] { false, true })
            {
                Check(ui.ApplyAccessibility(new UiAccessibilityPreferences(highContrast: high)).Succeeded,
                    "View the retained layout at the selected contrast setting.");
                var invalidTilt = ui.CreateSurface(DecorationRequest("new-input", input).WithTheme(DecorationTheme));
                var invalidInk = ui.CreateSurface(DecorationRequest("new-ink", unsafeInk, UiSurfaceKind.Hud).WithTheme(DecorationTheme));
                Check(invalidTilt.ErrorCode == ModErrorCode.InvalidArgument &&
                    invalidTilt.ErrorMessage.Contains("presentation-only", StringComparison.Ordinal) &&
                    invalidInk.ErrorCode == ModErrorCode.InvalidArgument &&
                    invalidInk.ErrorMessage.Contains("plain and decorated fill", StringComparison.Ordinal),
                    $"New invalid compositions are refused before becoming live. Got {invalidTilt.ErrorMessage} | {invalidInk.ErrorMessage}");
                CheckLayoutIssue(inputSurface.Capture(Viewport), UiAccessibilityIssueKind.TiltedControl, "/0/0", "action");
                CheckLayoutIssue(inkSurface.Capture(Viewport), UiAccessibilityIssueKind.DecorationContrast, "/0/0", "weak-ink");
                Check(!inputSurface.ActivateButton("action").Succeeded && activated == 0,
                    "The retained diagnostic leaves no interactive descendant callable.");

                var still = new UiText("Ready", id: "retained");
                using var target = Make(ui, DecorationRequest("update-guard", still));
                using var hudTarget = Make(ui, new UiSurfaceRequest("hud-update-guard", "Guard", "", UiSurfaceKind.Hud, 420, 160, still)
                    .WithHudAnchor(UiHudAnchor.TopRight).WithHudVisibility(UiHudVisibility.Always));
                Check(target.SetContent(input).ErrorCode == ModErrorCode.InvalidArgument &&
                    hudTarget.SetContent(unsafeInk).ErrorCode == ModErrorCode.InvalidArgument &&
                    ReferenceEquals(target.Content, still) && ReferenceEquals(hudTarget.Content, still) &&
                    Row(target.Capture(Viewport), "retained").IsRendered,
                    "Both measured failures preserve the previously admitted Fake content.");
            }

            Check(ui.Themes.UseTheme(PlainDecorationTheme).Succeeded, "Restore the original theme.");
            ui.CompletePendingThemeRegistrations();
            Check(inputSurface.Capture(Viewport).CheckAccessibility().Count == 0 &&
                inkSurface.Capture(Viewport).CheckAccessibility().Count == 0 && inputSurface.ActivateButton("action").Succeeded && activated == 1,
                "Returning to the plain theme restores the retained presentation and controls.");
        }

        private static void DecoratedFillKeepsARequiredOpaqueTextBackplate()
        {
            using var life = new FakeModLifetime();
            var ui = new FakeUiService(life);
            InstallDecorationFixtures(ui);
            var content = new UiCard(new UiStack(new UiNode[]
            {
                new UiPositioned(new UiBox(160, 42), 8, 8),
                new UiPositioned(new UiText("Low signal", tone: UiTone.Danger, id: "on-box"), 20, 15)
            }, width: 200, height: 60), style: Dotted);
            using var surface = Make(ui, DecorationRequest("decorated-overlay", content, UiSurfaceKind.Hud).WithTheme(DecorationTheme));
            ui.CompletePendingThemeRegistrations();
            var capture = surface.Capture(Viewport);
            var label = Row(capture, "on-box");
            var plate = capture.Nodes.SingleOrDefault(node => node.Path == label.Path + "/backplate");
            Check(plate is { IsRendered: true, Decorative: true } && plate.FillColor == label.FillColor &&
                label.ContrastRatio >= 4.5f && capture.CheckAccessibility().Count == 0,
                "The opaque backplate provides the actual plain fill underneath protected text on decorated art.");
        }

        private static void TiltedPaintCannotCoverAProtectedLabel()
        {
            using var life = new FakeModLifetime();
            var ui = new FakeUiService(life);
            InstallDecorationFixtures(ui);
            Check(ui.ApplyAccessibility(new UiAccessibilityPreferences(highContrast: true)).Succeeded,
                "Start with no effective tilt.");
            var stack = new UiStack(new UiNode[]
            {
                new UiPositioned(new UiText("Ready", id: "protected-label"), 18, 54, width: 80, height: 24),
                new UiPositioned(new UiBadge("Tilt", style: TiltedBadge, id: "nearby-badge"), 100, 50, width: 70, height: 44)
            }, width: 230, height: 115);
            using var surface = Make(ui, DecorationRequest("nearby", stack).WithTheme(DecorationTheme));
            ui.CompletePendingThemeRegistrations();
            var untilted = surface.Capture(Viewport);
            Check(Row(untilted, "nearby-badge").X - Row(untilted, "protected-label").X >= 81.9f &&
                untilted.CheckAccessibility().Count == 0, "Untilting makes the arranged neighboring groups fit.");
            Check(ui.ApplyAccessibility(UiAccessibilityPreferences.Default).Succeeded, "Restore the actual tilt.");
            Check(ui.CreateSurface(DecorationRequest("crowded", stack).WithTheme(DecorationTheme)).ErrorCode == ModErrorCode.InvalidArgument,
                "The measured rotated silhouette cannot cover a protected label during admission.");
            var issue = surface.Capture(Viewport).CheckAccessibility().Single();
            Check(issue.Kind == UiAccessibilityIssueKind.OccludedContent && issue.Path == "/0/1/0",
                "The retained layout names the later painter that intersects protected content.");
        }

        private static void CheckLayoutIssue(UiTreeCapture tree, UiAccessibilityIssueKind kind, string path, string unavailableId)
        {
            var issue = tree.CheckAccessibility().Single();
            Check(issue.Kind == kind && issue.Path == path && tree.Nodes.All(node => node.Id != unavailableId) &&
                tree.Nodes.Any(node => node.Kind == "LayoutFallback" && node.IsRendered && node.ContrastRatio >= 4.5f),
                $"Expected {kind} at {path} and a readable fallback. Got {issue.Kind} at {issue.Path}.");
        }

        private static UiNode DecorationCaptureContent() => new UiColumn(
            new UiCard(new UiText("Supply check", id: "band-text"), style: new UiStyleRef("card.banded"),
                padding: new UiInsets(UiSpace.Sm), id: "banded-card"),
            new UiCard(new UiText("Open lanes", id: "dotted-text"), style: Dotted, id: "dotted-card"),
            new UiCard(new UiText("Check complete", id: "frame-text"), style: new UiStyleRef("card.framed"),
                padding: new UiInsets(UiSpace.Sm), id: "framed-card"),
            new UiStack(new UiNode[]
            {
                new UiPositioned(new UiBadge("Stored", presentation: UiBadgeStyle.Outlined, icon: UiGlyph.Info,
                    style: TiltedBadge, id: "tilted-badge"), 24, 18),
                new UiPositioned(new UiBadge("Stored", presentation: UiBadgeStyle.Outlined, icon: UiGlyph.Info,
                    style: PlainBadge, id: "plain-badge"), 188, 18),
                new UiPositioned(new UiBox(96, 34, style: new UiStyleRef("box.dotted"), id: "dotted-box"), 24, 64),
                new UiPositioned(new UiBadge("Seal", presentation: UiBadgeStyle.Outlined, style: new UiStyleRef("badge.framed"),
                    id: "framed-badge"), 188, 64),
            }, width: 350, height: 114));

        private static UiSurfaceRequest DecorationRequest(string id, UiNode content, UiSurfaceKind kind = UiSurfaceKind.Window)
        {
            var request = new UiSurfaceRequest(id, "Decoration preview", "", kind, 640, 420, content);
            return kind == UiSurfaceKind.Hud ? request.WithHudVisibility(UiHudVisibility.Always) : request;
        }

        private static void InstallDecorationFixtures(FakeUiService ui)
        {
            // Dimensions, mask format and content digest are from the sealed deterministic atlas receipt.
            // The three sprites share one 64 × 64 Alpha8 texture. Only the panel has slice borders.
            ui.AddAssetFixture(new FakeUiAssetMetadata(DecorationBundle, "band-diagonal", DecorationBundleDigest, 24, 12, 4096, isMask: true));
            ui.AddAssetFixture(new FakeUiAssetMetadata(DecorationBundle, "dots", DecorationBundleDigest, 16, 16, 4096, isMask: true));
            ui.AddAssetFixture(PanelFixture(4, 4, 4, 4));
            Check(ui.AddThemeFixture("""
                {"schema":1,"id":"decoration-proof",
                 "images":[
                  {"id":"band.diagonal","bundlePath":"ui/art/decorations.bundle","assetName":"band-diagonal",
                   "licensePath":"LICENSES/ui-decorations-cc0.txt","pixelWidth":24,"pixelHeight":12,"isMask":true},
                  {"id":"background.dots","bundlePath":"ui/art/decorations.bundle","assetName":"dots",
                   "licensePath":"LICENSES/ui-decorations-cc0.txt","pixelWidth":16,"pixelHeight":16,"isMask":true},
                  {"id":"frame.panel","bundlePath":"ui/art/decorations.bundle","assetName":"panel",
                   "licensePath":"LICENSES/ui-decorations-cc0.txt","pixelWidth":24,"pixelHeight":24,"isMask":true,
                   "slice":{"left":4,"top":4,"right":4,"bottom":4}}],
                 "styles":[
                  {"id":"card.framed","target":"card","radius":"small","decoration":{"mode":"frame","image":"frame.panel"}},
                  {"id":"badge.framed","target":"badge","radius":"small","decoration":{"mode":"frame","image":"frame.panel"}},
                  {"id":"card.banded","target":"card","radius":"small","decoration":{"mode":"band","image":"band.diagonal",
                   "edge":"top","thickness":10.5,"tone":"warning"}},
                  {"id":"card.dotted","target":"card","radius":"small",
                   "decoration":{"mode":"background","image":"background.dots"}},
                  {"id":"box.dotted","target":"box","radius":"small",
                   "decoration":{"mode":"background","image":"background.dots"}},
                  {"id":"card.tilted","target":"card","radius":"small","tilt":12},
                  {"id":"badge.tilted","target":"badge","radius":"small","border":"none","tilt":12},
                  {"id":"badge.plain","target":"badge","radius":"small","border":"none"}]}
                """).Succeeded, "Declare the checked atlas and its decoration styles.");
            Check(ui.AddThemeFixture("""
                {"schema":1,"id":"decoration-plain","styles":[
                 {"id":"card.dotted","target":"card","radius":"small"},
                 {"id":"card.tilted","target":"card","radius":"small"}]}
                """).Succeeded, "Declare the corresponding plain styles.");
        }

        private static void FrameFixturesUseObservedSliceBorders()
        {
            const string framedJson = """
                {"schema":1,"id":"receipt-check","images":[
                 {"id":"frame.panel","bundlePath":"ui/art/decorations.bundle","assetName":"panel",
                  "licensePath":"LICENSES/ui-decorations-cc0.txt","pixelWidth":24,"pixelHeight":24,"isMask":true,
                  "slice":{"left":4,"top":4,"right":4,"bottom":4}}],
                 "styles":[{"id":"frame","target":"card","radius":"small","decoration":{"mode":"frame","image":"frame.panel"}}]}
                """;
            using var earlyLifetime = new FakeModLifetime();
            using var lateLifetime = new FakeModLifetime();
            using var omittedLifetime = new FakeModLifetime();
            var early = new FakeUiService(earlyLifetime);
            var late = new FakeUiService(lateLifetime);
            var omitted = new FakeUiService(omittedLifetime);
            early.AddAssetFixture(PanelFixture(4, 4, 4, 5));
            var disagreement = early.AddThemeFixture(framedJson);
            Check(disagreement.ErrorCode == ModErrorCode.InvalidArgument && disagreement.ErrorMessage.Contains("receipt", StringComparison.Ordinal),
                "A changed fourth receipt border is refused even when the asset was declared first.");
            Check(late.AddThemeFixture(framedJson).Succeeded, "A declaration waits for its observed sprite metadata.");
            RejectAsset(() => late.AddAssetFixture(PanelFixture(4, 4, 4, 5)), "A changed fourth border is also refused after theme declaration.");
            late.AddAssetFixture(PanelFixture(4, 4, 4, 4));
            var descriptor = ThemeForWire(late, new UiThemeRef("receipt-check"));
            Check(descriptor?.Images.Single(image => image.Id == "frame.panel").Slice is { Left: 4, Top: 4, Right: 4, Bottom: 4 },
                "The exact sealed sprite receipt authenticates all four observed borders.");

            omitted.AddAssetFixture(new FakeUiAssetMetadata(DecorationBundle, "panel", DecorationBundleDigest, 24, 24, 4096, isMask: true));
            Check(omitted.AddThemeFixture(framedJson).ErrorCode == ModErrorCode.InvalidArgument,
                "An unsliced legacy fixture cannot infer borders from the theme declaration.");
            RejectAsset(() => PanelFixture(-1, 0, 0, 0), "A negative border is invalid.");
            RejectAsset(() => PanelFixture(12, 0, 12, 0), "The horizontal pair must leave a positive interior.");
            RejectAsset(() => PanelFixture(0, 12, 0, 12), "The vertical pair must leave a positive interior.");
            RejectAsset(() => PanelFixture(int.MaxValue, 0, int.MaxValue, 0), "Large opposing borders cannot wrap in validation.");

            const string legacyJson = """
                {"schema":1,"id":"legacy-receipt","images":[{"id":"panel","bundlePath":"ui/art/decorations.bundle",
                 "assetName":"panel","licensePath":"LICENSES/ui-decorations-cc0.txt","pixelWidth":24,"pixelHeight":24,"isMask":true}]}
                """;
            using var zeroLifetime = new FakeModLifetime();
            var zero = new FakeUiService(zeroLifetime);
            zero.AddAssetFixture(PanelFixture(0, 0, 0, 0));
            Check(omitted.AddThemeFixture(legacyJson).Succeeded && zero.AddThemeFixture(legacyJson).Succeeded,
                "The old constructor and four explicit zero borders both admit an unsliced package.");
            var legacyTheme = new UiThemeRef("legacy-receipt");
            var oldValue = ThemeForWire(omitted, legacyTheme);
            var newValue = ThemeForWire(zero, legacyTheme);
            Check(oldValue != null && newValue != null && oldValue.Digest.Span.SequenceEqual(newValue.Digest.Span) &&
                Convert.ToHexString(oldValue.Digest.Span) == "CC78BFD2E4A7F37F2538BA1ED2311F2635182000D0296844B4D97C7879DD2E5E",
                "The original receipt constructor preserves the canonical unsliced descriptor digest.");
            Console.WriteLine("Fake sprite receipts passed the sealed four borders, changed bottom-border checks and the exact legacy digest.");
        }

        private static FakeUiAssetMetadata PanelFixture(int left, int top, int right, int bottom) =>
            new FakeUiAssetMetadata(DecorationBundle, "panel", DecorationBundleDigest, 24, 24, 4096,
                sliceLeft: left, sliceTop: top, sliceRight: right, sliceBottom: bottom, isMask: true);

        private static void RejectAsset(Action action, string detail)
        {
            try { action(); }
            catch (ArgumentException) { return; }
            throw new InvalidOperationException(detail);
        }

        private static float CenterY(UiCapturedNode row) => row.Y + row.Height / 2f;
        private static bool Nearly(float first, float second) => Math.Abs(first - second) < 0.005f;
    }
}
