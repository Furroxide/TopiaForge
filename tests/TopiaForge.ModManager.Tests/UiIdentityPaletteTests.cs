using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods;

namespace TopiaForge.ModManager.Tests
{
    internal static class UiIdentityPaletteTests
    {
        internal static void Run()
        {
            SharmaReferencePairs();
            SimulationClipsBeforeLab();
            RejectsInsufficientSeparation();
            KitPaletteMatchesTheApprovedData();
            WeakPairsAreReportedWithoutRefusingAPalette();
            IdentityFieldsAreClosedAndBounded();
            VersionsAndCanonicalDigestsFollowTheAuthoredSection();
            SettledLookupsAllocateNothing();
        }

        private static void RejectsInsufficientSeparation()
        {
            // Each pair fails exactly one check. All other distances clear their thresholds.
            foreach (var pair in new[]
            {
                (First: "#3EB71E", Second: "#14E630", Vision: "normal vision"),
                (First: "#3EB71E", Second: "#FF9D3F", Vision: "protanopia"),
                (First: "#3EB71E", Second: "#E5803A", Vision: "deuteranopia"),
                (First: "#E73268", Second: "#E15A41", Vision: "tritanopia"),
            })
            {
                var result = ReadList(Entry("first", "First", 1, pair.First, "solid"),
                    Entry("second", "Second", 2, pair.Second, "stripes"));
                Check(result.ErrorCode == ModErrorCode.InvalidArgument &&
                    result.ErrorMessage.StartsWith("$.identities:", StringComparison.Ordinal) &&
                    result.ErrorMessage.Contains("'first' and 'second'", StringComparison.Ordinal) &&
                    result.ErrorMessage.Contains(pair.Vision, StringComparison.Ordinal),
                    "The parser must reject the pair in " + pair.Vision + " and name both identities.");
            }
        }

        private static void SharmaReferencePairs()
        {
            // Sharma, Wu and Dalal supplementary data to https://doi.org/10.1002/col.20070.
            // https://hajim.rochester.edu/ece/sites/gsharma/ciede2000/
            var reference = new (UiIdentityLab First, UiIdentityLab Second, double Expected)[]
            {
                (new(50, 2.6772, -79.7751), new(50, 0, -82.7485), 2.0425),
                (new(50, 3.1571, -77.2803), new(50, 0, -82.7485), 2.8615),
                (new(50, 2.8361, -74.0200), new(50, 0, -82.7485), 3.4412),
                (new(50, -1.3802, -84.2814), new(50, 0, -82.7485), 1.0000),
                (new(50, -1.1848, -84.8006), new(50, 0, -82.7485), 1.0000),
                (new(50, -0.9009, -85.5211), new(50, 0, -82.7485), 1.0000),
                (new(50, 0, 0), new(50, -1, 2), 2.3669),
                (new(50, -1, 2), new(50, 0, 0), 2.3669),
                (new(50, 2.4900, -0.0010), new(50, -2.4900, 0.0009), 7.1792),
                (new(50, 2.4900, -0.0010), new(50, -2.4900, 0.0010), 7.1792),
                (new(50, 2.4900, -0.0010), new(50, -2.4900, 0.0011), 7.2195),
                (new(50, 2.4900, -0.0010), new(50, -2.4900, 0.0012), 7.2195),
                (new(50, -0.0010, 2.4900), new(50, 0.0009, -2.4900), 4.8045),
                (new(50, -0.0010, 2.4900), new(50, 0.0010, -2.4900), 4.8045),
                (new(50, -0.0010, 2.4900), new(50, 0.0011, -2.4900), 4.7461),
                (new(50, 2.5000, 0), new(50, 0, -2.5000), 4.3065),
                (new(50, 2.5000, 0), new(73, 25, -18), 27.1492),
                (new(50, 2.5000, 0), new(61, -5, 29), 22.8977),
                (new(50, 2.5000, 0), new(56, -27, -3), 31.9030),
                (new(50, 2.5000, 0), new(58, 24, 15), 19.4535),
                (new(50, 2.5000, 0), new(50, 3.1736, 0.5854), 1.0000),
                (new(50, 2.5000, 0), new(50, 3.2972, 0), 1.0000),
                (new(50, 2.5000, 0), new(50, 1.8634, 0.5757), 1.0000),
                (new(50, 2.5000, 0), new(50, 3.2592, 0.3350), 1.0000),
                (new(60.2574, -34.0099, 36.2677), new(60.4626, -34.1751, 39.4387), 1.2644),
                (new(63.0109, -31.0961, -5.8663), new(62.8187, -29.7946, -4.0864), 1.2630),
                (new(61.2901, 3.7196, -5.3901), new(61.4292, 2.2480, -4.9620), 1.8731),
                (new(35.0831, -44.1164, 3.7933), new(35.0232, -40.0716, 1.5901), 1.8645),
                (new(22.7233, 20.0904, -46.6940), new(23.0331, 14.9730, -42.5619), 2.0373),
                (new(36.4612, 47.8580, 18.3852), new(36.2715, 50.5065, 21.2231), 1.4146),
                (new(90.8027, -2.0831, 1.4410), new(91.1528, -1.6435, 0.0447), 1.4441),
                (new(90.9257, -0.5406, -0.9208), new(88.6381, -0.8985, -0.7239), 1.5381),
                (new(6.7747, -0.2908, -2.4247), new(5.8714, -0.0985, -2.2286), 0.6377),
                (new(2.0776, 0.0795, -1.1350), new(0.9033, -0.0636, -0.5514), 0.9082),
            };
            for (var index = 0; index < reference.Length; index++)
            {
                var (first, second, expected) = reference[index];
                Near(UiIdentityColorDifference.Distance(first, second), expected, 0.00005d, "Sharma pair " + (index + 1));
                Near(UiIdentityColorDifference.Distance(second, first), expected, 0.00005d, "Reversed Sharma pair " + (index + 1));
            }
        }

