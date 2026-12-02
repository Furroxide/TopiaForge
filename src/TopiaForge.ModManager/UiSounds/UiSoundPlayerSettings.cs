using System;
using System.IO;
using System.Runtime.Serialization;
using TopiaForge.ModManager.Core;

namespace TopiaForge.ModManager
{
    /// <summary>The local player's UI sound volumes and caption preference.</summary>
    internal sealed class UiSoundPlayerSettings
    {
        internal const string FileName = "ui-sound-settings.json";
        private const int SchemaVersion = 1;
        private readonly string? path;
        private readonly Action<string>? warn;
        private readonly bool readOnly;
        private bool saveWarningReported;

        internal UiSoundPlayerSettings(string? data = null, Action<string>? warn = null)
        {
            Current = UiSoundPreferences.Default;
            if (data == null) return;
            path = Path.Combine(data, FileName);
            this.warn = warn;
            try
            {
                var saved = JsonUtil.LoadPersistentFile<Document?>(path, null);
                if (saved == null) return;
                if (saved.Version != SchemaVersion)
                {
                    readOnly = true;
                    warn?.Invoke("UI sound settings are from another version. Changes apply to this session.");
                    return;
                }

                Current = new UiSoundPreferences(saved.Master ?? 1f, saved.Feedback ?? 1f,
                    saved.Notification ?? 1f, saved.Alert ?? 1f, saved.Captions ?? false);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or SerializationException)
            {
                readOnly = true;
                warn?.Invoke("UI sound settings could not be read. Changes apply to this session.");
            }
        }

        internal UiSoundPreferences Current { get; private set; }
        internal event Action<UiSoundPreferences>? Changed;

        internal void Update(float? master = null, float? feedback = null, float? notification = null, float? alert = null,
            bool? captions = null)
        {
            var previous = Current;
            var next = new UiSoundPreferences(master ?? previous.Master, feedback ?? previous.Feedback,
                notification ?? previous.Notification, alert ?? previous.Alert, captions ?? previous.Captions);
            if (previous.Master == next.Master && previous.Feedback == next.Feedback &&
                previous.Notification == next.Notification && previous.Alert == next.Alert && previous.Captions == next.Captions) return;

            Current = next;
            Changed?.Invoke(next);
            if (path == null || readOnly) return;
            try
            {
                JsonUtil.SaveFile(path, new Document
                {
                    Version = SchemaVersion,
                    Master = next.Master,
                    Feedback = next.Feedback,
                    Notification = next.Notification,
                    Alert = next.Alert,
                    Captions = next.Captions,
                });
                saveWarningReported = false;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or SerializationException)
            {
                if (saveWarningReported) return;
                saveWarningReported = true;
                warn?.Invoke("UI sound settings could not be saved. TopiaForge will retry on the next change.");
            }
        }

        [DataContract]
        private sealed class Document
        {
            [DataMember(Name = "schemaVersion")] public int Version { get; set; }
            [DataMember(Name = "master")] public float? Master { get; set; }
            [DataMember(Name = "feedback")] public float? Feedback { get; set; }
            [DataMember(Name = "notification")] public float? Notification { get; set; }
            [DataMember(Name = "alert")] public float? Alert { get; set; }
            [DataMember(Name = "captions")] public bool? Captions { get; set; }
        }
    }
}
