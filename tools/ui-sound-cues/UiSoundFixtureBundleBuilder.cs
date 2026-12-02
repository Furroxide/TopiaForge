using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace TopiaForge
{
    public static class UiSoundFixtureBundleBuilder
    {
        private const string BuildFolder = "Build/Bundles";
        private const string ReceiptFolder = "Build/Receipts";
        private const string NoticePath = "LICENSES/ui-cues-cc0.txt";
        private const int MaxConfigurationBytes = 64 * 1024;
        private const int MaxClipBytes = 1_572_864;
        private const int PcmHeaderBytes = 44;

        public static void Build()
        {
            var configuration = JsonUtility.FromJson<Configuration>(UiSmokeAssemblyFileIo.ReadStableUtf8(
                "UiSoundCues.json", MaxConfigurationBytes, "Sound cue configuration"));
            if (!string.Equals(Application.unityVersion, configuration.editorVersion, StringComparison.Ordinal))
                throw new InvalidDataException("The UI sound fixtures require the pinned Unity Editor.");

            var licenseSha256 = HashFile(NoticePath);
            var entries = configuration.bundles.Select(PrepareBundle).ToArray();
            Directory.CreateDirectory(BuildFolder);
            Directory.CreateDirectory(ReceiptFolder);
            var manifest = BuildPipeline.BuildAssetBundles(BuildFolder, entries,
                BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.ForceRebuildAssetBundle |
                BuildAssetBundleOptions.StrictMode, BuildTarget.StandaloneWindows64);
            if (manifest == null || !manifest.GetAllAssetBundles().OrderBy(name => name, StringComparer.Ordinal)
                    .SequenceEqual(entries.Select(entry => entry.assetBundleName).OrderBy(name => name, StringComparer.Ordinal)))
                throw new InvalidDataException("Unity did not build the two requested UI sound bundles.");

            foreach (var bundle in configuration.bundles)
            {
                if (manifest.GetAllDependencies(bundle.bundleName).Length != 0)
                    throw new InvalidDataException($"Unexpected bundle dependency for {bundle.bundleName}.");
                InspectBundle(bundle, licenseSha256);
            }
        }

        private static AssetBundleBuild PrepareBundle(Bundle bundle)
        {
            var names = bundle.sounds.Select(sound => sound.assetName).ToArray();
            var assets = names.Select(AssetPath).ToArray();
            foreach (var path in assets)
            {
                if (AssetImporter.GetAtPath(path) is not AudioImporter importer)
                    throw new InvalidDataException($"Expected a PCM WAV asset at {path}.");
                var settings = importer.defaultSampleSettings;
                settings.loadType = AudioClipLoadType.DecompressOnLoad;
                settings.compressionFormat = AudioCompressionFormat.PCM;
                settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
                importer.defaultSampleSettings = settings;
                importer.forceToMono = false;
                importer.loadInBackground = false;
                importer.SaveAndReimport();
            }
            return new AssetBundleBuild { assetBundleName = bundle.bundleName, assetNames = assets, addressableNames = names };
        }

        private static void InspectBundle(Bundle configuration, string licenseSha256)
        {
            var path = Path.Combine(BuildFolder, configuration.bundleName);
            var built = AssetBundle.LoadFromFile(path);
            if (built == null)
                throw new InvalidDataException($"Could not reopen {path}.");
            try
            {
                var expected = configuration.sounds.Select(sound => sound.assetName).OrderBy(name => name, StringComparer.Ordinal);
                if (!built.GetAllAssetNames().OrderBy(name => name, StringComparer.Ordinal).SequenceEqual(expected))
                    throw new InvalidDataException($"Unexpected asset addresses in {path}.");

                var receipt = new Receipt
                {
                    schema = 1,
                    bundleSha256 = HashFile(path),
                    editorVersion = Application.unityVersion,
                    textures = Array.Empty<int>(),
                    sprites = Array.Empty<int>(),
                    fonts = Array.Empty<int>(),
                    sounds = configuration.sounds.Select(sound => InspectClip(built, sound, licenseSha256)).ToArray(),
                };
                File.WriteAllText(Path.Combine(ReceiptFolder, configuration.receiptFile),
                    JsonUtility.ToJson(receipt) + "\n", new UTF8Encoding(false));
                Debug.Log($"Verified {configuration.bundleName} ({receipt.bundleSha256}).");
            }
            finally
            {
                built.Unload(true);
            }
        }

        private static Sound InspectClip(AssetBundle bundle, Sound expected, string licenseSha256)
        {
            var clip = bundle.LoadAsset<AudioClip>(expected.assetName);
            if (clip == null || (clip.channels != 1 && clip.channels != 2) ||
                clip.frequency < 22_050 || clip.frequency > 48_000 || clip.samples <= 0 ||
                clip.samples > 8 * clip.frequency || clip.samples * clip.channels * sizeof(float) > MaxClipBytes)
                throw new InvalidDataException($"Invalid baked AudioClip for {expected.assetName}.");
            if (clip.samples != expected.sampleCount || clip.channels != expected.channels ||
                clip.frequency != expected.sampleRate || Math.Abs(clip.length - clip.samples / (double)clip.frequency) > 0.00001)
                throw new InvalidDataException($"The native clip format or duration changed for {expected.assetName}.");

            var expectedSourceBytes = PcmHeaderBytes + clip.samples * clip.channels * sizeof(short);
            var source = UiSmokeAssemblyFileIo.ReadStableBytes(
                AssetPath(expected.assetName), expectedSourceBytes, "PCM source");
            using var sourceStream = new MemoryStream(source, writable: false);
            var sourceSha256 = Hash(sourceStream);
            if (sourceSha256 != expected.sourceSha256 || licenseSha256 != expected.licenseSha256 ||
                source.Length != expectedSourceBytes)
                throw new InvalidDataException($"The PCM source or notice changed for {expected.assetName}.");

            var samples = new float[clip.samples * clip.channels];
            if ((clip.loadState != AudioDataLoadState.Loaded && !clip.LoadAudioData()) || !clip.GetData(samples, 0))
                throw new InvalidDataException($"Could not decode native PCM for {expected.assetName}.");
            for (var index = 0; index < samples.Length; index++)
            {
                var offset = PcmHeaderBytes + index * sizeof(short);
                var value = (short)(source[offset] | source[offset + 1] << 8);
                if (!(Math.Abs(samples[index] - value / 32768f) <= 2f / 32768f))
                    throw new InvalidDataException($"The native PCM differs from its source at sample {index} of {expected.assetName}.");
            }

            return new Sound
            {
                assetName = expected.assetName,
                sampleCount = clip.samples,
                channels = clip.channels,
                sampleRate = clip.frequency,
                decodedBytes = samples.Length * sizeof(float),
                sourceSha256 = sourceSha256,
                license = "CC0-1.0",
                licenseSha256 = licenseSha256,
            };
        }

        private static string AssetPath(string name) => $"Assets/Cues/{name}.wav";

        private static string HashFile(string path)
        {
            using var input = File.OpenRead(path);
            return Hash(input);
        }

        private static string Hash(Stream input)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
        }

        [Serializable]
        private sealed class Configuration
        {
            public string editorVersion = "";
            public Bundle[] bundles = Array.Empty<Bundle>();
        }

        [Serializable]
        private sealed class Bundle
        {
            public string bundleName = "";
            public string receiptFile = "";
            public Sound[] sounds = Array.Empty<Sound>();
        }

        [Serializable]
        private sealed class Sound
        {
            public string assetName = "";
            public int sampleCount;
            public int channels;
            public int sampleRate;
            public int decodedBytes;
            public string sourceSha256 = "";
            public string license = "";
            public string licenseSha256 = "";
        }

        [Serializable]
        private sealed class Receipt
        {
            public int schema;
            public string bundleSha256;
            public string editorVersion;
            public int[] textures;
            public int[] sprites;
            public int[] fonts;
            public Sound[] sounds;
        }
    }
}
