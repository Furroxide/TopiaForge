using System;
using System.Collections.Generic;

namespace TopiaForge.Mods
{
    internal enum UiIdentityPattern
    {
        Solid,
        Stripes,
        Backslash,
        Dots,
        Grid,
        Checks,
        Chevrons,
        Waves,
        Rings,
        Triangles,
        Crosses,
        Diamonds,
    }

    internal readonly struct UiIdentityEntry
    {
        private readonly UiIdentityColorSample normal;
        private readonly UiIdentityColorSample protanopia;
        private readonly UiIdentityColorSample deuteranopia;
        private readonly UiIdentityColorSample tritanopia;

        internal UiIdentityEntry(string id, string name, int number, UiThemeColor color, UiIdentityPattern pattern)
        {
            Id = id;
            Name = name;
            Number = number;
            Pattern = pattern;
            PatternInk = UiThemeColors.MoreReadableExtreme(color);
            normal = UiIdentityColorDifference.Sample(color, UiIdentityVision.Normal);
            protanopia = UiIdentityColorDifference.Sample(color, UiIdentityVision.Protanopia);
            deuteranopia = UiIdentityColorDifference.Sample(color, UiIdentityVision.Deuteranopia);
            tritanopia = UiIdentityColorDifference.Sample(color, UiIdentityVision.Tritanopia);
        }

        internal string Id { get; }
        internal string Name { get; }
        internal int Number { get; }
        internal UiIdentityPattern Pattern { get; }
        internal UiThemeColor Color => normal.Color;
        internal UiThemeColor PatternInk { get; }
        internal UiThemeColor GetColor(UiIdentityVision vision) => Sample(vision).Color;

        internal UiIdentityColorSample Sample(UiIdentityVision vision) => vision switch
        {
            UiIdentityVision.Normal => normal,
            UiIdentityVision.Protanopia => protanopia,
            UiIdentityVision.Deuteranopia => deuteranopia,
            UiIdentityVision.Tritanopia => tritanopia,
            _ => throw new ArgumentOutOfRangeException(nameof(vision)),
        };
    }

    internal readonly struct UiIdentityPairDistance
    {
        internal UiIdentityPairDistance(UiIdentityEntry first, UiIdentityEntry second)
        {
            FirstId = first.Id;
            SecondId = second.Id;
            Normal = Compare(first, second, UiIdentityVision.Normal);
            Protanopia = Compare(first, second, UiIdentityVision.Protanopia);
            Deuteranopia = Compare(first, second, UiIdentityVision.Deuteranopia);
            Tritanopia = Compare(first, second, UiIdentityVision.Tritanopia);
        }

        internal string FirstId { get; }
        internal string SecondId { get; }
        internal double Normal { get; }
        internal double Protanopia { get; }
        internal double Deuteranopia { get; }
        internal double Tritanopia { get; }
        internal bool IsWeak => Protanopia < 10d || Deuteranopia < 10d || Tritanopia < 10d;

        internal double Distance(UiIdentityVision vision) => vision switch
        {
            UiIdentityVision.Normal => Normal,
            UiIdentityVision.Protanopia => Protanopia,
            UiIdentityVision.Deuteranopia => Deuteranopia,
            UiIdentityVision.Tritanopia => Tritanopia,
            _ => throw new ArgumentOutOfRangeException(nameof(vision)),
        };

        private static double Compare(UiIdentityEntry first, UiIdentityEntry second, UiIdentityVision vision) =>
            UiIdentityColorDifference.Distance(first.Sample(vision).Lab, second.Sample(vision).Lab);
    }

    internal sealed class UiIdentityPalette
    {
        internal const int MaximumEntries = 12;

        private readonly Dictionary<string, UiIdentityEntry> byId;

        internal UiIdentityPalette(UiIdentityEntry[] entries, Dictionary<string, UiIdentityEntry> byId,
            List<UiIdentityPairDistance> pairs, List<UiIdentityPairDistance> weakPairs)
        {
            Entries = Array.AsReadOnly(entries);
            this.byId = byId;
            Pairs = pairs.AsReadOnly();
            WeakPairs = weakPairs.AsReadOnly();
        }

        internal IReadOnlyList<UiIdentityEntry> Entries { get; }
        internal IReadOnlyList<UiIdentityPairDistance> Pairs { get; }
        internal IReadOnlyList<UiIdentityPairDistance> WeakPairs { get; }

        internal bool TryGet(string id, out UiIdentityEntry identity) => byId.TryGetValue(id, out identity);
    }
}
