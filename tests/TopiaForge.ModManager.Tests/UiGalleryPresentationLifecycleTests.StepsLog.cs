namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiGalleryPresentationLifecycleTests
    {
        private const string StepsLogScenarios = """
            using System;
            using System.Linq;
            using TopiaForge.Mods;
            using TopiaForge.Mods.Testing;
            using TopiaForge.Mods.UnityUi;
            using TopiaForge.UiGallery.Pages;

            namespace TopiaForge.UiGallery
            {
                internal static class StepsLogLifecycleProbe
                {
                    internal static void Run(string survival, Action<FakeUiService> installDecorations)
                    {
                        foreach (var scheme in new[] { TopiaForgeScheme.Paper, TopiaForgeScheme.Hud })
                        {
                            using var context = new FakeModContext();
                            installDecorations(context.Ui);
                            Check(context.Ui.AddThemeFixture(survival).Succeeded, "Admit the Survival identity sample.");
                            var host = new UiHost();
                            using var gallery = new GalleryWindow(host, context);
                            gallery.Toggle();
                            if (scheme == TopiaForgeScheme.Hud) host.Windows[0].Content.Press("SWAP SCHEME");
                            var shell = host.Windows.Single(window => window.Scheme == scheme);
                            shell.Content.Palette.Choose(1);
                            host.SetAccessibilityProfile(new TopiaForgeAccessibilityProfile(true, 2f, true, 1f));
                            shell.Content.TabBar.Select("LISTS");

                            shell.Content.Page.Press("Steps");
                            var steps = context.Ui.Surfaces.Single();
                            var kind = scheme == TopiaForgeScheme.Paper ? UiSurfaceKind.Window : UiSurfaceKind.Hud;
                            Check(!shell.IsOpen && steps.Request.Kind == kind && steps.Request.Theme?.Id == "survival-identities" &&
                                steps.Content is UiSteps { Direction: UiAxis.Horizontal, Steps.Count: 12 },
                                "F8 Lists opens the twelve horizontal Steps through the safe surface service.");
                            gallery.Toggle();
                            Check(shell.IsOpen && !steps.IsShown && context.Ui.Surfaces.Count == 0,
                                "F8 returns from the Steps preview to its originating shell.");

                            shell.Content.Page.Press("Vertical steps");
                            Check(context.Ui.Surfaces.Single().Content is UiSteps { Direction: UiAxis.Vertical, Steps.Count: 5 },
                                "F8 Lists opens the five vertical states.");
                            gallery.Toggle();

                            shell.Content.Page.Press("Oldest-first log");
                            var oldest = context.Ui.Surfaces.Single();
                            Check(!Read(oldest).NewestFirst && Read(oldest).Entries.Count == 512 &&
                                oldest.Request.Kind == kind && oldest.Request.Theme?.Id == "survival-identities",
                                "The oldest-first F8 log opens the full sample through the safe surface service.");
                            var hasAppend = oldest.TryFindNode(StepsLogGalleryPages.AppendId, out var action);
                            Check(hasAppend == (kind == UiSurfaceKind.Window), "Append is available as an ordinary Window button.");
                            if (hasAppend)
                            {
                                Check(oldest.ActivateButton(StepsLogGalleryPages.AppendId).Succeeded &&
                                    Read(oldest).Entries[0].Id == StepsLogGalleryPages.EntryId(1) &&
                                    Read(oldest).Entries[^1].Id == StepsLogGalleryPages.EntryId(512) &&
                                    !oldest.TryFindNode(StepsLogGalleryPages.AppendId, out _),
                                    "The canonical append retains 512 entries, removes the oldest, and retires the button.");
                            }
                            gallery.Toggle();

                            shell.Content.Page.Press("Newest-first log");
                            var newest = context.Ui.Surfaces.Single();
                            ((UiButton?)action)?.Activated();
                            Check(!oldest.IsShown && Read(newest).NewestFirst &&
                                Read(newest).Entries[^1].Id == StepsLogGalleryPages.EntryId(511),
                                "A stale log callback leaves the next F8 preview intact.");
                            gallery.Dispose();
                            Check(context.Ui.Surfaces.Count == 0 && !newest.IsShown,
                                "Disposing the Gallery releases its open Log surface.");
                        }
                    }

                    private static UiLog Read(FakeUiSurface surface)
                    {
                        Check(surface.TryFindNode(StepsLogGalleryPages.LogId, out var value) && value is UiLog,
                            "The displayed preview contains the authored Log node.");
                        return (UiLog)value!;
                    }

                    private static void Check(bool passed, string reason)
                    {
                        if (!passed) throw new InvalidOperationException(reason);
                    }
                }
            }
            """;
    }
}
