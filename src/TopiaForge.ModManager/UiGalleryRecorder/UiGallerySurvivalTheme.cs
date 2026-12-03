using System;
using System.IO;
using TopiaForge.Mods;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager
{
    /// <summary>The canonical Survival descriptor shared by the loader preview and the recorder.</summary>
    internal static class UiGallerySurvivalTheme
    {
        private const string Resource = "TopiaForge.UiGallery.survival.json";
        private static readonly Lazy<UiThemeDescriptor> Survival = new Lazy<UiThemeDescriptor>(Load);

        internal static UiThemeDescriptor Descriptor => Survival.Value;

        internal static bool Matches(UiThemeDescriptor? descriptor) =>
            descriptor?.Id == FoundationPages.SurvivalTheme.Id &&
            MatchesDigest(descriptor.Digest.Span);

        internal static bool MatchesDigest(ReadOnlySpan<byte> digest) => digest.SequenceEqual(Descriptor.Digest.Span);

        private static UiThemeDescriptor Load()
        {
            using var stream = typeof(UiGallerySurvivalTheme).Assembly.GetManifestResourceStream(Resource)
                ?? throw new InvalidOperationException("The embedded Gallery Survival definition is missing.");
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            var parsed = UiThemePackParser.Parse(bytes.ToArray(), packaged: true, expectedId: FoundationPages.SurvivalTheme.Id,
                fileHash: DecorationBundleHash);
            if (!parsed.TryGetValue(out var descriptor) || descriptor == null ||
                descriptor.Fonts.Count != 0)
                throw new InvalidOperationException("The embedded Gallery Survival definition could not be loaded.");
            return descriptor;
        }

        internal static byte[]? DecorationBundleHash(string path)
        {
            var digest = path switch
            {
                "ui/art/decorations.bundle" => "e6734a35e8d86cb844c579a3780cc25b2306dd312e362a09faed6f97b09c8eb5",
                "ui/audio/wave-start.bundle" => "396da3297a87db78e9983400e082a148f320839049197b17a9afc56b6801e269",
                _ => null,
            };
            return digest == null ? null : UiGalleryCaptureFixture.ReadFixtureBundleDigest(digest);
        }
    }
}
