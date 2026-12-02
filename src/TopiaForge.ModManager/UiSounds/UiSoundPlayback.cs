using System;
using TopiaForge.Mods;

namespace TopiaForge.ModManager
{
    internal enum UiSoundClipState
    {
        Loading,
        Ready,
        Failed,
    }

    /// <summary>A package-owned clip acquisition observed on the presentation thread.</summary>
    internal interface IUiSoundClipSource
    {
        UiSoundClipState State { get; }
    }

    /// <summary>One viewer's non-positioned playback slots.</summary>
    internal interface IUiSoundVoiceOutput
    {
        /// <summary>Starts playback in the slot. A failed start leaves existing playback there intact.</summary>
        bool TryPlay(int slot, IUiSoundClipSource clip, float gain);

        bool IsPlaying(int slot);
        void SetGain(int slot, float gain);
        void Stop(int slot);
    }

    internal readonly struct UiSoundPreferences
    {
        internal static readonly UiSoundPreferences Default = new UiSoundPreferences(1f, 1f, 1f, 1f, captions: false);

        internal UiSoundPreferences(float master, float feedback, float notification, float alert, bool captions)
        {
            Master = Normalize(master);
            Feedback = Normalize(feedback);
            Notification = Normalize(notification);
            Alert = Normalize(alert);
            Captions = captions;
        }

        internal float Master { get; }
        internal float Feedback { get; }
        internal float Notification { get; }
        internal float Alert { get; }
        internal bool Captions { get; }

        internal float Gain(float declaredVolume, UiSoundCategory category)
        {
            var volume = category switch
            {
                UiSoundCategory.Feedback => Feedback,
                UiSoundCategory.Notification => Notification,
                UiSoundCategory.Alert => Alert,
                _ => throw new ArgumentOutOfRangeException(nameof(category)),
            };
            return declaredVolume * volume * Master;
        }

        private static float Normalize(float value) => float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : 1f;
    }

    internal readonly struct UiSoundCaption
    {
        internal UiSoundCaption(string label, int repetitions, long expiresAtMicros)
        {
            Label = label;
            Repetitions = repetitions;
            ExpiresAtMicros = expiresAtMicros;
        }

        internal string Label { get; }
        internal int Repetitions { get; }
        internal long ExpiresAtMicros { get; }
    }
}
