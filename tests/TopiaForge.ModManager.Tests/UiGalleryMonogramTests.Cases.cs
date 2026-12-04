namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiGalleryMonogramTests
    {
        private const string Cases = """
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using System.Text;
            using TMPro;
            using TopiaForge.ModManager;
            using TopiaForge.ModManager.Core;
            using TopiaForge.Mods;
            using TopiaForge.UiGallery.Pages;
            using UnityEngine;
            using UnityEngine.UI;

            namespace TopiaForge.Mods.UnityUi
            {
                public static class MonogramCaptureScenario
                {
                    public static Dictionary<string, string> Run(string survivalJson)
                    {
                        var survival = UiThemePackParser.Parse(Encoding.UTF8.GetBytes(survivalJson)).Value!;
                        var captures = new Dictionary<string, string>();
                        TopiaForgeTheme.HighContrast = false;
                        TopiaForgeTheme.UiScale = 1f;
                        TopiaForgeTheme.ReducedMotion = false;
                        foreach (var size in new[] { (1920, 1080), (2560, 1440) })
                        foreach (var scale in new[] { 1f, 2f })
                        foreach (var scheme in new[] { TopiaForgeScheme.Paper, TopiaForgeScheme.Hud })
                        foreach (var sampleTheme in new[] { false, true })
                        foreach (var high in new[] { false, true })
                        foreach (var reduced in new[] { false, true })
                        {
                            Screen.width = size.Item1; Screen.height = size.Item2;
                            var descriptor = sampleTheme ? survival : UiThemePackParser.Default;
                            using var host = new UiHost(new TopiaForgeUiOptions { OwnerId = "monogram-capture",
                                AccessibilityProfile = new TopiaForgeAccessibilityProfile(high, scale, reduced) });
                            var layer = host.Layer("sample", TopiaForgeLayerBand.Window, scheme, true, true);
                            host.SetSurfaceTheme(layer.Go, descriptor);
                            var panel = layer.Panel().Free().Fixed(640f, 420f);
                            panel.Rect.anchorMin = panel.Rect.anchorMax = panel.Rect.pivot = new Vector2(0f, 1f);
                            panel.Rect.sizeDelta = new Vector2(640f, 420f);
                            panel.Rect.anchoredPosition = new Vector2(20f, -20f);
                            var content = panel.Column(TopiaForgeGap.Sm, TopiaForgeGap.Md).Stretch();
                            var samples = MonogramsPage.BuildSamples(content);
                            var canvas = layer.Go.GetComponent<Canvas>()!;
                            var id = MonogramsPage.Prefix + (sampleTheme ? "survival-" : "kit-") + (scheme == TopiaForgeScheme.Hud ? "hud" : "paper");
                            var key = $"{size.Item1}x{size.Item2}/{scale}/{scheme}/{descriptor.Id}/{high}/{reduced}";
                            Canvas.ForceUpdateCanvases();
                            var fresh = Record("fresh");
                            host.SetAccessibilityProfile(new TopiaForgeAccessibilityProfile(!high, scale, reduced));
                            Canvas.ForceUpdateCanvases();
                            Record("contrast-change");
                            samples[0].Widget.SetVisible(false);
                            host.SetSurfaceTheme(layer.Go, sampleTheme ? UiThemePackParser.Default : survival);
                            Check(!Recorder().TryCaptureMonograms(id, panel.Rect, content.Rect, samples, out _), "Hidden specimens are not captured as visible paint.");
                            samples[0].Widget.SetVisible(true);
                            Canvas.ForceUpdateCanvases();
                            Record("reopened-with-theme-change");
                            host.SetSurfaceTheme(layer.Go, descriptor);
                            host.SetAccessibilityProfile(new TopiaForgeAccessibilityProfile(high, scale, reduced));
                            Canvas.ForceUpdateCanvases();
                            Check(Record("restored") == fresh, "Restoring the original theme and accessibility restores exact captured paint and geometry.");
                            if (size == (1920, 1080) && scale == 1 && scheme == TopiaForgeScheme.Paper && !sampleTheme && !high && !reduced)
                                Boundaries();
                            host.Dispose();
                            UnityEngine.Object.EndOfFrame();
                            Check(samples.All(item => item.Widget.Go == null), "The host destroys all retained native specimen widgets.");

                            UiGalleryNativeTree Recorder() => new(canvas, content.ResolvedTheme, host.EffectiveAccessibility, false, 0, "native-monograms");
                            UiTreeCapture Capture()
                            {
                                var recorder = Recorder();
                                Check(recorder.TryCaptureMonograms(id, panel.Rect, content.Rect, samples, out var capture), "The real registered specimens capture after layout.");
                                return capture!;
                            }
                            string Record(string phase)
                            {
                                var recorder = Recorder();
                                Check(recorder.TryCaptureMonograms(id, panel.Rect, content.Rect, samples, out var capture),
                                    "The native monogram sample requires recognized sliced shapes and valid registered specimens.");
                                var issues = capture!.CheckAccessibility();
                                Check(issues.Count == 0, key + "/" + phase + ": " + string.Join("; ", issues.Select(issue => issue.Path + " " + issue.Kind)));
                                Verify(capture, content.ResolvedTheme, recorder.PixelsPerUnit, samples);
                                UiGalleryCaptureJson.Save("headless", id, "solo", capture, recorder, null);
                                captures.Add(key + "/" + phase, JsonUtil.Last);
                                return JsonUtil.Last;
                            }
                            void Boundaries()
                            {
                                Check(!Recorder().TryCaptureMonograms(id + "-untrusted", panel.Rect, content.Rect, samples, out _), "Unapproved fixture IDs cannot open capture.");
                                var forged = samples.ToArray();
                                var spec = samples[0].Spec;
                                forged[0] = new MonogramsPage.Sample(new MonogramsPage.Spec(spec.Id, spec.Letter, spec.Size, spec.Tile, spec.Ink), samples[0].Widget);
                                Check(!Recorder().TryCaptureMonograms(id, panel.Rect, content.Rect, forged, out _), "A copied ID does not replace the source-owned specimen definition.");
                                var square = samples[0].Widget.Rect.Find("Square")!;
                                var fill = square.Find("Fill")!.GetComponent<Image>()!;
                                var label = square.Find("Label")!.GetComponent<TMP_Text>()!;
                                var ordinaryRing = square.Find("Ring")!.GetComponent<Image>()!;
                                var fallbackRing = samples[11].Widget.Rect.Find("Square")!.Find("Ring")!.GetComponent<Image>()!;
                                RequiredPaint(fill, "/0:palette-0-row/fill");
                                RequiredPaint(label, "/0:palette-0-row/glyph");
                                RequiredPaint(fallbackRing, "/11:inadequate/ring");
                                foreach (var image in new[] { fill, fallbackRing })
                                {
                                    image.type = Image.Type.Simple;
                                    Check(!Recorder().TryCaptureMonograms(id, panel.Rect, content.Rect, samples, out _),
                                        image == fill ? "Unsliced fill cannot imply a captured corner radius." : "Unsliced enabled ring cannot imply a captured stroke.");
                                    image.type = Image.Type.Sliced;
                                }
                                var ordinaryInk = ordinaryRing.color;
                                ordinaryRing.color = new Color(ordinaryInk.r, ordinaryInk.g, ordinaryInk.b, 0f);
                                ordinaryRing.type = Image.Type.Simple;
                                Check(!ordinaryRing.enabled && Capture().CheckAccessibility().Count == 0,
                                    "The deliberately disabled ordinary ring does not require opaque sliced paint.");
                                ordinaryRing.color = ordinaryInk;
                                ordinaryRing.type = Image.Type.Sliced;
                                label.HideGlyphQuads = true;
                                InvalidPaint("/0:palette-0-row/glyph", "A measured glyph requires at least one visible TMP quad.");
                                label.HideGlyphQuads = false;
                                Check(Capture().CheckAccessibility().Count == 0, "Restored visible opaque paint passes accessibility.");
                                var original = fill.color;
                                fill.color = new Color(.1f, .2f, .3f, 1f);
                                Check(Capture().Nodes.Single(node => node.Path == "/0:palette-0-row/fill").FillColor == Hex(fill.color), "Capture reads observed Color32 fill instead of recomputing requested paint.");
                                fill.color = original;
                                var fontSize = label.fontSize;
                                label.fontSize = 1f;
                                Check(Capture().CheckAccessibility().Any(issue => issue.Kind == UiAccessibilityIssueKind.TextSize), "Measured native text, not the requested heading size, controls readability.");
                                label.fontSize = fontSize;
                                fill.raycastTarget = true;
                                Check(Capture().CheckAccessibility().Any(issue => issue.Kind == UiAccessibilityIssueKind.InvalidLayout), "Decorative monograms may not intercept input.");
                                fill.raycastTarget = false;
                                label.text = "Unapproved native text";
                                var altered = Capture();
                                Check(altered.Nodes.All(node => !node.Text.Contains("Unapproved")) && altered.CheckAccessibility().Any(issue => issue.Kind == UiAccessibilityIssueKind.InvalidLayout),
                                    "The recorder rejects a changed literal without exporting arbitrary native text.");
                                label.text = spec.Letter;
                                var offset = fill.rectTransform.offsetMax;
                                fill.rectTransform.offsetMax = new Vector2(-4, 0);
                                Check(Math.Abs(Capture().Nodes.Single(node => node.Path == "/0:palette-0-row/fill").Width - 36f) < .01f,
                                    "Capture records actual painted geometry, including a malformed inset.");
                                fill.rectTransform.offsetMax = offset;

                                void InvalidPaint(string path, string message) => Check(Capture().CheckAccessibility().Any(issue =>
                                    issue.Path == path && issue.Kind == UiAccessibilityIssueKind.InvalidLayout), message);

                                void RequiredPaint(Graphic graphic, string path)
                                {
                                    var color = graphic.color;
                                    foreach (var alpha in new[] { 0f, .5f })
                                    {
                                        graphic.color = new Color(color.r, color.g, color.b, alpha);
                                        InvalidPaint(path, path + " requires opaque graphic paint.");
                                    }
                                    graphic.color = color;
                                    graphic.canvasRenderer.Tint = new Color(1f, 1f, 1f, .5f);
                                    InvalidPaint(path, path + " requires opaque CanvasRenderer tint.");
                                    graphic.canvasRenderer.Tint = Color.white;
                                    graphic.canvasRenderer.InheritedAlpha = .5f;
                                    InvalidPaint(path, path + " requires opaque inherited canvas alpha.");
                                    graphic.canvasRenderer.InheritedAlpha = 1f;
                                    graphic.canvasRenderer.cull = true;
                                    InvalidPaint(path, path + " requires unculled paint.");
                                    graphic.canvasRenderer.cull = false;
                                    graphic.gameObject.SetActive(false);
                                    InvalidPaint(path, path + " requires active paint.");
                                    graphic.gameObject.SetActive(true);
                                }
                            }
                        }
                        return captures;
                    }

                    private static void Verify(UiTreeCapture capture, TopiaForgeResolvedTheme theme, float pixels,
                        IReadOnlyList<MonogramsPage.Sample> samples)
                    {
                        for (var index = 0; index < samples.Count; index++)
                        {
                            var spec = samples[index].Spec;
                            var path = "/" + index + ":" + spec.Id;
                            var fill = capture.Nodes.Single(node => node.Path == path + "/fill");
                            var ring = capture.Nodes.Single(node => node.Path == path + "/ring");
                            var glyph = capture.Nodes.Single(node => node.Path == path + "/glyph");
                            Check(Math.Abs(fill.Width - spec.Size * pixels) < .01f && Math.Abs(fill.Height - spec.Size * pixels) < .01f,
                                "The observed painted square keeps its requested 36/40/72 size.");
                            Check(Math.Abs(fill.CornerRadiusPixels!.Value - (spec.Size < 56 ? 10f : 18f) * pixels) < .01f && glyph.Text == spec.Letter && glyph.State == "pass-through",
                                $"The capture preserves radius, literal case and passive input behavior: {path}, radius {fill.CornerRadiusPixels}, pixels {pixels}, text '{glyph.Text}', state '{glyph.State}'.");
                            Check(glyph.TextHeightPixels + .001f >= spec.Size * .5f * pixels && glyph.TextHeightPixels >= 18f,
                                "Every measured glyph reaches its heading target and the 1080p 18-pixel floor.");
                            var fallback = theme.HighContrast || spec.Id == "inadequate";
                            var tile = fallback ? theme.Backplate(UiPaintRole.Surface) : ColorOf(spec.Tile);
                            var ink = fallback ? theme.ForegroundOn(UiPaintRole.Surface, UiTone.Neutral) : ColorOf(spec.Ink);
                            Check(fill.FillColor == Hex(tile) && glyph.InkColor == Hex(ink), "Observed tile and ink match the C3 pair or the current scheme fallback.");
                            Check(ring.IsRendered == fallback && (!fallback || ring.InkColor == Hex(theme.BoundaryOn(UiPaintRole.Surface)) &&
                                Math.Abs(ring.BorderWidthPixels!.Value - (theme.HighContrast ? 3f : 2f) * pixels) < .01f && ring.ContrastRatio >= 3f),
                                "The fallback ring uses observed boundary paint and stays inside the square.");
                            Check(ring.X >= fill.X && ring.Y >= fill.Y && ring.X + ring.Width <= fill.X + fill.Width + .01f &&
                                ring.Y + ring.Height <= fill.Y + fill.Height + .01f, "The ring does not expand beyond its square.");
                        }
                    }
                    private static Color ColorOf(TopiaForgeRgba color) => new(color.R, color.G, color.B, color.A);
                    private static string Hex(Color color)
                    {
                        var bytes = (Color32)color;
                        return new UiThemeColor(bytes.r, bytes.g, bytes.b).ToString();
                    }
                    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
                }
            }
            """;
    }
}
