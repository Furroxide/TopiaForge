using System;
using System.Collections.Generic;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods.UnityUi;

namespace TopiaForge.UiGallery.Pages
{
    /// <summary>The loader kit's package initials, built with its shipped widget in both Gallery hosts.</summary>
    internal static class MonogramsPage
    {
        internal const string Prefix = "gallery-monograms-";
        internal static IReadOnlyList<Spec> Specs { get; } = CreateSpecs();

        internal static void Build(TopiaForgeContainer page) => BuildSamples(page);

        internal static IReadOnlyList<Sample> BuildSamples(TopiaForgeContainer page)
        {
            var samples = new List<Sample>(Specs.Count);
            for (var group = 0; group < 3; group++)
            {
                page.Label(group == 0 ? "40 point rows" : group == 1 ? "72 point heroes" : "Minimum, digit, unknown and fallback",
                    TopiaForgeTextStyle.Caption);
                var row = page.Row(TopiaForgeGap.Md);
                for (var index = group * 4; index < group * 4 + 4; index++)
                {
                    var spec = Specs[index];
                    samples.Add(new Sample(spec, row.Monogram(spec.Letter, spec.Size, spec.Tile, spec.Ink)));
                }
            }
            return samples.AsReadOnly();
        }

        internal static bool IsFixture(string id) => id == Prefix + "kit-paper" || id == Prefix + "kit-hud"
            || id == Prefix + "survival-paper" || id == Prefix + "survival-hud";

        private static IReadOnlyList<Spec> CreateSpecs()
        {
            var specs = new List<Spec>();
            foreach (var size in new[] { 40f, 72f })
                for (var palette = 0; palette < PackageMonogram.Palette.Count; palette++)
                {
                    var colors = PackageMonogram.Palette[palette];
                    specs.Add(new Spec("palette-" + palette + (size == 40f ? "-row" : "-hero"),
                        ((char)('A' + palette)).ToString(), size, Color(colors.TileArgb), Color(colors.LetterArgb)));
                }
            var first = PackageMonogram.Palette[0];
            specs.Add(new Spec("minimum", "a", 36f, Color(first.TileArgb), Color(first.LetterArgb)));
            var second = PackageMonogram.Palette[1];
            specs.Add(new Spec("digit", "7", 40f, Color(second.TileArgb), Color(second.LetterArgb)));
            var third = PackageMonogram.Palette[2];
            specs.Add(new Spec("unknown", "?", 72f, Color(third.TileArgb), Color(third.LetterArgb)));
            specs.Add(new Spec("inadequate", "x", 40f, new TopiaForgeRgba(1f, 1f, 1f), new TopiaForgeRgba(1f, 1f, 1f)));
            return specs.AsReadOnly();
        }

        private static TopiaForgeRgba Color(uint argb) => new TopiaForgeRgba(
            ((argb >> 16) & 255) / 255f, ((argb >> 8) & 255) / 255f, (argb & 255) / 255f);

        internal sealed class Spec
        {
            internal Spec(string id, string letter, float size, TopiaForgeRgba tile, TopiaForgeRgba ink)
            { Id = id; Letter = letter; Size = size; Tile = tile; Ink = ink; }
            internal string Id { get; }
            internal string Letter { get; }
            internal float Size { get; }
            internal TopiaForgeRgba Tile { get; }
            internal TopiaForgeRgba Ink { get; }
        }

        internal readonly struct Sample
        {
            internal Sample(Spec spec, TopiaForgeWidget widget) { Spec = spec; Widget = widget; }
            internal Spec Spec { get; }
            internal TopiaForgeWidget Widget { get; }
        }
    }
}
