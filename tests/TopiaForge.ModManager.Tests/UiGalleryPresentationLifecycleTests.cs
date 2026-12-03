using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TopiaForge.Mods.Testing;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiGalleryPresentationLifecycleTests
    {
        internal static void Run()
        {
            var gallery = Path.Combine(Program.FindRepoRoot(), "mods", "TopiaForge.UiGallery");
            var trees = new[]
            {
                "GalleryWindow.cs", "GalleryWindow.Previews.cs", "GalleryWindow.Identities.cs", "GalleryPresentation.cs",
                "Pages/PresentationPages.cs",
                "Pages/CaptionGalleryPages.cs", "GalleryPresentation.Captions.cs",
                "GalleryIdentityFallback.cs", "Pages/IdentityGalleryPages.cs", "Pages/IdentityGalleryPalette.cs",
                "GalleryWindow.StepsLog.cs", "GalleryLogPreview.cs", "Pages/StepsLogGalleryPages.cs",
                "GalleryWindow.Markers.cs", "GalleryWorldMarkers.cs", "Pages/WorldMarkerGalleryPages.cs",
                "GalleryWindow.Motion.cs", "GalleryMotionPreview.cs", "Pages/MotionGalleryPages.cs",
                "GallerySoundPreview.cs", "Pages/SoundGalleryPages.cs",
                "GalleryWindow.ScreenEffects.cs", "GalleryScreenEffectPreview.cs",
                "GalleryWindow.Decorations.cs", "Pages/DecorationGalleryPages.cs", "Pages/NametagGalleryPages.cs",
                "GalleryWindow.Lobby.cs", "Pages/LobbyGalleryPages.cs", "Pages/LobbyGalleryFixture.cs", "Pages/BallotGalleryPage.cs",
                "../../samples/ui/ExampleLobby/ExampleLobby.cs", "../../samples/ui/ExampleLobby/ExampleLobby.Board.cs",
                "../../samples/ui/ExampleLobby/ExampleLobbyLayout.cs",
            }
                .Select(name => CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(gallery, name)), path: name))
                .Append(CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(Program.FindRepoRoot(),
                    "src/TopiaForge.Mods.UnityUi/Runtime/UiGalleryCaptionSamples.cs")), path: "UiGalleryCaptionSamples.cs"))
                .Append(CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(Program.FindRepoRoot(),
                    "src/TopiaForge.Mods.UnityUi/Runtime/IUiGallerySoundSettings.cs")), path: "IUiGallerySoundSettings.cs"))
                .Append(CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(Program.FindRepoRoot(),
                    "src/TopiaForge.Mods.UnityUi/Runtime/IUiGalleryScreenEffectSettings.cs")), path: "IUiGalleryScreenEffectSettings.cs"))
                .Append(CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(Program.FindRepoRoot(),
                    "tests/Shared/AllocationProbe.cs")), path: "AllocationProbe.cs"))
                .Append(CSharpSyntaxTree.ParseText(ShellBoundary, path: "GalleryWindowBoundary.cs"))
                .Append(CSharpSyntaxTree.ParseText(Scenarios, path: "GalleryPresentationScenarios.cs"))
                .Append(CSharpSyntaxTree.ParseText(StepsLogScenarios, path: "GalleryStepsLogScenarios.cs"))
                .Append(CSharpSyntaxTree.ParseText(MotionScenarios, path: "GalleryMotionScenarios.cs"));
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Where(path => !Path.GetFileName(path).StartsWith("UnityEngine", StringComparison.Ordinal) &&
                    Path.GetFileName(path) is not ("TopiaForge.Mods.UnityUi.dll" or "TopiaForge.ModManager.Tests.dll"))
                .Select(path => MetadataReference.CreateFromFile(path));
            var compilation = CSharpCompilation.Create("TopiaForge.ModManager.Tests", trees, references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release,
                    nullableContextOptions: NullableContextOptions.Enable));
            using var bytes = new MemoryStream();
            var emitted = compilation.Emit(bytes);
            if (!emitted.Success)
                throw new InvalidOperationException(string.Join("\n", emitted.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
            var verify = Assembly.Load(bytes.ToArray()).GetType("TopiaForge.UiGallery.PresentationLifecycleProbe", true)!
                .GetMethod("Run", BindingFlags.Static | BindingFlags.NonPublic)!.CreateDelegate<Action<string, string, string, Action<FakeUiService>>>();
            var survivalIdentities = File.ReadAllText(Path.Combine(gallery, "ui", "themes", "survival-identities.json"));
            verify(File.ReadAllText(Path.Combine(gallery, "ui", "themes", "survival.json")), survivalIdentities,
                File.ReadAllText(Path.Combine(gallery, "ui", "themes", "decoration-preview.json")), InstallFixtures);
            void InstallFixtures(FakeUiService ui)
            {
                GalleryDecorationAssets.Install(ui);
                const string bundle = "ui/art/preview.bundle";
                var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(gallery, bundle))));
                ui.AddAssetFixture(new FakeUiAssetMetadata(bundle, "preview-card", hash, 96, 48, 96 * 48 * 4));
                ui.AddAssetFixture(new FakeUiAssetMetadata(bundle, "preview-mark", hash, 32, 32, 32 * 32, isMask: true));
                var registered = ui.AddThemeFixture(File.ReadAllText(Path.Combine(gallery, "ui/themes/preview-art.json")));
                if (!registered.Succeeded) throw new InvalidOperationException(registered.ErrorMessage);
            }
            var verifyMotion = verify.Method.DeclaringType!.Assembly.GetType("TopiaForge.UiGallery.MotionLifecycleProbe", true)!
                .GetMethod("Run", BindingFlags.Static | BindingFlags.NonPublic)!.CreateDelegate<Action>();
            verifyMotion();
            var verifyStepsLog = verify.Method.DeclaringType!.Assembly.GetType("TopiaForge.UiGallery.StepsLogLifecycleProbe", true)!
                .GetMethod("Run", BindingFlags.Static | BindingFlags.NonPublic)!.CreateDelegate<Action<string, Action<FakeUiService>>>();
            verifyStepsLog(survivalIdentities, GalleryDecorationAssets.Install);
        }

        private const string Scenarios = """"
            using System;
            using System.Linq;
            using System.Reflection;
            using TopiaForge.Mods;
            using TopiaForge.Mods.Testing;
            using TopiaForge.Mods.UnityUi;
            using TopiaForge.TestSupport;
            using TopiaForge.UiGallery.Pages;

            namespace TopiaForge.UiGallery
            {
                internal static class PresentationLifecycleProbe
                {
                    private static readonly UiThemeRef PreviousTheme = new UiThemeRef("prior-gallery-theme");
                    private static readonly UiAccessibilityPreferences PriorSettings = new UiAccessibilityPreferences(uiScale: 1.25f);
                    private static readonly UiCaptureViewport Viewport = new UiCaptureViewport(1920, 1080);

                    internal static void Run(string survival, string survivalIdentities, string stock,
                        Action<FakeUiService> installDecorations)
                    {
                        FakeModContext PrepareSurvival() => Prepare(survival, installDecorations);
                        FakeModContext PrepareIdentities() => Prepare(survivalIdentities, installDecorations);
                        FakeModContext PrepareDecorations() => Prepare(survival, installDecorations, stock);
                        DecorationsInShell(PrepareDecorations, sample: false);
                        DecorationsInShell(PrepareDecorations, sample: true);
                        NameTagsInShell(PrepareSurvival, TopiaForgeScheme.Paper);
                        NameTagsInShell(PrepareSurvival, TopiaForgeScheme.Hud);
                        SelectPaletteInBothShells(PrepareSurvival);
                        OpenSwatchesFromIdentityReport(PrepareIdentities);
                        PlayEventsInShell(PrepareSurvival, TopiaForgeScheme.Paper, sample: true);
                        PlayEventsInShell(PrepareSurvival, TopiaForgeScheme.Hud, sample: false);
                        OverlayStackAndTeardown(PrepareSurvival);
                        FailedAdmissionsRestoreTheGallery(PrepareSurvival);
                        PlayCaptionsInShell(PrepareIdentities, TopiaForgeScheme.Paper, sample: true);
                        PlayCaptionsInShell(PrepareIdentities, TopiaForgeScheme.Hud, sample: false);
                        Console.WriteLine("F8 Gallery presentation lifecycle passed for both shells, public SDK events and overlay teardown.");
                    }

                    private static void DecorationsInShell(Func<FakeModContext> prepare, bool sample)
                    {
                        using var context = prepare();
                        var host = new UiHost();
                        using var gallery = new GalleryWindow(host, context);
                        gallery.Toggle();
                        var shell = host.Windows.Single(window => window.IsOpen);
                        shell.Content.Palette.Choose(sample ? 1 : 0);
                        shell.Content.TabBar.Select("STATES");
                        shell.Content.Page.Press("Decorations");

                        var window = context.Ui.Surfaces.Single();
                        context.Ui.CompletePendingThemeRegistrations();
                        var expected = sample ? FoundationPages.SurvivalTheme : DecorationGalleryPages.Stock;
                        var capture = window.Capture(Viewport);
                        Check(!shell.IsOpen && window.Request.Kind == UiSurfaceKind.Window &&
                            Equals(window.Request.Theme, expected) &&
                            capture.Nodes.Any(row => row.Id == "decoration-card-band" && row.DecorationMode == "band") &&
                            capture.CheckAccessibility().Count == 0,
                            "F8 States shows the selected decoration requests as an accessible safe Window.");
                        Require(window.ActivateButton("decoration-reject"));
                        Check(context.Ui.Surfaces.Single() == window &&
                            window.Body == "The HUD style was rejected because its text cannot be read over the decorated fill.",
                            "The actual page uses its protected HUD contrast refusal without altering the open surface.");

                        window.Dispose();
                        gallery.Tick(0f);
                        Check(shell.IsOpen && context.Ui.Surfaces.Count == 0,
                            "The persistent Gallery shell recovers if its safe preview closes.");
                        shell.Content.Page.Press("Decorations");
                        var reopened = context.Ui.Surfaces.Single();
                        gallery.Toggle();
                        Check(!reopened.IsShown && shell.IsOpen && context.Ui.Surfaces.Count == 0,
                            "Returning to F8 retires the new preview and keeps the original shell.");
                    }

                    private static void NameTagsInShell(Func<FakeModContext> prepare, TopiaForgeScheme scheme)
                    {
                        using var context = prepare();
                        var host = new UiHost();
                        using var gallery = new GalleryWindow(host, context);
                        gallery.Toggle();
                        if (scheme == TopiaForgeScheme.Hud) host.Windows[0].Content.Press("SWAP SCHEME");
                        var shell = host.Windows.Single(window => window.IsOpen);
                        shell.Content.Palette.Choose(1);
                        shell.Content.TabBar.Select("ONLINE");
                        shell.Content.Page.Press("PAIRED CHECKS");

                        var surface = context.Ui.Surfaces.Single();
                        context.Ui.CompletePendingThemeRegistrations();
                        var kind = scheme == TopiaForgeScheme.Paper ? UiSurfaceKind.Window : UiSurfaceKind.Hud;
                        var capture = surface.Capture(Viewport);
                        Check(!shell.IsOpen && surface.Request.Id == NametagGalleryPages.LocalId &&
                            surface.Request.Kind == kind && Equals(surface.Request.Theme, FoundationPages.SurvivalTheme) &&
                            capture.Nodes.Any(row => row.Id == "gallery-tag-badge" && row.IsRendered) &&
                            capture.CheckAccessibility().Count == 0,
                            "F8 opens the actual Online name-tag guide with the current scheme and palette.");
                        gallery.Toggle();
                        Check(shell.IsOpen && !surface.IsShown && context.Ui.Surfaces.Count == 0,
                            "F8 restores the same shell after the name-tag guide.");
                    }

                    private static void PlayEventsInShell(Func<FakeModContext> prepare, TopiaForgeScheme scheme, bool sample)
                    {
                        using var context = prepare();
                        var host = new UiHost();
                        using var gallery = new GalleryWindow(host, context);
                        var shell = EnterOverlays(gallery, host, scheme);

                        shell.Content.Page.Press("Stingers");
                        var stingers = context.Ui.Surfaces.Single();
                        Check(!shell.IsOpen && stingers.Request.Kind == UiSurfaceKind.Window &&
                            context.Ui.Themes.SelectedTheme?.Equals(FoundationPages.SurvivalTheme) == true &&
                            context.Ui.Accessibility.HighContrast && context.Ui.Accessibility.UiScale == 2f &&
                            context.Ui.Accessibility.ReducedMotion,
                            "The F8 launcher inherits the Gallery selection and accessibility through its ordinary SDK service.");
                        context.Ui.CompletePendingThemeRegistrations();
                        foreach (var role in PresentationPages.StingerRoles)
                        {
                            Require(stingers.ActivateButton(PresentationPages.StingerButtonId(role)));
                            var panel = CaptureEffect(context.Ui, "CaptureStinger").Nodes.Single(node => node.Kind == "Stinger");
                            Check(context.Ui.ActiveStinger?.Request.Role == role && panel.ThemeId == "survival" && panel.State == "shown",
                                $"Every requested role paints in the selected stinger theme with reduced motion. {role} used {panel.ThemeId} and {panel.State}.");
                            context.AdvanceFrame(TimeSpan.FromSeconds(3));
                        }
                        Require(stingers.ActivateButton(PresentationPages.StingerQueueId));
                        var queue = context.Ui.Stingers.Skip(PresentationPages.StingerRoles.Count).ToArray();
                        Check(queue.Length == 4 && queue[1].Request.Title == "Water ready" && queue[1].Request.DurationSeconds == 1d &&
                            queue[3].Request.Title == "Lanterns lit" && stingers.Body == "The announcement queue is full.",
                            "The F8 queue uses SDK coalescing, preserves the matched duration and reports overflow.");
                        for (var index = 0; index < 4; index++) context.AdvanceFrame(TimeSpan.FromSeconds(1.01));

                        Check(stingers.TryFindNode(PresentationPages.StingerQueueId, out var previousButton), "The launcher has a queue button.");
                        gallery.Toggle();
                        ((UiButton)previousButton!).Activated();
                        Check(shell.IsOpen && !stingers.IsShown && context.Ui.Surfaces.Count == 0 &&
                            context.Ui.Stingers.Count == PresentationPages.StingerRoles.Count + 4 && Restored(context),
                            "F8 disposes the launcher, restores its originating shell and restores the prior owner profile.");

                        shell.Content.Page.Press("Kit toasts");
                        var toasts = context.Ui.Surfaces.Single();
                        Require(toasts.ActivateButton(PresentationPages.ToastStackId));
                        var toastPaint = CaptureEffect(context.Ui, "CaptureToasts").Nodes.Where(node => node.Kind == "Toast").ToArray();
                        Check(context.Ui.Themes.SelectedTheme?.Equals(FoundationPages.SurvivalTheme) == true &&
                            context.Ui.Toasts.Select(item => item.Tone).SequenceEqual(PresentationPages.ToastTones) &&
                            toastPaint.Length == 4 && toastPaint.All(node => node.ThemeId == "topiaforge.default"),
                            "The four ShowToast calls keep the kit paint under the sample theme.");
                        toasts.DismissFromPlayer();
                        gallery.Tick(0f);
                        Check(shell.IsOpen && context.Ui.Surfaces.Count == 0 && Restored(context),
                            "Back from the SDK launcher restores the originating shell and its prior selection.");
                    }

                    private static void SelectPaletteInBothShells(Func<FakeModContext> prepare)
                    {
                        using var context = prepare();
                        var host = new UiHost();
                        using var gallery = new GalleryWindow(host, context);
                        gallery.Toggle();
                        host.SetAccessibilityProfile(new TopiaForgeAccessibilityProfile(true, 1.5f, true, 0f));
                        var paper = host.Windows[0].Content;
                        var hud = host.Windows[1].Content;
                        Check(paper.Palette.Label == "Survival" && hud.Palette.Label == "Survival",
                            "Both F8 shells start in Survival.");
                        OpenAndCheck(paper, UiSurfaceKind.Window, "survival");
                        paper.Palette.Choose(0);
                        Check(hud.Palette.Label == "Kit", "The Kit selection is mirrored to the HUD view.");
                        OpenAndCheck(paper, UiSurfaceKind.Window, "topiaforge.default");
                        paper.Press("SWAP SCHEME");
                        OpenAndCheck(hud, UiSurfaceKind.Hud, "topiaforge.default");
                        hud.Palette.Choose(1);
                        Check(paper.Palette.Label == "Survival", "The Survival selection is mirrored to the Paper view.");
                        OpenAndCheck(hud, UiSurfaceKind.Hud, "survival");
                        hud.Press("SWAP SCHEME");
                        OpenAndCheck(paper, UiSurfaceKind.Window, "survival");

                        void OpenAndCheck(TopiaForgeContainer shell, UiSurfaceKind kind, string palette)
                        {
                            shell.Press("Typography");
                            context.Ui.CompletePendingThemeRegistrations();
                            var surface = context.Ui.Surfaces.Single();
                            var captured = surface.Capture(Viewport);
                            Check(surface.Request.Kind == kind &&
                                captured.Nodes.Any(node => node.ThemeId == palette) &&
                                context.Ui.Accessibility.HighContrast && context.Ui.Accessibility.UiScale == 1.5f,
                                $"The ordinary {kind} paints {palette} with viewer accessibility. " +
                                $"Observed {string.Join(", ", captured.Nodes.Select(node => node.ThemeId).Distinct())}.");
                            gallery.Toggle();
                            Check(context.Ui.Surfaces.Count == 0 && Restored(context),
                                "Closing the ordinary preview restores the prior scope theme and accessibility.");
                        }
                    }

                    private static void OpenSwatchesFromIdentityReport(Func<FakeModContext> prepare)
                    {
                        using var context = prepare();
                        var host = new UiHost();
                        using var gallery = new GalleryWindow(host, context);
                        gallery.Toggle();
                        var paper = host.Windows[0];
                        paper.Content.Press("Identities");
                        var report = host.Windows[2];
                        Check(report.IsOpen && !paper.IsOpen, "The palette report opens inside the Paper view.");
                        report.Content.Press("Swatches and mask");
                        Check(context.Ui.Surfaces.Any(surface => surface.Id == IdentityGalleryPages.PaletteId),
                            "The report's swatches action opens its safe SDK preview. " +
                            string.Join(" ", context.Logger.Entries.Select(entry => entry.Message)));
                        var swatches = Surface(context, IdentityGalleryPages.PaletteId);
                        Check(swatches.IsVisible && !report.IsOpen && !paper.IsOpen,
                            "The report's swatches action opens its safe SDK preview and retires the report.");
                        gallery.Toggle();
                        Check(paper.IsOpen && context.Ui.Surfaces.Count == 0 && Restored(context),
                            "Closing the swatches restores the originating Gallery and prior scope.");
                    }

                    private static void OverlayStackAndTeardown(Func<FakeModContext> prepare)
                    {
                        using var context = prepare();
                        var host = new UiHost();
                        var gallery = new GalleryWindow(host, context);
                        using var lifetimeLease = context.Lifetime.Track(gallery);
                        var shell = EnterOverlays(gallery, host, TopiaForgeScheme.Hud);
                        shell.Content.Page.Press("Overlay examples");
                        var launcher = context.Ui.Surfaces.Single();
                        foreach (var variant in PresentationPages.OverlayOrder)
                        {
                            Require(launcher.ActivateButton(PresentationPages.OverlayButtonId(variant)));
                            var overlay = context.Ui.Surfaces.Single(surface => surface.Request.Kind == UiSurfaceKind.Overlay);
                            overlay.DismissFromPlayer();
                            Check(overlay.IsShown == (variant != PresentationOverlay.Dismissible) && context.Ui.Surfaces.Count == 2,
                                "Each individual overlay uses its authored Back and input policy.");
                            if (variant == PresentationOverlay.ButtonOnly) Require(overlay.ActivateButton(PresentationPages.OverlayCloseId));
                            gallery.Tick(0f);
                        }

                        Require(launcher.ActivateButton(PresentationPages.OverlayStackId));
                        var passive = Surface(context, "gallery-overlay-passive");
                        var back = Surface(context, "gallery-overlay-dismissible");
                        var buttonOnly = Surface(context, "gallery-overlay-buttononly");
                        var hud = Surface(context, "gallery-presentation-hud");
                        Check(hud.IsVisible && hud.TryFindNode("gallery-presentation-status", out var status) &&
                            status is UiText { Text: "Supplies loaded." },
                            "The real Gallery updates its existing HUD underneath the full overlay stack.");
                        Check(AllocationProbe.Measure("settled Gallery presentation tick", () => gallery.Tick(0f),
                            frames: 10000, warmups: 100) == 0, "The settled Gallery presentation tick allocates no bytes.");
                        buttonOnly.DismissFromPlayer();
                        Check(buttonOnly.IsShown && back.ActivateButton(PresentationPages.OverlayCloseId).ErrorCode == ModErrorCode.InvalidState,
                            "The button-only top overlay holds input and ignores Back.");
                        Require(buttonOnly.ActivateButton(PresentationPages.OverlayCloseId));
                        gallery.Tick(0f);
                        Check(!context.Ui.Surfaces.Contains(buttonOnly) && back.IsVisible && hud.IsVisible,
                            "The enabled close button retires only its overlay and preserves the HUD.");
                        back.DismissFromPlayer();
                        gallery.Tick(0f);
                        Check(!context.Ui.Surfaces.Contains(back) && passive.IsVisible && hud.IsVisible,
                            "Back retires the dismissible overlay and leaves the passive overlay above the same HUD.");
                        gallery.Toggle();
                        Check(shell.IsOpen && context.Ui.Surfaces.Count == 0 && !hud.IsShown && !passive.IsShown,
                            "Leaving the presentation retires its remaining passive overlay and HUD.");

                        shell.Content.Page.Press("Overlay examples");
                        Require(context.Ui.Surfaces.Single().ActivateButton(PresentationPages.OverlayStackId));
                        var beforeUnload = context.Ui.Surfaces.ToArray();
                        context.Dispose();
                        Check(beforeUnload.Length == 5 && beforeUnload.All(surface => !surface.IsShown) && context.Ui.Surfaces.Count == 0,
                            "The real Gallery lifetime releases the launcher, the entire stack and its HUD on unload.");
                    }

                    private static void FailedAdmissionsRestoreTheGallery(Func<FakeModContext> prepare)
                    {
                        using var context = prepare();
                        var host = new UiHost();
                        using var gallery = new GalleryWindow(host, context);
                        var shell = EnterOverlays(gallery, host, TopiaForgeScheme.Paper);
                        using (var existing = Require(context.Ui.CreateSurface(PresentationPages.StingerControls(_ => { }, () => { }))))
                        {
                            shell.Content.Page.Press("Stingers");
                            Check(shell.IsOpen && ReferenceEquals(context.Ui.Surfaces.Single(), existing) && Restored(context),
                                "A rejected launcher leaves the prior owner theme, preferences and surface intact.");
                        }

                        using var existingOverlay = Require(context.Ui.CreateSurface(
                            PresentationPages.Overlay(PresentationOverlay.Passive, () => { })));
                        shell.Content.Page.Press("Overlay examples");
                        Require(Surface(context, "gallery-presentation-overlays").ActivateButton(PresentationPages.OverlayStackId));
                        Check(context.Ui.Surfaces.Count == 2 && existingOverlay.IsVisible,
                            "A rejected stack retires its staged HUD and preserves the pre-existing surface.");
                    }

                    private static void PlayCaptionsInShell(Func<FakeModContext> prepare, TopiaForgeScheme scheme, bool sample)
                    {
                        using var context = prepare();
                        var host = new UiHost();
                        using var gallery = new GalleryWindow(host, context);
                        var shell = EnterOverlays(gallery, host, scheme);
                        shell.Content.Palette.Choose(sample ? 1 : 0);
                        shell.Content.Page.Press("Captions");
                        var captions = Surface(context, CaptionGalleryPages.Id);
                        Check(!shell.IsOpen && context.Ui.Themes.SelectedTheme?.Id == (sample ? "survival-identities" : null),
                            "The F8 Captions action opens the safe launcher and selects the actual named palette.");
                        Require(captions.ActivateButton(CaptionGalleryPages.ButtonId(CaptionExample.Speech)));
                        var capture = CaptureEffect(context.Ui, "CaptureCaptionTree");
                        Check(capture.Nodes.Any(node => node.Kind == "CaptionBand" && node.ThemeId == "topiaforge.default") &&
                            capture.Nodes.Any(node => node.Identity == (sample ? "pine" : "sky")) &&
                            capture.Nodes.Any(node => node.Kind == "CaptionTagText" && node.Text == "radio") &&
                            capture.CheckAccessibility().Count == 0,
                            "The real F8 button shows a styled caption, package identity, and word tags on the kit HUD.");
                        Require(captions.ActivateButton(CaptionGalleryPages.ButtonId(CaptionExample.Anchored)));
                        Check(captions.Body == CaptionGalleryPages.AimAtEntity,
                            "An unavailable anchor gives a useful instruction without showing another caption.");
                        gallery.Toggle();
                        Check(shell.IsOpen && !captions.IsShown && Restored(context),
                            "F8 returns to the same shell and restores the owner's prior theme and preferences.");
                    }

                    private static FakeModContext Prepare(string survival, Action<FakeUiService> installDecorations, string? stock = null)
                    {
                        var context = new FakeModContext();
                        installDecorations(context.Ui);
                        Require(context.Ui.AddThemeFixture(survival));
                        if (stock != null) Require(context.Ui.AddThemeFixture(stock));
                        Require(context.Ui.AddThemeFixture("""{"schema":1,"id":"prior-gallery-theme"}"""));
                        Require(context.Ui.Themes.UseTheme(PreviousTheme));
                        Require(context.Ui.ApplyAccessibility(PriorSettings));
                        return context;
                    }

                    private static bool Restored(FakeModContext context) =>
                        context.Ui.Themes.SelectedTheme?.Equals(PreviousTheme) == true && ReferenceEquals(context.Ui.Accessibility, PriorSettings);

                    private static TopiaForgeWindow EnterOverlays(GalleryWindow gallery, UiHost host, TopiaForgeScheme scheme)
                    {
                        gallery.Toggle();
                        if (scheme == TopiaForgeScheme.Hud) host.Windows[0].Content.Press("SWAP SCHEME");
                        var shell = host.Windows.Single(window => window.Scheme == scheme);
                        Check(shell.IsOpen && !shell.Content.Buttons.ContainsKey("Stingers") && shell.Content.Page.Buttons.Count == 0,
                            "The presentation launchers only appear on the existing Overlays tab.");
                        shell.Content.TabBar.Select("OVERLAYS");
                        Check(shell.Content.Page.Buttons.ContainsKey("Existing overlay demos") &&
                            shell.Content.Page.Buttons.ContainsKey("Stingers") && shell.Content.Page.Buttons.ContainsKey("Overlay examples") &&
                            shell.Content.Page.Buttons.ContainsKey("Kit toasts") && shell.Content.Page.Buttons.ContainsKey("Captions"),
                            "The existing Overlays tab offers the presentation launchers alongside its earlier demos.");
                        host.SetAccessibilityProfile(new TopiaForgeAccessibilityProfile(true, 2f, true, 1f));
                        return shell;
                    }

                    private static FakeUiSurface Surface(FakeModContext context, string id) =>
                        context.Ui.Surfaces.Single(surface => surface.Id == id);

                    private static UiTreeCapture CaptureEffect(FakeUiService ui, string method) =>
                        (UiTreeCapture)typeof(FakeUiService).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!
                            .Invoke(ui, new object[] { Viewport })!;

                    private static T Require<T>(OperationResult<T> result) where T : notnull
                    {
                        if (!result.TryGetValue(out var value)) throw new InvalidOperationException(result.ErrorMessage);
                        return value;
                    }

                    private static void Check(bool passed, string reason)
                    {
                        if (!passed) throw new InvalidOperationException(reason);
                    }
                }
            }
            """";
    }
}
