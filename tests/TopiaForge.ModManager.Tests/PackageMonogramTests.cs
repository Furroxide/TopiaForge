using System;
using System.Globalization;
using System.IO;
using System.Text.Json;
using TopiaForge.ModManager.Core;

namespace TopiaForge.ModManager.Tests
{
    internal static class PackageMonogramTests
    {
        internal static void Run()
        {
            using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(Program.FindRepoRoot(), "tests", "fixtures", "package-icons", "monograms.json")));
            var data = fixture.RootElement;
            Check(data.GetProperty("schemaVersion").GetInt32() == 1, "fixture schema");
            var palette = data.GetProperty("palette");
            Check(palette.GetArrayLength() == PackageMonogram.Palette.Count && palette.GetArrayLength() == 4, "palette count");
            for (var i = 0; i < palette.GetArrayLength(); i++)
            {
                uint Argb(string key) => 0xFF000000 | uint.Parse(palette[i].GetProperty(key).GetString()!.Substring(1), NumberStyles.HexNumber);
                Check(PackageMonogram.Palette[i].TileArgb == Argb("tile") && PackageMonogram.Palette[i].LetterArgb == Argb("letter"), "palette " + i);
            }
            // The final palette uses only two hash bits: ASCII case differs by 32, so a four-colour fixture alone
            // cannot detect a missing fold. Pin that required normalization independently of the visible palette.
            var source = File.ReadAllText(Path.Combine(Program.FindRepoRoot(), "src", "TopiaForge.ModManager.Core", "PackageMonogram.cs"));
            Check(source.Contains("folded[i] >= 'A' && folded[i] <= 'Z'", StringComparison.Ordinal)
                && source.Contains("folded[i] = (char)(folded[i] + 32)", StringComparison.Ordinal), "ASCII-only hash folding");
            var count = 0;
            foreach (var item in data.GetProperty("cases").EnumerateArray())
            {
                var result = PackageMonogram.Of(item.GetProperty("displayName").GetString(), item.GetProperty("packageId").GetString()!);
                Check(result.Letter == item.GetProperty("letter").GetString(), item.GetProperty("id") + " letter");
                Check(result.PaletteIndex == item.GetProperty("paletteIndex").GetInt32(), item.GetProperty("id") + " colour");
                Check(result.Colors.TileArgb == PackageMonogram.Palette[result.PaletteIndex].TileArgb, "colour accessor");
                count++;
            }
            Check(count == 18, "all shared cases");
            Check(PackageMonogram.Of("Name", "example.é").PaletteIndex == 1, "UTF-8 hash bytes");
            Check(PackageMonogram.Of(null, "...").Letter == "?", "null name, invalid id fallback");
            Check(PackageMonogram.Of("\u0085\u1680\u2000\u200A\u2028\u2029\u202F\u205F\u3000\uFEFFz", "a.b").Letter == "Z", "all whitespace");
            Console.WriteLine("PackageMonogramTests passed (18 shared cases and palette).");
        }
        private static void Check(bool value, string what) { if (!value) throw new InvalidOperationException(what); }
    }
}