        private static void SimulationClipsBeforeLab()
        {
            // The severity-1 tritanopia red column projects to (1.255528, -0.078411, 0.004733).
            var sample = UiIdentityColorDifference.Sample(new UiThemeColor(255, 0, 0), UiIdentityVision.Tritanopia);
            Near(sample.Lab.Lightness, 53.2778468146d, 1e-8d, "Clipped tritanopia lightness");
            Near(sample.Lab.A, 80.1938342749d, 1e-8d, "Clipped tritanopia a");
            Near(sample.Lab.B, 63.4995247205d, 1e-8d, "Clipped tritanopia b");
            Check(sample.Color.Equals(new UiThemeColor(255, 0, 15)),
                "The simulated display swatch encodes its clipped linear RGB channels.");
        }

        private static void KitPaletteMatchesTheApprovedData()
        {
            var defaults = UiThemePackParser.Default;
            var palette = defaults.Identities;
            Check(defaults.MinimumWireVersion == UiWireCodec.FoundationContractVersion &&
                Convert.ToHexString(defaults.Digest.Span) == "4602CE2902CF9C95898AEA57EDFD9E9293DD563941CBF191240C299393D89E3A",
                "The embedded identity palette preserves the legacy kit fingerprint and version.");
            Check(palette.Entries.Select(entry => entry.Id)
                    .SequenceEqual(new[] { "orange", "sky", "green", "yellow", "blue", "vermilion", "purple" }) &&
                palette.Entries.Select(entry => entry.Name)
                    .SequenceEqual(new[] { "Orange", "Sky", "Green", "Yellow", "Blue", "Vermilion", "Purple" }) &&
                palette.Entries.Select(entry => entry.Number).SequenceEqual(Enumerable.Range(1, 7)) &&
                palette.Entries.Select(entry => entry.Color.ToString())
                    .SequenceEqual(new[] { "#E69F00", "#56B4E9", "#009E73", "#F0E442", "#0072B2", "#D55E00", "#CC79A7" }) &&
                palette.Entries.Select(entry => entry.Pattern).SequenceEqual(new[]
                {
                    UiIdentityPattern.Solid, UiIdentityPattern.Stripes, UiIdentityPattern.Dots, UiIdentityPattern.Grid,
                    UiIdentityPattern.Chevrons, UiIdentityPattern.Rings, UiIdentityPattern.Triangles,
                }),
                "The embedded identities keep their approved names, numbers, colors and distinct patterns.");
            Check(palette.Pairs.Count == 21 && palette.WeakPairs.Count == 0,
                "The approved palette reports every pair and has no weak simulation pairs.");
            Near(palette.Pairs.Min(pair => pair.Normal), 21.7239d, 0.00005d, "Default normal separation");
            Near(palette.Pairs.Min(pair => pair.Protanopia), 12.2458d, 0.00005d, "Default protanopia separation");
            Near(palette.Pairs.Min(pair => pair.Deuteranopia), 11.6051d, 0.00005d, "Default deuteranopia separation");
            Near(palette.Pairs.Min(pair => pair.Tritanopia), 10.8686d, 0.00005d, "Default tritanopia separation");

            Check(palette.TryGet("yellow", out var yellow) && palette.TryGet("blue", out var blue) &&
                yellow.PatternInk.Equals(new UiThemeColor(0, 0, 0)) &&
                blue.PatternInk.Equals(new UiThemeColor(255, 255, 255)) &&
                UiThemeColors.Contrast(yellow.Color, yellow.PatternInk) >= 4.5d &&
                UiThemeColors.Contrast(blue.Color, blue.PatternInk) >= 4.5d &&
                yellow.GetColor(UiIdentityVision.Normal).Equals(yellow.Color) &&
                !yellow.GetColor(UiIdentityVision.Deuteranopia).Equals(yellow.Color) &&
                !palette.TryGet("Yellow", out _), "Swatches expose exact ordinal IDs, contrast ink and simulated colors.");
        }

