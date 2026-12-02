using System;
using System.IO;
using System.Runtime.Serialization;
using TopiaForge.ModManager.Core;

namespace TopiaForge.ModManager
{
    /// <summary>The viewer's four private caption choices.</summary>
    internal readonly struct UiCaptionViewerSettings
    {
        internal static readonly UiCaptionViewerSettings Default = new UiCaptionViewerSettings(true, true, false, true);

        internal UiCaptionViewerSettings(bool captions, bool bubbles, bool large, bool speakerNames)
        {
            Captions = captions;
            Bubbles = bubbles;
            Large = large;
            SpeakerNames = speakerNames;
        }

        internal bool Captions { get; }
        internal bool Bubbles { get; }
        internal bool Large { get; }
        internal bool SpeakerNames { get; }
    }

    /// <summary>Persists only the local player's presentation preferences in manager data.</summary>
    internal sealed class UiCaptionPlayerSettings
    {
        internal const string FileName = "caption-settings.json";
        private const int SchemaVersion = 1;
        private readonly string? path;
        private readonly Action<string>? warn;
        private readonly bool readOnly;
        private bool notifiedSaveFailure;

        internal UiCaptionPlayerSettings(string? data = null, Action<string>? warn = null)
        {
            Current = UiCaptionViewerSettings.Default;
            if (data == null) return;
            path = Path.Combine(data, FileName);
            this.warn = warn;
            try
            {
                var saved = JsonUtil.LoadPersistentFile<CaptionSettingsDocument?>(path, null);
                if (saved == null) return;
                if (saved.SchemaVersion != SchemaVersion)
                {
                    readOnly = true;
                    warn?.Invoke("Caption settings are from another version. Changes apply to this session.");
                    return;
                }
                Current = new UiCaptionViewerSettings(saved.Captions ?? true, saved.Bubbles ?? true,
                    saved.Large ?? false, saved.SpeakerNames ?? true);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or SerializationException)
            {
                readOnly = true;
                warn?.Invoke("Caption settings could not be read. Changes apply to this session.");
            }
        }

        internal UiCaptionViewerSettings Current { get; private set; }

        internal void Update(bool? captions = null, bool? bubbles = null, bool? large = null, bool? speakerNames = null)
        {
            var previous = Current;
            var next = new UiCaptionViewerSettings(captions ?? previous.Captions, bubbles ?? previous.Bubbles,
                large ?? previous.Large, speakerNames ?? previous.SpeakerNames);
            if (previous.Captions == next.Captions && previous.Bubbles == next.Bubbles &&
                previous.Large == next.Large && previous.SpeakerNames == next.SpeakerNames) return;
            Current = next;
            if (path == null || readOnly) return;
            try
            {
                JsonUtil.SaveFile(path, new CaptionSettingsDocument
                {
                    SchemaVersion = SchemaVersion,
                    Captions = next.Captions,
                    Bubbles = next.Bubbles,
                    Large = next.Large,
                    SpeakerNames = next.SpeakerNames,
                });
                notifiedSaveFailure = false;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or SerializationException)
            {
                if (notifiedSaveFailure) return;
                notifiedSaveFailure = true;
                warn?.Invoke("Caption settings could not be saved. TopiaForge will retry on the next change.");
            }
        }

        [DataContract]
        private sealed class CaptionSettingsDocument
        {
            [DataMember(Name = "schemaVersion")]
            public int SchemaVersion { get; set; }

            [DataMember(Name = "captions")]
            public bool? Captions { get; set; }

            [DataMember(Name = "bubbles")]
            public bool? Bubbles { get; set; }

            [DataMember(Name = "large")]
            public bool? Large { get; set; }

            [DataMember(Name = "speakerNames")]
            public bool? SpeakerNames { get; set; }
        }
    }
}
