using System;
using System.Collections.Generic;
using System.Text;

namespace TopiaForge.ModManager.Core
{
    public readonly struct PackageMonogramColors
    {
        public PackageMonogramColors(uint tileArgb, uint letterArgb) { TileArgb = tileArgb; LetterArgb = letterArgb; }
        public uint TileArgb { get; }
        public uint LetterArgb { get; }
    }

    /// <summary>A portable ASCII initial and stable colour, shared by every package icon host.</summary>
    public sealed class PackageMonogram
    {
        private PackageMonogram(string letter, int paletteIndex) { Letter = letter; PaletteIndex = paletteIndex; }
        public static IReadOnlyList<PackageMonogramColors> Palette { get; } = Array.AsReadOnly(new[]
        {
            new PackageMonogramColors(0xFFFF7A11, 0xFF2D3748),
            new PackageMonogramColors(0xFF0F6A70, 0xFFFFFFFF),
            new PackageMonogramColors(0xFFB9446C, 0xFFFFFFFF),
            new PackageMonogramColors(0xFF2D3748, 0xFFF5F1E8),
        });
        public string Letter { get; }
        public int PaletteIndex { get; }
        public PackageMonogramColors Colors => Palette[PaletteIndex];

        public static PackageMonogram Of(string? displayName, string packageId)
        {
            if (packageId == null) throw new ArgumentNullException(nameof(packageId));
            var letter = Initial(displayName ?? string.Empty, name: true);
            var segments = packageId.Split('.');
            for (var index = segments.Length - 1; letter == null && index >= 0; index--)
                letter = Initial(segments[index], name: false);
            letter ??= Initial(packageId, name: false) ?? "?";
            var folded = packageId.ToCharArray();
            for (var i = 0; i < folded.Length; i++)
                if (folded[i] >= 'A' && folded[i] <= 'Z') folded[i] = (char)(folded[i] + 32);
            uint hash = 0x811C9DC5;
            foreach (var unit in Encoding.UTF8.GetBytes(folded)) hash = unchecked((hash ^ unit) * 0x01000193);
            return new PackageMonogram(letter, (int)(hash % 4));
        }

        private static string? Initial(string value, bool name)
        {
            for (var i = 0; i < value.Length; i++)
            {
                var unit = value[i];
                if (unit >= 'a' && unit <= 'z') return ((char)(unit - 32)).ToString();
                if ((unit >= 'A' && unit <= 'Z') || (unit >= '0' && unit <= '9')) return unit.ToString();
                if (name && unit > 127 && !WhiteSpace(unit)) return null;
                if (char.IsSurrogatePair(value, i)) i++;
            }
            return null;
        }

        private static bool WhiteSpace(char c) => (c >= '\u0009' && c <= '\u000D') || c == '\u0020' || c == '\u0085'
            || c == '\u00A0' || c == '\u1680' || (c >= '\u2000' && c <= '\u200A') || c == '\u2028' || c == '\u2029'
            || c == '\u202F' || c == '\u205F' || c == '\u3000' || c == '\uFEFF';
    }
}
