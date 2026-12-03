namespace TopiaForge.Mods
{
    internal sealed class UiThemeSound : UiThemeAsset
    {
        internal UiThemeSound(string id, string bundlePath, string assetName, string licensePath, string? bundleSha256,
            UiSoundCategory category, string label, float volume)
            : base(id, bundlePath, assetName, licensePath, bundleSha256)
        {
            Category = category;
            Label = label;
            Volume = volume;
        }

        internal UiSoundCategory Category { get; }
        internal string Label { get; }
        internal float Volume { get; }
    }

    internal readonly struct UiSoundClipInfo
    {
        internal const int MaximumSeconds = 8;
        internal const int MinimumSampleRate = 22050;
        internal const int MaximumSampleRate = 48000;
        internal const int MaximumClipBytes = 1536 * 1024;
        internal const int MaximumPackageBytes = 12 * 1024 * 1024;

        private UiSoundClipInfo(int sampleCount, int channels, int sampleRate, int decodedBytes)
        {
            SampleCount = sampleCount;
            Channels = channels;
            SampleRate = sampleRate;
            DecodedBytes = decodedBytes;
        }

        internal int SampleCount { get; }
        internal int Channels { get; }
        internal int SampleRate { get; }
        internal int DecodedBytes { get; }

        internal static bool TryCreate(int sampleCount, int channels, int sampleRate, out UiSoundClipInfo info)
        {
            info = default;
            if (channels is < 1 or > 2 || sampleRate is < MinimumSampleRate or > MaximumSampleRate ||
                sampleCount < 1 || sampleCount > sampleRate * MaximumSeconds) return false;

            var decodedBytes = sampleCount * channels * sizeof(float);
            if (decodedBytes > MaximumClipBytes) return false;
            info = new UiSoundClipInfo(sampleCount, channels, sampleRate, decodedBytes);
            return true;
        }
    }
}
