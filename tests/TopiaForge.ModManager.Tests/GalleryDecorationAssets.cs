using System;
using System.IO;
using System.Security.Cryptography;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods.Testing;

namespace TopiaForge.ModManager.Tests
{
    internal static class GalleryDecorationAssets
    {
        private const string Bundle = "ui/art/decorations.bundle";
        private const string Notice = "LICENSES/ui-decorations-cc0.txt";
        private static readonly Lazy<FakeUiAssetMetadata[]> Canonical = new(() =>
            Read(Path.Combine(Program.FindRepoRoot(), "mods", "TopiaForge.UiGallery")));

        internal static void Install(FakeUiService ui)
        {
            foreach (var asset in Canonical.Value) ui.AddAssetFixture(asset);
        }

        internal static FakeUiAssetMetadata[] Read(string package)
        {
            var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(package, Bundle))));
            var noticeHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(package, Notice))));
            var receipt = UiBundleReceipt.Parse(File.ReadAllBytes(Path.Combine(package, UiBundleReceipt.PathFor(Bundle))), hash);
            return new[] { Sprite("band-diagonal"), Sprite("panel"), Sprite("dots") };

            FakeUiAssetMetadata Sprite(string name)
            {
                if (!receipt.TryGetSprite(name, out var sprite) ||
                    !string.Equals(sprite.LicenseSha256, noticeHash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("The shipped decoration must match its sprite receipt and license.");
                var texture = receipt.Textures[sprite.Texture];
                var slice = sprite.Slice.GetValueOrDefault();
                return new FakeUiAssetMetadata(Bundle, name, hash, sprite.Width, sprite.Height, texture.DecodedBytes,
                    slice.Left, slice.Top, slice.Right, slice.Bottom, isMask: texture.IsMask);
            }
        }
    }
}