        private static void WeakPairsAreReportedWithoutRefusingAPalette()
        {
            var descriptor = Require(ReadList(Entry("mist", "Mist", 1, "#999999", "grid"),
                Entry("violet", "Violet", 2, "#CC79A7", "triangles")));
            var palette = descriptor.Identities;
            Check(palette.WeakPairs.Count == 1, "Passing pairs below 10 in a simulation appear in the weak-pair report.");
            var weak = palette.WeakPairs[0];
            Check(weak.FirstId == "mist" && weak.SecondId == "violet" && weak.Normal >= 15d &&
                weak.Protanopia >= 10d && weak.Tritanopia >= 10d && weak.Deuteranopia is >= 5d and < 10d,
                "A passing weak pair stays visible with both IDs and its simulation distances.");
            Near(weak.Deuteranopia, 6.1663d, 0.00005d, "Mist and Violet in deuteranopia");

            var catalogue = new AdmittedUiCatalogue(null, new Dictionary<string, UiThemeDescriptor>
            {
                [descriptor.Id] = descriptor,
                [UiThemePackParser.Default.Id] = UiThemePackParser.Default,
            });
            var messages = new List<string>();
            catalogue.ReportWeakIdentityPairs(messages.Add);
            Check(messages.Count == 1 && messages[0].Contains("'mist' and 'violet'", StringComparison.Ordinal) &&
                messages[0].Contains("6.1663 in deuteranopia", StringComparison.Ordinal) &&
                messages[0].Contains("'" + descriptor.Id + "'", StringComparison.Ordinal),
                "The package report lists only passing weak pairs with both identities and invariant simulation distances.");
        }

        private static void IdentityFieldsAreClosedAndBounded()
        {
            const string first = """{"id":"first","name":"Alpha","number":1,"color":"#999999","pattern":"solid"}""";
            const string second = """{"id":"second","name":"Beta","number":2,"color":"#CC79A7","pattern":"stripes"}""";
            Bad(ReadList(first, second.Replace("\"second\"", "\"first\"", StringComparison.Ordinal)), "$.identities[1].id");
            Bad(ReadList(first, second.Replace("Beta", "aLpHa", StringComparison.Ordinal)), "$.identities[1].name");
            Bad(ReadList(first, second.Replace(":2", ":1", StringComparison.Ordinal)), "$.identities[1].number");
            Bad(ReadList(first, second.Replace("stripes", "solid", StringComparison.Ordinal)), "$.identities[1].pattern");
            Bad(ReadList(second.Replace("stripes", "Stripe", StringComparison.Ordinal)), "$.identities[0].pattern");
            Bad(ReadList(second.Replace("\"second\"", "\"topiaforge.demo\"", StringComparison.Ordinal)), "$.identities[0].id");
            Bad(ReadList(second.Replace("Beta", "   ", StringComparison.Ordinal)), "$.identities[0].name");
            Bad(ReadList(second.Replace("Beta", "12345678901234567", StringComparison.Ordinal)), "$.identities[0].name");
            Bad(ReadList(second.Replace("Beta", @"Line\nbreak", StringComparison.Ordinal)), "$.identities[0].name");
            Bad(ReadList(second.Replace("Beta", @"Re\u202Eorder", StringComparison.Ordinal)), "$.identities[0].name");
            Bad(ReadList(second.Replace(":2", ":1.5", StringComparison.Ordinal)), "$.identities[0].number");
            Bad(ReadList(second.Replace(":2", ":100", StringComparison.Ordinal)), "$.identities[0].number");
            Bad(ReadList(second.Replace("#CC79A7", "#CC79A7FF", StringComparison.Ordinal)), "$.identities[0].color");
            Bad(ReadList(second.Replace("\"pattern\"", "\"extra\"", StringComparison.Ordinal)), "$.identities[0]");
            Bad(Read("\"identities\":null"), "$.identities");
            Check(ReadList(Enumerable.Repeat(first, 13).ToArray()).ErrorCode == ModErrorCode.RateLimited,
                "The palette rejects excess entries before validating individual identities.");

            var patterns = new[] { "solid", "stripes", "backslash", "dots", "grid", "checks",
                "chevrons", "waves", "rings", "triangles", "crosses", "diamonds" };
            for (var index = 0; index < patterns.Length; index++)
            {
                var entry = Require(ReadList(Entry("display", "<b>Sky</b>", 99, "#56B4E9", patterns[index]))).Identities.Entries.Single();
                Check((int)entry.Pattern == index && entry.Name == "<b>Sky</b>" && entry.Number == 99,
                    "Every closed pattern is parsed and the name remains plain data.");
            }
        }

