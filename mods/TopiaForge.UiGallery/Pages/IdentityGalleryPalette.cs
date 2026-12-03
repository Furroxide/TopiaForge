using System;
using System.Collections.Generic;

namespace TopiaForge.UiGallery.Pages
{
    /// <summary>The kit and Survival samples shown in the Gallery's color-vision report.</summary>
    internal sealed class IdentityGalleryPalette
    {
        // The headless Gallery verifies every RGB value and rounded distance against the admitted descriptors.
        private static readonly IdentityGalleryPalette Kit = new IdentityGalleryPalette(
            new (string, string, int, int, int, int, int)[]
            {
                ("orange", "Orange", 1, 0xE69F00, 0xB9A200, 0xCAB411, 0xFB8C87),
                ("sky", "Sky", 2, 0x56B4E9, 0x9BB3EC, 0x87A4E8, 0x00C2C6),
                ("green", "Green", 3, 0x009E73, 0x9A9271, 0x8A8676, 0x009E92),
                ("yellow", "Yellow", 4, 0xF0E442, 0xF8DC23, 0xFCE34E, 0xFFD4C5),
                ("blue", "Blue", 5, 0x0072B2, 0x5375B5, 0x3B67B1, 0x008289),
                ("vermilion", "Vermilion", 6, 0xD55E00, 0x817100, 0x9E8C00, 0xEB4050),
                ("purple", "Purple", 7, 0xCC79A7, 0x808BA9, 0x9498A5, 0xD6788A),
            },
            new (string, string, double, double, double, double, bool)[]
            {
                ("orange", "sky", 53.61, 50.54, 54.26, 53.64, false),
                ("orange", "green", 42.87, 17.90, 26.50, 55.46, false),
                ("orange", "yellow", 21.72, 15.17, 11.61, 18.83, false),
                ("orange", "blue", 55.35, 55.65, 62.68, 51.36, false),
                ("orange", "vermilion", 22.24, 18.17, 12.51, 15.52, false),
                ("orange", "purple", 49.01, 43.37, 36.27, 10.87, false),
                ("sky", "green", 34.69, 35.90, 32.07, 12.09, false),
                ("sky", "yellow", 57.53, 53.32, 56.35, 39.53, false),
                ("sky", "blue", 22.31, 20.75, 22.45, 19.95, false),
                ("sky", "vermilion", 52.27, 52.09, 52.75, 62.59, false),
                ("sky", "purple", 45.51, 14.04, 15.69, 65.42, false),
                ("green", "yellow", 38.04, 28.05, 33.90, 43.57, false),
                ("green", "blue", 38.40, 38.43, 34.61, 12.40, false),
                ("green", "vermilion", 54.36, 18.16, 20.47, 62.72, false),
                ("green", "purple", 63.45, 27.86, 15.89, 55.41, false),
                ("yellow", "blue", 70.37, 63.20, 67.98, 47.04, false),
                ("yellow", "vermilion", 43.71, 32.76, 23.76, 32.93, false),
                ("yellow", "purple", 62.54, 49.85, 40.32, 25.26, false),
                ("blue", "vermilion", 49.62, 49.99, 56.63, 65.67, false),
                ("blue", "purple", 41.11, 12.25, 25.25, 56.18, false),
                ("vermilion", "purple", 37.02, 40.94, 34.01, 13.86, false),
            });

        private static readonly IdentityGalleryPalette Survival = new IdentityGalleryPalette(
            new (string, string, int, int, int, int, int)[]
            {
                ("mist", "Mist", 1, 0x999999, 0x999999, 0x999999, 0x999999),
                ("violet", "Violet", 2, 0xCC79A7, 0x808BA9, 0x9498A5, 0xD6788A),
                ("marigold", "Marigold", 3, 0xEFAF40, 0xC7B130, 0xD6C144, 0xFF9D98),
                ("pine", "Pine", 4, 0x286352, 0x605D51, 0x575653, 0x07645E),
            },
            new (string, string, double, double, double, double, bool)[]
            {
                ("mist", "violet", 23.80, 13.39, 6.17, 23.76, true),
                ("mist", "marigold", 28.07, 27.26, 28.39, 25.10, false),
                ("mist", "pine", 32.06, 24.53, 26.59, 32.57, false),
                ("violet", "marigold", 47.64, 43.51, 35.71, 12.88, false),
                ("violet", "pine", 44.37, 27.03, 27.62, 54.28, false),
                ("marigold", "pine", 49.31, 37.73, 45.04, 57.69, false),
            });

        private IdentityGalleryPalette(
            (string Id, string Name, int Number, int Normal, int Protanopia, int Deuteranopia, int Tritanopia)[] entries,
            (string FirstId, string SecondId, double Normal, double Protanopia, double Deuteranopia, double Tritanopia, bool IsWeak)[] pairs)
        {
            Entries = Array.AsReadOnly(entries);
            Pairs = Array.AsReadOnly(pairs);
        }

        internal IReadOnlyList<(string Id, string Name, int Number, int Normal, int Protanopia, int Deuteranopia, int Tritanopia)> Entries { get; }
        internal IReadOnlyList<(string FirstId, string SecondId, double Normal, double Protanopia, double Deuteranopia, double Tritanopia, bool IsWeak)> Pairs { get; }

        internal static IdentityGalleryPalette For(bool sample) => sample ? Survival : Kit;
    }
}
