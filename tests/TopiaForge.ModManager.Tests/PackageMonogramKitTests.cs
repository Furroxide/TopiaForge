using System;
using System.Reflection;

namespace TopiaForge.ModManager.Tests
{
    internal static class PackageMonogramKitTests
    {
        internal static void Run()
        {
            var assembly = FrontDoorViewKitTests.CompileMonogramFixture(Array.Empty<string>(), Scenario);
            var test = assembly.GetType("TopiaForge.Mods.UnityUi.FrontDoorKitScenario")!.GetMethod("Monograms")!;
            ((Action)test.CreateDelegate(typeof(Action)))();
            Console.WriteLine("PackageMonogramKitTests passed (real widget, label, themes, typography, validation and lifetime).");
        }

        private const string Scenario = """
            using System;
            using System.Linq;
            using System.Reflection;
            using TMPro;
            using TopiaForge.Mods;
            using TopiaForge.ModManager.Core;
            using UnityEngine;
            using UnityEngine.UI;
            namespace TopiaForge.Mods.UnityUi
            {
                public static partial class FrontDoorKitScenario
                {
                    public static void Monograms()
                    {
                        Frame(); Canvas.ForceUpdateCanvases();
                        TopiaForgeLabel.Made.Clear();
                        using var host = Host();
                        var parent = host.Layer("monograms", TopiaForgeLayerBand.Window, TopiaForgeScheme.Paper, false);
                        var black = TopiaForgeRgba.Hex(0);
                        var white = TopiaForgeRgba.Hex(0xffffff);
                        void Reject<T>(Action action, string message) where T : Exception
                        {
                            var children = parent.Rect.childCount;
                            var widgets = Field<System.Collections.Generic.List<TopiaForgeWidget>>(host, "widgets");
                            var count = widgets.Count;
                            try { action(); throw new InvalidOperationException(message); }
                            catch (T) { }
                            Require(children == parent.Rect.childCount && count == widgets.Count, "validation precedes child and theme allocation");
                        }
                        Reject<ArgumentNullException>(() => parent.Monogram(null!, 40, black, white), "null glyph rejected");
                        foreach (var glyph in new[] { "", "AB", " ", "<", "é", "\ud800", "\n" })
                            Reject<ArgumentException>(() => parent.Monogram(glyph, 40, black, white), "single ASCII glyph contract");
                        foreach (var size in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -1, 0, 35.999f })
                            Reject<ArgumentOutOfRangeException>(() => parent.Monogram("A", size, black, white), "minimum finite slot");
                        foreach (var color in new[] { new TopiaForgeRgba(float.NaN, 0, 0), new TopiaForgeRgba(0, float.PositiveInfinity, 0),
                            new TopiaForgeRgba(0, 0, -0.01f), new TopiaForgeRgba(1.01f, 0, 0), new TopiaForgeRgba(0, 0, 0, 0.9f),
                            new TopiaForgeRgba(0, 0, 0, float.NaN), new TopiaForgeRgba(0, 0, 0, float.PositiveInfinity) })
                        {
                            Reject<ArgumentOutOfRangeException>(() => parent.Monogram("A", 40, color, white), "invalid tile refused");
                            Reject<ArgumentOutOfRangeException>(() => parent.Monogram("A", 40, black, color), "invalid ink refused");
                        }
                        foreach (var scheme in new[] { TopiaForgeScheme.Paper, TopiaForgeScheme.Hud })
                        foreach (var scale in new[] { 1f, 2f })
                        {
                            var root = host.Layer("palette", TopiaForgeLayerBand.Window, scheme, false);
                            foreach (var colors in PackageMonogram.Palette)
                            foreach (var size in new[] { 36f, 40f, 55f, 56f, 72f })
                            {
                                var tile = TopiaForgeRgba.Hex(colors.TileArgb & 0xffffff);
                                var ink = TopiaForgeRgba.Hex(colors.LetterArgb & 0xffffff);
                                host.SetAccessibilityProfile(new TopiaForgeAccessibilityProfile(uiScale: scale));
                                var widget = root.Monogram("g", size, tile, ink);
                                Require(widget is not TopiaForgeContainer, "fixed content has no container API");
                                Frame(); Canvas.ForceUpdateCanvases();
                                Require(Box(widget.Go).Width == size && Box(widget.Go).Height == size, "free-layer monogram has actual fixed bounds");
                                var native = (TopiaForgeMonogram)widget;
                                var fill = Image(widget, "Fill"); var ring = Image(widget, "Ring");
                                var label = TopiaForgeLabel.Made.Single(value => value.Rect.IsChildOf(widget.Rect));
                                var text = label.Go.GetComponent<TextMeshProUGUI>();
                                var layout = widget.Go.GetComponent<LayoutElement>();
                                Require(layout.minWidth == size && layout.preferredWidth == size && layout.minHeight == size
                                    && layout.preferredHeight == size && layout.flexibleWidth == 0 && layout.flexibleHeight == 0, "fixed square geometry");
                                Require(fill.sprite!.Radius == (size < 56 ? 10 : 18), "monogram radius split");
                                Require(text.text == "g" && !text.richText && !text.parseCtrlCharacters && text.textWrappingMode == TextWrappingModes.NoWrap
                                    && text.alignment == TextAlignmentOptions.Center && !text.enableAutoSizing && (text.fontStyle & FontStyles.UpperCase) == 0, "literal case and centered plain single line");
                                Require(text.fontSize == size / 2 && !fill.raycastTarget && !ring.raycastTarget && !text.raycastTarget, "half-size heading and decorative graphics");
                                Require(Color(fill.color) == tile && Color(text.color) == ink && !ring.enabled, "exact ordinary C3 pair");
                                widget.SetShown(false);
                                host.SetAccessibilityProfile(new TopiaForgeAccessibilityProfile(highContrast: true, uiScale: scale));
                                widget.SetShown(true);
                                var high = widget.ResolvedTheme;
                                Require(fill.color == high.Backplate(UiPaintRole.Surface) && text.color == high.ForegroundOn(UiPaintRole.Surface)
                                    && ring.color == high.BoundaryOn(UiPaintRole.Surface) && ring.enabled && ring.sprite!.Thickness == 3,
                                    "high contrast reapplies scheme paint while hidden");
                                Require(TopiaForgeContrast.Ratio(Color(fill.color), Color(text.color)) >= 7 && text.fontSize == size / 2 && text.text == "g",
                                    "high contrast and typography survive theme walk");
                                var profile = new TopiaForgeAccessibilityProfile(uiScale: scale);
                                host.SetAccessibilityProfile(profile);
                                Require(Color(fill.color) == tile && Color(text.color) == ink && !ring.enabled, "ordinary palette restored");
                                var theme = widget.ResolvedTheme;
                                for (var index = 0; index < 10; index++) { native.ApplyTheme(theme); label.ApplyTheme(theme); host.SetAccessibilityProfile(profile); }
                                var before = GC.GetAllocatedBytesForCurrentThread();
                                for (var index = 0; index < 1000; index++) { native.ApplyTheme(theme); label.ApplyTheme(theme); host.SetAccessibilityProfile(profile); }
                                Require(GC.GetAllocatedBytesForCurrentThread() == before, "settled monogram application allocates zero bytes");
                                var face = text.font!.faceInfo;
                                text.font.faceInfo = new TMP_FontAsset.Face(2, 1, 0, 1);
                                label.ApplyTheme(theme);
                                Require(text.fontSize == size, "heading uses actual font metrics");
                                text.font.faceInfo = face;
                                widget.Destroy(); Frame(); Canvas.ForceUpdateCanvases();
                                Require(widget.Go == null && label.Go == null, "monogram children released with widget");
                            }
                            var inadequate = (TopiaForgeMonogram)root.Monogram("?", 40, white, white);
                            var ordinary = inadequate.ResolvedTheme;
                            Require(Image(inadequate, "Ring").enabled && Image(inadequate, "Fill").color == ordinary.Backplate(UiPaintRole.Surface),
                                "inadequate normal pair falls back");
                            var invalid = new TopiaForgeResolvedTheme(scheme, black, false, 1);
                            typeof(TopiaForgeResolvedTheme).GetField("<Surface>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(invalid, UnityEngine.Color.white);
                            typeof(TopiaForgeResolvedTheme).GetField("<Text>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(invalid, UnityEngine.Color.white);
                            inadequate.ApplyTheme(invalid);
                            var safe = UiThemePackParser.Default.SelectScheme(scheme == TopiaForgeScheme.Hud, true);
                            var safeFill = safe.GetPair(UiPaintRole.Surface).Fill;
                            var safeInk = safe.ResolveForeground(UiTone.Neutral, UiPaintRole.Surface);
                            var drawn = TopiaForgeLabel.Made.Single(value => value.Rect.IsChildOf(inadequate.Rect)).Color;
                            Require(Color(Image(inadequate, "Fill").color) == new TopiaForgeRgba(safeFill.R / 255f, safeFill.G / 255f, safeFill.B / 255f)
                                && Color(drawn) == new TopiaForgeRgba(safeInk.R / 255f, safeInk.G / 255f, safeInk.B / 255f)
                                && Image(inadequate, "Ring").sprite!.Thickness == 3, "invalid resolved paint uses built-in high-contrast fallback");
                            root.Destroy(); Frame(); Canvas.ForceUpdateCanvases();
                        }
                        foreach (var glyph in new[] { "A", "z", "5", "?" }) parent.Monogram(glyph, 36, black, white);
                        host.Clear(parent); Frame(); Canvas.ForceUpdateCanvases();
                        Require(parent.Rect.childCount == 0, "parent clear releases every monogram");
                        host.SetAccessibilityProfile(new TopiaForgeAccessibilityProfile());
                        var normalFace = TopiaForgeFonts.Font.faceInfo;
                        TopiaForgeFonts.Font.faceInfo = new TMP_FontAsset.Face(1000, 1250, 0, 1);
                        var large = parent.Monogram("A", 1e37f, black, white);
                        var largeText = TopiaForgeLabel.Made.Single(value => value.Rect.IsChildOf(large.Rect)).Go.GetComponent<TextMeshProUGUI>();
                        Require(float.IsFinite(largeText.fontSize) && Math.Abs(largeText.fontSize / 4e36f - 1f) < 0.00001f,
                            "large finite reference size keeps finite accurate font metrics");
                        large.Destroy();
                        TopiaForgeFonts.Font.faceInfo = new TMP_FontAsset.Face(1000, 1, 0, 1);
                        large = parent.Monogram("A", float.MaxValue, black, white);
                        largeText = TopiaForgeLabel.Made.Single(value => value.Rect.IsChildOf(large.Rect)).Go.GetComponent<TextMeshProUGUI>();
                        Require(largeText.fontSize == float.MaxValue, "unrepresentable font size is bounded to a finite float");
                        large.Destroy(); Frame(); Canvas.ForceUpdateCanvases();
                        TopiaForgeFonts.Font.faceInfo = normalFace;
                        var near = parent.Monogram("Q", 40, white, new TopiaForgeRgba(0.465f, 0.465f, 0.465f));
                        Require(Image(near, "Ring").enabled, "contrast checks quantized paint, not the adequate unrounded pair");
                        near.Destroy(); Frame(); Canvas.ForceUpdateCanvases();
                        foreach (var size in new[] { 36f, 40f, 72f })
                        foreach (var vertical in new[] { false, true })
                        foreach (var expand in new[] { false, true })
                        {
                            var group = vertical ? parent.Column(TopiaForgeGap.Sm, expandChildWidth: expand)
                                : parent.Row(TopiaForgeGap.Sm, expandChildWidth: expand);
                            group.Size(300, 180);
                            var item = group.Monogram("7", size, black, white);
                            var sibling = group.Label("Next");
                            Frame(); Canvas.ForceUpdateCanvases();
                            var slot = Box(item.Go);
                            var paint = Box(Image(item, "Fill").gameObject);
                            Require(paint.Width == size && paint.Height == size && Same(paint.Left, slot.Left) && Same(paint.Top, slot.Top),
                                "painted square stays fixed under layout expansion");
                            Require(!expand || slot.Width > size, "expanding parent really expands the outer slot");
                            Require(vertical ? Box(sibling.Go).Top >= slot.Top + size : Box(sibling.Go).Left >= slot.Left + slot.Width,
                                "monogram layout preserves following siblings: " + size + "/" + vertical + "/" + expand + " slot=" + Show(slot) + " sibling=" + Show(Box(sibling.Go)));
                            group.Destroy(); Frame(); Canvas.ForceUpdateCanvases();
                        }
                    }
                    private static Image Image(TopiaForgeWidget widget, string name) => Tree(widget.Go).Single(go => go.name == name).GetComponent<Image>();
                    private static TopiaForgeRgba Color(UnityEngine.Color color)
                    {
                        var bytes = (Color32)color;
                        return new TopiaForgeRgba(bytes.r / 255f, bytes.g / 255f, bytes.b / 255f, bytes.a / 255f);
                    }
                }
            }
            """;
    }
}
