namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiMotionNativeTests
    {
        private const string HudRecorderBoundary = """
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using TMPro;
            using TopiaForge.Mods;
            using TopiaForge.Mods.UnityUi;
            using TopiaForge.UiGallery.Pages;
            using UnityEngine;
            using UnityEngine.UI;

            namespace TopiaForge.ModManager
            {
                internal sealed partial class OwnerUiService
                {
                    public static void ProveHudLifecycle() => UnityUiSurface.ProbeHudLifecycle();

                    private sealed partial class UnityUiSurface
                    {
                        private TopiaForgeWidget? widget;
                        private HudDock? placement;
                        private int dockHandle;
                        private int notifications;
                        private void ReleaseViewResources() { }
                        partial void ObserveHudMotionStart() => notifications++;

                        internal static void ProbeHudLifecycle()
                        {
                            var host = new UiHost();
                            var parent = new TopiaForgeContainer(host);
                            var slot = parent.CreateChild("aperture");
                            var panel = slot.CreateChild("panel");
                            var surface = new UnityUiSurface { widget = parent, placement = new HudDock() };
                            surface.AttachHudMotion(TopiaForgeSurfaceMotion.Install(parent, slot, panel,
                                (UiTransition.SlideUp, UiTransition.Fade)));
                            parent.SetShown(true);
                            surface.StartHudEntrance();
                            Check(surface.notifications == 1 && parent.Go.activeInHierarchy,
                                "A native HUD entrance requests a fixture observation.");
                            TopiaForgeTween.Tick(.5f);
                            surface.StartHudExit();
                            Check(surface.notifications == 2 && parent.Go.activeInHierarchy && surface.hudLeaving &&
                                surface.placement.Holding,
                                "A painted native HUD exit requests an observation while its root is active.");
                            TopiaForgeTween.Tick(.5f);
                            Check(!parent.Go.activeInHierarchy && !surface.hudLeaving && !surface.placement.Holding,
                                "Exit settlement removes the native HUD root.");
                            host.EffectiveReducedMotion = true;
                            parent.SetShown(true);
                            surface.StartHudEntrance();
                            surface.StartHudExit();
                            Check(surface.notifications == 3 && !parent.Go.activeInHierarchy && !surface.hudLeaving,
                                "Reduced motion requests a settled entrance and no nonexistent exit frame.");
                            TopiaForgeTween.Reset();
                        }

                        private static void Check(bool condition, string message)
                        {
                            if (!condition) throw new InvalidOperationException(message);
                        }

                        private sealed class HudDock
                        {
                            internal bool Holding { get; private set; }
                            internal void HoldMotionPosition(int handle, bool value) => Holding = value;
                            internal void SetShown(int handle, bool value) { }
                            internal void Remove(int handle) { }
                        }
                    }
                }

                internal sealed partial class UiGalleryNativeTree
                {
                    private Canvas canvas = null!;
                    private RectTransform? panelObserved;
                    private float? SurfaceAlpha { get; set; }
                    private static readonly UiCaptureNodeContent EmptyContent = new("", "", 0, 0, UiCaptureNodeFlags.None);

                    private static bool SingleChild(Transform rect, out RectTransform? child)
                    {
                        child = rect.childCount == 1 ? rect.GetChild(0) as RectTransform : null;
                        return child != null;
                    }

                    private UiThemeColor? AncestorFill(RectTransform node)
                    {
                        SurfaceAlpha = 1f;
                        return new UiThemeColor(0, 0, 0);
                    }

                    private void Add(string path, string? id, string kind, RectTransform rect,
                        UiCaptureNodeContent content, UiCaptureNodePaint paint)
                    {
                        panelObserved = rect;
                        observations.Add(new Observation { Id = id, Kind = kind, Rendered = true, Content = content, Group = -1 });
                    }

                    private bool Text(string path, string? id, string kind, TMP_Text? label, string authored,
                        UiTextStyle style, UiThemeColor? fill, UiCaptureNodeFlags flags)
                    {
                        if (label?.text != authored) return false;
                        observations.Add(new Observation { Id = id, Kind = kind, Rendered = true, Group = -1,
                            Content = new UiCaptureNodeContent(authored, authored, 20f, 20f, flags) });
                        return true;
                    }

                    private UiTreeCapture CompleteCapture(bool exitingHud)
                    {
                        var rows = new List<UiCapturedNode>();
                        foreach (var item in observations)
                            rows.Add(new UiCapturedNode("/observed", exitingHud ? null : item.Id, item.Kind!,
                                new UiCaptureRect(0, 0, 30, 20), item.Content,
                                new UiCaptureNodePaint(new UiThemeColor(255, 255, 255), new UiThemeColor(0, 0, 0)),
                                "topiaforge.default", false, item.Rendered, false, false, motion: item.Motion));
                        return new UiTreeCapture(rows, false);
                    }

                    private bool TryCaptureLayoutNotice(UiSurfaceRequest fixture, RectTransform surface, RectTransform notice,
                        UiLayoutException failure, out UiTreeCapture? result, string? queuedNotice)
                    {
                        Add("/fallback", fixture.Id, "LayoutFallback", notice, EmptyContent, default);
                        result = CompleteCapture(exitingHud: false);
                        return true;
                    }

                    private bool TryCapture(UiSurfaceRequest fixture, RectTransform surface, RectTransform composition, RectTransform notice,
                        out UiTreeCapture? result, string? queuedNotice)
                    {
                        Add("/fallback", fixture.Id, "ImageFallback", notice, EmptyContent, default);
                        result = CompleteCapture(exitingHud: false);
                        return true;
                    }

                    public static void ProveHudPaint()
                    {
                        var host = new UiHost();
                        var shell = new TopiaForgeContainer(host);
                        var aperture = shell.CreateChild("HUD motion aperture");
                        var panel = aperture.CreateChild("Panel");
                        var request = MotionGalleryPages.HudTransitions(null);
                        var title = panel.CreateChild("Title").Go.AddComponent<TMP_Text>();
                        title.text = request.Title;
                        var composition = panel.CreateChild("Composition");
                        var fallback = panel.CreateChild("Measured notice");
                        composition.CreateChild(MotionGalleryPages.HudTextId).Go.AddComponent<TMP_Text>().text = MotionGalleryPages.HudText;
                        var canvas = shell.Go.AddComponent<Canvas>();
                        var motion = TopiaForgeSurfaceMotion.Install(shell, aperture, panel, (request.Enter, request.Exit));
                        var opacity = aperture.EnsureCanvasGroup();
                        var mask = aperture.Go.GetComponent<RectMask2D>()!;
                        motion.Play(entering: true);
                        Check(!Observe(exiting: false, out _, out _), "A zero-alpha entrance has no recorded native paint.");
                        TopiaForgeTween.Tick(.05f);
                        var appliedProgress = opacity.alpha;
                        opacity.alpha = .42f;
                        Check(Observe(exiting: false, out var entering, out var reader) && reader.panelObserved == panel.Rect &&
                            reader.SurfaceAlpha == .42f && entering?.Nodes[0].Motion?.Sample.OffsetY == -panel.Rect.anchoredPosition.y &&
                            entering?.Nodes[0].Motion?.Sample.Progress is > 0f and < 1f &&
                            entering?.Nodes[1].SemanticLabel == request.Title &&
                            entering?.Nodes[2].SemanticLabel == MotionGalleryPages.HudText &&
                            entering?.CheckAccessibility().Count == 0 && reader.nativeReads == 1,
                            "The HUD recorder reads actual panel transform and alpha with only the authored accessible text.");
                        opacity.alpha = appliedProgress;
                        mask.enabled = false;
                        Check(!Observe(false, out _, out _), "A moving HUD with its clip missing fails the native observation.");
                        mask.enabled = true;
                        var raycaster = shell.Go.AddComponent<GraphicRaycaster>();
                        Check(!Observe(false, out _, out _), "The passive HUD recorder refuses an interactive canvas.");
                        raycaster.enabled = false;
                        TopiaForgeTween.Tick(.5f);
                        Check(Observe(false, out var settled, out _) && settled!.Nodes.All(row => row.TransitionPhase == null),
                            "The settled HUD is captured without invented motion.");
                        motion.Play(entering: false, () => shell.SetShown(false));
                        TopiaForgeTween.Tick(.02f);
                        Check(Observe(true, out var exiting, out var exitReader) && exitReader.SurfaceAlpha is > 0f and < 1f &&
                            exiting!.Nodes.All(row => row.TransitionPhase == "exiting" && row.IsInert == true && row.SemanticLabel == ""),
                            "The painted native exit is inert and carries no semantic labels.");
                        var failure = new UiLayoutException(UiLayoutFailure.ClippedContent, "/0", "Expected fallback.");
                        var layoutCapture = new UiGalleryNativeTree { canvas = canvas };
                        Check(layoutCapture.TryCaptureMotionHudNotice(request, shell.Rect, composition.Rect, fallback.Rect,
                            failure, null, motion, true, out var layoutExit) && layoutCapture.panelObserved == fallback.Rect &&
                            layoutExit?.Nodes.Single() is { Kind: "LayoutFallback", Id: null, IsInert: true, TransitionPhase: "exiting" },
                            "A moving native HUD samples the measured layout notice instead of the hidden authored tree.");
                        var imageCapture = new UiGalleryNativeTree { canvas = canvas };
                        Check(imageCapture.TryCaptureMotionHudNotice(request, shell.Rect, composition.Rect, fallback.Rect,
                            null, null, motion, true, out var imageExit) && imageCapture.panelObserved == fallback.Rect &&
                            imageExit?.Nodes.Single() is { Kind: "ImageFallback", Id: null, IsInert: true, TransitionPhase: "exiting" },
                            "A moving native HUD samples the actual artwork fallback and keeps it inert.");
                        TopiaForgeTween.Tick(.5f);
                        Check(!Observe(true, out _, out _), "A hidden native root produces no exit capture.");
                        TopiaForgeTween.Reset();

                        bool Observe(bool exiting, out UiTreeCapture? tree, out UiGalleryNativeTree capture)
                        {
                            capture = new UiGalleryNativeTree { canvas = canvas };
                            return capture.TryCaptureMotionHud(request, shell.Rect, composition.Rect, title, motion, exiting, out tree);
                        }
                    }
                }
            }
            """;
    }
}
