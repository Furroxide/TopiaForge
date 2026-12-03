namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiGalleryPresentationLifecycleTests
    {
        private const string MotionScenarios = """
            using System;
            using System.Linq;
            using TopiaForge.Mods.Testing;
            using TopiaForge.Mods.UnityUi;
            using TopiaForge.UiGallery.Pages;

            namespace TopiaForge.UiGallery
            {
                internal static class MotionLifecycleProbe
                {
                    internal static void Run()
                    {
                        using var context = new FakeModContext();
                        var host = new UiHost();
                        using var gallery = new GalleryWindow(host, context);
                        gallery.Toggle();
                        var shell = host.Windows.Single(window => window.IsOpen);
                        shell.Content.Palette.Choose(0);
                        shell.Content.TabBar.Select("MOTION");
                        shell.Content.Page.Press("Switcher presets");
                        var switcher = context.Ui.Surfaces.Single(surface => surface.Id == MotionGalleryPages.SwitcherSurface);
                        if (shell.IsOpen || !switcher.ActivateButton(MotionGalleryPages.ChangeKey).Succeeded ||
                            switcher.Capture(new UiCaptureViewport(1920, 1080)).Nodes
                                .Single(node => node.Id == MotionGalleryPages.TextId).TransitionPhase != "entering")
                            throw new InvalidOperationException("The F8 Motion tab launches a live typed-safe switcher.");

                        gallery.Toggle();
                        if (!shell.IsOpen || switcher.IsShown) throw new InvalidOperationException("F8 returns to the originating shell.");
                        shell.Content.Page.Press("Staggered layouts");
                        var stagger = context.Ui.Surfaces.Single(surface => surface.Id == MotionGalleryPages.StaggerSurface);
                        if (!stagger.ChangeDropdown(MotionGalleryPages.LayoutField, "Grid").Succeeded ||
                            !stagger.ActivateButton(MotionGalleryPages.Replay).Succeeded ||
                            stagger.Capture(new UiCaptureViewport(1920, 1080)).CheckAccessibility().Count != 0)
                            throw new InvalidOperationException("The F8 Motion tab launches the real stagger layout selector.");
                        gallery.Toggle();
                        shell.Content.Page.Press("HUD transition");
                        var hud = context.Ui.Surfaces.Single(surface => surface.Id == MotionGalleryPages.HudSurface);
                        var view = new UiCaptureViewport(1920, 1080);
                        if (shell.IsOpen || !hud.IsVisible || hud.Capture(view).Nodes[0].TransitionPhase != "entering")
                            throw new InvalidOperationException("F8 opens the exact authored HUD and leaves its paint unobstructed by Gallery.");
                        context.Ui.AdvanceMotion(501);
                        gallery.Toggle();
                        gallery.Tick(0f);
                        if (shell.IsOpen || hud.IsVisible || !hud.Capture(view).Nodes.Any(row => row.TransitionPhase == "exiting"))
                            throw new InvalidOperationException("First F8 hides the HUD and leaves its real exit visible.");
                        context.Ui.AdvanceMotion(501);
                        gallery.Toggle();
                        shell.Content.Page.Press("HUD transition");
                        var replacement = context.Ui.Surfaces.Single(surface => surface.Id == MotionGalleryPages.HudSurface);
                        if (ReferenceEquals(replacement, hud) || replacement.Capture(view).Nodes[0].TransitionPhase != "entering")
                            throw new InvalidOperationException("The second F8 returns to Gallery and permits a new entrance.");
                        Console.WriteLine("F8 Motion launched the typed switcher, stagger layouts and HUD entrance and exit.");
                    }
                }
            }
            """;
    }
}
