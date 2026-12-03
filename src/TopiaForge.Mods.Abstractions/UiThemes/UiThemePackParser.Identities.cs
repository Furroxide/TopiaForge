using System;
using System.Collections.Generic;

namespace TopiaForge.Mods
{
    internal static partial class UiThemePackParser
    {
        private static readonly string[] IdentityPatterns =
        {
            "solid", "stripes", "backslash", "dots", "grid", "checks",
            "chevrons", "waves", "rings", "triangles", "crosses", "diamonds",
        };

        internal static string IdentityPatternName(UiIdentityPattern pattern) => IdentityPatterns[(int)pattern];

        private static UiIdentityPalette ParseIdentities(UiThemeJsonObject pack, UiIdentityPalette? inherited)
        {
            if (!pack.Has("identities") && inherited != null) return inherited;
            var items = pack.Array("identities", UiIdentityPalette.MaximumEntries, required: inherited == null);
            var entries = new UiIdentityEntry[items.Count];
            var byId = new Dictionary<string, UiIdentityEntry>(items.Count, StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var numbers = new HashSet<int>();
            var patterns = new HashSet<UiIdentityPattern>();
            var path = pack.At("identities");
            for (var index = 0; index < items.Count; index++)
            {
                var item = UiThemeJsonObject.From(items[index], UiThemeData.Entry(path, index));
                item.Allow("id", "name", "number", "color", "pattern");
                var id = UiThemeData.Id(item.RequiredString("id"), item.At("id"));
                if (byId.ContainsKey(id))
                    throw UiThemeDataException.Invalid(item.At("id"), "Identity IDs must be unique.");
                var name = item.RequiredString("name");
                if (name.Length > 16 || !UiPlainText.IsSingleLine(name))
                    throw UiThemeDataException.Invalid(item.At("name"), "Expected a plain-text name of 1 to 16 units.");
                if (!names.Add(name))
                    throw UiThemeDataException.Invalid(item.At("name"), "Identity names must be unique ignoring case.");
                var number = item.RequiredInteger("number", 1, 99);
                if (!numbers.Add(number))
                    throw UiThemeDataException.Invalid(item.At("number"), "Identity numbers must be unique.");
                var pattern = (UiIdentityPattern)ReadEnum(item, "pattern", IdentityPatterns);
                if (!patterns.Add(pattern))
                    throw UiThemeDataException.Invalid(item.At("pattern"), "Identity patterns must be unique.");

                var color = UiThemeColor.Parse(item.RequiredString("color"), item.At("color"));
                var entry = new UiIdentityEntry(id, name, number, color, pattern);
                entries[index] = entry;
                byId.Add(id, entry);
            }

            var pairs = new List<UiIdentityPairDistance>(items.Count * (items.Count - 1) / 2);
            var weakPairs = new List<UiIdentityPairDistance>();
            for (var first = 0; first < entries.Length; first++)
            {
                for (var second = first + 1; second < entries.Length; second++)
                {
                    var pair = new UiIdentityPairDistance(entries[first], entries[second]);
                    RequireSeparation(path, pair, pair.Normal, 15d, "normal vision");
                    RequireSeparation(path, pair, pair.Protanopia, 5d, "protanopia");
                    RequireSeparation(path, pair, pair.Deuteranopia, 5d, "deuteranopia");
                    RequireSeparation(path, pair, pair.Tritanopia, 5d, "tritanopia");
                    pairs.Add(pair);
                    if (pair.IsWeak) weakPairs.Add(pair);
                }
            }

            return new UiIdentityPalette(entries, byId, pairs, weakPairs);
        }

        private static void RequireSeparation(string path, UiIdentityPairDistance pair, double distance, double minimum, string vision)
        {
            if (distance >= minimum) return;
            throw UiThemeDataException.Invalid(path, FormattableString.Invariant(
                $"Identities '{pair.FirstId}' and '{pair.SecondId}' have a color difference of {distance:F4} in {vision}. At least {minimum} is required."));
        }
    }
}
