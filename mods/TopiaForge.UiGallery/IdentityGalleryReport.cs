using System;
using System.Collections.Generic;
using System.Globalization;
using TopiaForge.Mods.UnityUi;
using TopiaForge.UiGallery.Pages;
using UnityEngine;

namespace TopiaForge.UiGallery
{
    /// <summary>The Gallery's color-vision report. It displays the measured RGB as a sample inside the kit's chrome.</summary>
    internal sealed class IdentityGalleryReport
    {
        private const float NameWidth = 176f;
        private const float ColumnWidth = 132f;
        private const float SwatchWidth = 40f;
        private const float SwatchHeight = 24f;
        private readonly UiHost host;
        private readonly TopiaForgeWindow window;
        private readonly List<(TopiaForgeImage Image, Color Color)> swatches = new List<(TopiaForgeImage, Color)>();

        internal IdentityGalleryReport(UiHost host, TopiaForgeScheme scheme, bool sample, Action showSwatches, Action showFallback)
        {
            this.host = host;
            var name = sample ? "Survival" : "Kit";
            var id = "gallery-palette-report-" + scheme.ToString().ToLowerInvariant() + "-" + name.ToLowerInvariant();
            window = host.Window(id, name + " identity palette", width: 820f, height: 560f, scheme: scheme, persistent: true);
            var controls = window.Content.Row(TopiaForgeGap.Sm);
            controls.Button("Swatches and mask", showSwatches, TopiaForgeButtonStyle.Outline);
            controls.Button("Palette change", showFallback, TopiaForgeButtonStyle.Outline);
            var scroll = window.Content.Scroll(TopiaForgeGap.Sm, TopiaForgeGap.Sm);
            scroll.Flex(1f, 1f);
            var body = scroll.Content;
            var palette = IdentityGalleryPalette.For(sample);
            body.SectionHeader("Color vision");
            Header(body, "Identity");
            var names = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var identity in palette.Entries)
            {
                names.Add(identity.Id, identity.Name);
                var row = body.Row(TopiaForgeGap.Sm);
                row.Label(identity.Number.ToString(CultureInfo.InvariantCulture) + "  " + identity.Name, TopiaForgeTextStyle.Label)
                    .FixedWidth(NameWidth).NoWrap();
                Sample(row, identity.Normal);
                Sample(row, identity.Protanopia);
                Sample(row, identity.Deuteranopia);
                Sample(row, identity.Tritanopia);
            }

            body.SectionHeader("Pair separation · ΔE00");
            Header(body, "Identity pair");
            foreach (var pair in palette.Pairs)
            {
                var row = body.Row(TopiaForgeGap.Sm);
                var description = names[pair.FirstId] + " / " + names[pair.SecondId];
                row.Label(description, TopiaForgeTextStyle.Label).FixedWidth(NameWidth).NoWrap();
                Distance(row, pair.Normal, false);
                Distance(row, pair.Protanopia, pair.IsWeak && pair.Protanopia < 10d);
                Distance(row, pair.Deuteranopia, pair.IsWeak && pair.Deuteranopia < 10d);
                Distance(row, pair.Tritanopia, pair.IsWeak && pair.Tritanopia < 10d);
            }

            RefreshSwatches();
        }

        internal bool IsOpen => window.IsOpen;
        internal void Show()
        {
            RefreshSwatches();
            window.Show();
        }

        internal void Close() => window.Close();

        internal void RefreshSwatches()
        {
            var border = host.AccessibilityProfile.HighContrast || TopiaForgeTheme.HighContrast ? 3f : 2f;
            foreach (var (sample, color) in swatches)
            {
                if (sample.Go == null) continue;
                sample.SetRect(border, border, SwatchWidth - border * 2f, SwatchHeight - border * 2f);
                // Keep the comparison datum exact while the kit refreshes the surrounding colors.
                sample.Image.color = color;
            }
        }

        private static void Header(TopiaForgeContainer body, string first)
        {
            var row = body.Row(TopiaForgeGap.Sm);
            row.Label(first, TopiaForgeTextStyle.Label).FixedWidth(NameWidth);
            row.Label("Normal", TopiaForgeTextStyle.Label).FixedWidth(ColumnWidth);
            row.Label("Protanopia", TopiaForgeTextStyle.Label).FixedWidth(ColumnWidth);
            row.Label("Deuteranopia", TopiaForgeTextStyle.Label).FixedWidth(ColumnWidth);
            row.Label("Tritanopia", TopiaForgeTextStyle.Label).FixedWidth(ColumnWidth);
        }

        private void Sample(TopiaForgeContainer row, int rgb)
        {
            var cell = row.Row(TopiaForgeGap.Sm).FixedWidth(ColumnWidth);
            var stack = cell.Stack("Swatch").Fixed(SwatchWidth, SwatchHeight);
            stack.FreeImage("Swatch boundary").SetRect(0f, 0f, SwatchWidth, SwatchHeight);
            var sample = stack.FreeImage("Compared color");
            var color = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, byte.MaxValue);
            swatches.Add((sample, color));
            cell.Label("#" + rgb.ToString("X6", CultureInfo.InvariantCulture), TopiaForgeTextStyle.Mono).NoWrap();
        }

        private static void Distance(TopiaForgeContainer row, double value, bool weak)
        {
            var text = value.ToString("F2", CultureInfo.InvariantCulture);
            row.Label(weak ? text + " Weak" : text, TopiaForgeTextStyle.Mono).FixedWidth(ColumnWidth).NoWrap();
        }
    }
}
