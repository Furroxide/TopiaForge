using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace TopiaForge
{
    public static class UiDecorationFixtureBundleBuilder
    {
        private const string BuildFolder = "Build/Bundles";
        private const string ReceiptFolder = "Build/Receipts";
        private const string NoticePath = "LICENSES/ui-decorations-cc0.txt";
        private const int MaxConfigurationBytes = 64 * 1024;

        public static void Build()
        {
            var configuration = JsonUtility.FromJson<Configuration>(UiSmokeAssemblyFileIo.ReadStableUtf8(
                "UiDecorations.json", MaxConfigurationBytes, "Decoration configuration"));
            if (!string.Equals(Application.unityVersion, configuration.editorVersion, StringComparison.Ordinal))
                throw new InvalidDataException("The decoration fixtures require the pinned Unity Editor.");

            var atlasHash = Hash(UiDecorationFixtureImporter.AtlasPath);
            var noticeHash = Hash(NoticePath);
            if (atlasHash != configuration.sourceSha256 || noticeHash != configuration.licenseSha256)
                throw new InvalidDataException("The source atlas or CC0 notice differs from the bake recipe.");
            PrepareAtlas();

            var addresses = configuration.sprites.Select(sprite => sprite.assetName).ToArray();
            var assets = addresses.Select(name => $"Assets/Decoration/{name}.uidecor").ToArray();
            foreach (var asset in assets)
                AssetDatabase.ImportAsset(asset, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            var entry = new AssetBundleBuild
            {
                assetBundleName = configuration.bundleName,
                assetNames = assets,
                addressableNames = addresses,
            };
            Directory.CreateDirectory(BuildFolder);
            Directory.CreateDirectory(ReceiptFolder);
            var manifest = BuildPipeline.BuildAssetBundles(BuildFolder, new[] { entry },
                BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.ForceRebuildAssetBundle |
                BuildAssetBundleOptions.StrictMode, BuildTarget.StandaloneWindows64);
            if (manifest == null || !manifest.GetAllAssetBundles().SequenceEqual(new[] { configuration.bundleName }) ||
                manifest.GetAllDependencies(configuration.bundleName).Length != 0)
                throw new InvalidDataException("Unity did not build a self-contained decoration bundle.");

            InspectBundle(configuration, atlasHash, noticeHash);
        }

        private static void PrepareAtlas()
        {
            if (AssetImporter.GetAtPath(UiDecorationFixtureImporter.AtlasPath) is not TextureImporter importer)
                throw new InvalidDataException("The decoration atlas is not an imported texture.");
            importer.textureType = TextureImporterType.Default;
            importer.textureShape = TextureImporterShape.Texture2D;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = false;
            importer.isReadable = false;
            importer.sRGBTexture = false;
            importer.mipmapEnabled = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            var platform = importer.GetPlatformTextureSettings("Standalone");
            platform.overridden = true;
            platform.format = TextureImporterFormat.Alpha8;
            platform.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SetPlatformTextureSettings(platform);
            importer.SaveAndReimport();
        }

        private static void InspectBundle(Configuration configuration, string atlasHash, string noticeHash)
        {
            var path = Path.Combine(BuildFolder, configuration.bundleName);
            var bundle = AssetBundle.LoadFromFile(path);
            if (bundle == null)
                throw new InvalidDataException($"Could not reopen {path}.");
            try
            {
                var names = configuration.sprites.Select(sprite => sprite.assetName).OrderBy(name => name, StringComparer.Ordinal);
                if (!bundle.GetAllAssetNames().OrderBy(name => name, StringComparer.Ordinal).SequenceEqual(names))
                    throw new InvalidDataException("The decoration bundle has unexpected asset addresses.");

                Texture2D atlas = null;
                var sprites = new SpriteObservation[configuration.sprites.Length];
                for (var index = 0; index < sprites.Length; index++)
                {
                    var expected = configuration.sprites[index];
                    var matches = bundle.LoadAssetWithSubAssets<Sprite>(expected.assetName);
                    if (matches.Length != 1 || matches[0].texture == null)
                        throw new InvalidDataException($"Expected one Sprite at {expected.assetName}.");
                    var sprite = matches[0];
                    atlas ??= sprite.texture;
                    if (sprite.texture != atlas)
                        throw new InvalidDataException("The decoration sprites do not share a single atlas.");
                    sprites[index] = InspectSprite(sprite, expected, atlasHash, noticeHash);
                }
                if (atlas == null || atlas.width != configuration.atlasSize || atlas.height != configuration.atlasSize ||
                    atlas.mipmapCount != 1 || atlas.format != TextureFormat.Alpha8 || atlas.isReadable ||
                    atlas.wrapModeU != TextureWrapMode.Clamp || atlas.wrapModeV != TextureWrapMode.Clamp ||
                    atlas.filterMode != FilterMode.Bilinear)
                    throw new InvalidDataException("Unexpected format, mip count, filtering or wrapping for the decoration atlas.");

                var receipt = new Receipt
                {
                    schema = 1,
                    bundleSha256 = Hash(path),
                    editorVersion = Application.unityVersion,
                    textures = new[] { new TextureObservation
                    {
                        width = atlas.width, height = atlas.height, mipCount = atlas.mipmapCount, format = atlas.format.ToString(),
                    } },
                    sprites = sprites,
                    fonts = Array.Empty<int>(),
                };
                File.WriteAllText(Path.Combine(ReceiptFolder, configuration.receiptName),
                    JsonUtility.ToJson(receipt) + "\n", new UTF8Encoding(false));
                Debug.Log($"Verified {configuration.bundleName} ({receipt.bundleSha256}) with one clamped {atlas.format} texture.");
            }
            finally
            {
                bundle.Unload(true);
            }
        }

        private static SpriteObservation InspectSprite(Sprite sprite, UiDecorationSprite expected, string atlasHash, string noticeHash)
        {
            var rect = sprite.textureRect;
            var border = sprite.border;
            if (!rect.Equals(expected.Rect) || sprite.rect.width != expected.width || sprite.rect.height != expected.height ||
                !border.Equals(expected.slice.Vector) || sprite.pixelsPerUnit != 100f)
                throw new InvalidDataException($"The native rectangle or slice changed on {expected.assetName}.");

            var uv = sprite.uv;
            var texture = sprite.texture;
            if (uv.Length != 4 || uv.Min(point => point.x) != rect.xMin / texture.width ||
                uv.Max(point => point.x) != rect.xMax / texture.width ||
                uv.Min(point => point.y) != rect.yMin / texture.height ||
                uv.Max(point => point.y) != rect.yMax / texture.height)
                throw new InvalidDataException($"The native UVs extend outside the sprite rectangle for {expected.assetName}.");
            Debug.Log($"Verified {expected.assetName}: texture rect ({rect.x}, {rect.y}, {rect.width}, {rect.height}), " +
                $"slice left {border.x}, top {border.w}, right {border.z}, bottom {border.y}, four bounded UVs.");

            return new SpriteObservation
            {
                assetName = expected.assetName,
                width = (int)sprite.rect.width,
                height = (int)sprite.rect.height,
                texture = 0,
                sourceSha256 = atlasHash,
                license = "CC0-1.0",
                licenseSha256 = noticeHash,
                slice = new UiDecorationSlice
                {
                    left = (int)border.x, top = (int)border.w, right = (int)border.z, bottom = (int)border.y,
                },
            };
        }

        private static string Hash(string path)
        {
            using var input = File.OpenRead(path);
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
        }

        [Serializable]
        private sealed class Configuration
        {
            public string editorVersion = "";
            public string bundleName = "";
            public string receiptName = "";
            public string sourceSha256 = "";
            public string licenseSha256 = "";
            public int atlasSize;
            public UiDecorationSprite[] sprites = Array.Empty<UiDecorationSprite>();
        }

        [Serializable]
        private sealed class TextureObservation
        {
            public int width;
            public int height;
            public int mipCount;
            public string format;
        }

        [Serializable]
        private sealed class SpriteObservation
        {
            public string assetName;
            public int width;
            public int height;
            public int texture;
            public string sourceSha256;
            public string license;
            public string licenseSha256;
            public UiDecorationSlice slice;
        }

        [Serializable]
        private sealed class Receipt
        {
            public int schema;
            public string bundleSha256;
            public string editorVersion;
            public TextureObservation[] textures;
            public SpriteObservation[] sprites;
            public int[] fonts;
        }
    }
}