        private static void VersionsAndCanonicalDigestsFollowTheAuthoredSection()
        {
            var inherited = Require(Read());
            var explicitEmpty = Require(ReadList());
            Check(ReferenceEquals(inherited.Identities, UiThemePackParser.Default.Identities) &&
                inherited.MinimumWireVersion == UiWireCodec.FoundationContractVersion &&
                explicitEmpty.MinimumWireVersion == UiWireCodec.IdentityContractVersion &&
                explicitEmpty.Identities.Entries.Count == 0 && !explicitEmpty.Digest.Span.SequenceEqual(inherited.Digest.Span),
                "An authored section requires v4 and replaces inheritance even when the array is empty.");

            var first = Entry("mist", "Mist", 1, "#999999", "grid");
            var second = Entry("violet", "Violet", 2, "#CC79A7", "triangles");
            var authored = Require(ReadList(first, second));
            var lowerHex = Require(ReadList(first, second.Replace("#CC79A7", "#cc79a7", StringComparison.Ordinal)));
            var reordered = Require(ReadList(second, first));
            Check(authored.MinimumWireVersion == UiWireCodec.IdentityContractVersion &&
                authored.Digest.Span.SequenceEqual(lowerHex.Digest.Span) &&
                !authored.Digest.Span.SequenceEqual(reordered.Digest.Span) && reordered.Identities.Entries[0].Id == "violet",
                "Canonical palette colors normalize while the authored identity array order is preserved.");
            foreach (var changed in new[]
            {
                Entry("purple", "Violet", 2, "#CC79A7", "triangles"),
                Entry("violet", "Lilac", 2, "#CC79A7", "triangles"),
                Entry("violet", "Violet", 3, "#CC79A7", "triangles"),
                Entry("violet", "Violet", 2, "#CC79A8", "triangles"),
                Entry("violet", "Violet", 2, "#CC79A7", "waves"),
            })
            {
                Check(!authored.Digest.Span.SequenceEqual(Require(ReadList(first, changed)).Digest.Span),
                    "Each authored identity field participates in the v4 descriptor digest.");
            }
        }

        private static void SettledLookupsAllocateNothing()
        {
            var palette = UiThemePackParser.Default.Identities;
            _ = ReadPalette(palette);
            var start = GC.GetAllocatedBytesForCurrentThread();
            var sum = ReadPalette(palette);
            Check(GC.GetAllocatedBytesForCurrentThread() == start && sum > 0,
                "Settled identity lookup and simulated color reads allocate no bytes.");
        }

        private static int ReadPalette(UiIdentityPalette palette)
        {
            var sum = 0;
            for (var index = 0; index < 10_000; index++)
            {
                if (palette.TryGet("orange", out var identity))
                    sum += identity.Number + identity.GetColor((UiIdentityVision)(index & 3)).G;
                sum += (int)palette.Pairs[0].Normal;
            }
            return sum;
        }

        private static string Entry(string id, string name, int number, string color, string pattern) =>
            FormattableString.Invariant($$"""{"id":"{{id}}","name":"{{name}}","number":{{number}},"color":"{{color}}","pattern":"{{pattern}}"}""");

        private static OperationResult<UiThemeDescriptor> ReadList(params string[] entries) =>
            Read("\"identities\":[" + string.Join(",", entries) + "]");

        private static OperationResult<UiThemeDescriptor> Read(string fields = "") => UiThemePackParser.Parse(
            Encoding.UTF8.GetBytes("{\"schema\":1,\"id\":\"identity-palette\"" + (fields.Length == 0 ? "" : "," + fields) + "}"));

        private static UiThemeDescriptor Require(OperationResult<UiThemeDescriptor> result) =>
            result.Value ?? throw new InvalidOperationException(result.ErrorMessage);

        private static void Bad(OperationResult<UiThemeDescriptor> result, string path) =>
            Check(result.ErrorCode == ModErrorCode.InvalidArgument && result.ErrorMessage.StartsWith(path + ":", StringComparison.Ordinal),
                "The parser must reject the invalid palette field at " + path + ".");

        private static void Near(double actual, double expected, double tolerance, string sample) =>
            Check(Math.Abs(actual - expected) <= tolerance, FormattableString.Invariant($"{sample}: expected {expected}, measured {actual:R}."));

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("UI identity palette: " + message);
        }
    }
}
