using System;
using System.IO;
using TopiaForge.Mods;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager
{
    internal static partial class UiGalleryCaptureFixture
    {
        private static readonly Lazy<UiThemeDescriptor> StockDecorations =
            new Lazy<UiThemeDescriptor>(() => LoadDecorationTheme("decoration-preview"));

        private static UiSurfaceRequest? MatchDecorations(UiWireEnvelope? envelope, UiSurfaceRequest request,
            UiThemeDescriptor? declared)
        {
            if (request.Kind != UiSurfaceKind.Window || declared == null) return null;
            if (envelope != null)
            {
                if (request.Theme != null || !IsTransportId(request.Id, "remote-")) return null;
            }
            else if (request.Id != DecorationGalleryPages.SurfaceId) return null;

            var themeId = envelope?.ThemeId ?? request.Theme?.Id;
            UiThemeRef palette;
            UiThemeDescriptor expectedTheme;
            if (themeId == DecorationGalleryPages.Stock.Id)
            {
                palette = DecorationGalleryPages.Stock;
                expectedTheme = StockDecorations.Value;
            }
            else if (themeId == FoundationPages.SurvivalTheme.Id)
            {
                palette = FoundationPages.SurvivalTheme;
                expectedTheme = UiGallerySurvivalTheme.Descriptor;
            }
            else return null;

            if (!SameDescriptor(expectedTheme, declared) ||
                envelope != null && !envelope.DescriptorDigest.Span.SequenceEqual(expectedTheme.Digest.Span)) return null;

            var expected = DecorationGalleryPages.CreateWindow(palette, Ignore);
            return request.Title == expected.Title && request.Body == expected.Body &&
                request.Width == expected.Width && request.Height == expected.Height &&
                SameNode(request.Content, envelope == null ? expected.Content : NormalizeTransportContent(expected.Content))
                ? expected : null;
        }

        private static UiThemeDescriptor LoadDecorationTheme(string id)
        {
            using var stream = typeof(UiGalleryCaptureFixture).Assembly.GetManifestResourceStream(
                "TopiaForge.UiGallery.Decorations." + id + ".json")
                ?? throw new InvalidOperationException("The embedded decoration Gallery theme is missing.");
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            var parsed = UiThemePackParser.Parse(bytes.ToArray(), packaged: true, expectedId: id, fileHash: UiGallerySurvivalTheme.DecorationBundleHash);
            return parsed.TryGetValue(out var descriptor) ? descriptor :
                throw new InvalidOperationException("The embedded decoration Gallery theme could not be admitted.");
        }

    }
}
