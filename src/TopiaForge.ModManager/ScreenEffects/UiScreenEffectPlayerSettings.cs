using System;
using System.IO;
using System.Runtime.Serialization;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods;

namespace TopiaForge.ModManager
{
    /// <summary>Stores the viewer's effects choices in local manager data.</summary>
    internal sealed class UiScreenEffectPlayerSettings
    {
        internal const string FileName = "screen-effect-settings.json";
        private const int SchemaVersion = 1;
        private readonly string? path;
        private readonly Action<string>? warn;
        private readonly bool readOnly;
        private bool saveWarning;

        internal UiScreenEffectPlayerSettings(string? data = null, Action<string>? warn = null)
        {
            this.warn = warn;
            Current = UiScreenEffectSettings.Default;
            if (data == null) return;
            path = Path.Combine(data, FileName);
            try
            {
                var saved = JsonUtil.LoadPersistentFile<ScreenEffectDocument?>(path, null);
                if (saved == null) return;
                if (saved.SchemaVersion != SchemaVersion)
                {
                    readOnly = true;
                    warn?.Invoke("Screen effect settings are from another version. Changes apply to this session.");
                    return;
                }
                var mode = saved.Mode ?? UiScreenEffectsMode.Full;
                if ((uint)mode > (uint)UiScreenEffectsMode.Off) mode = UiScreenEffectsMode.Full;
                Current = new UiScreenEffectSettings(mode, saved.Flashing ?? true, ValidStrength(saved.Strength ?? 1f), false);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or SerializationException)
            {
                readOnly = true;
                warn?.Invoke("Screen effect settings could not be read. Changes apply to this session.");
            }
        }

        internal event Action? Changed;
        internal UiScreenEffectSettings Current { get; private set; }

        internal void Update(UiScreenEffectsMode? mode = null, bool? flashing = null, float? strength = null)
        {
            var former = Current;
            var next = new UiScreenEffectSettings(mode ?? former.Mode, flashing ?? former.Flashing,
                strength.HasValue ? ValidStrength(strength.Value) : former.Strength, false);
            if (former.Mode == next.Mode && former.Flashing == next.Flashing && former.Strength == next.Strength) return;
            Current = next;
            Changed?.Invoke();
            if (path == null || readOnly) return;
            try
            {
                JsonUtil.SaveFile(path, new ScreenEffectDocument
                {
                    SchemaVersion = SchemaVersion,
                    Mode = next.Mode,
                    Flashing = next.Flashing,
                    Strength = next.Strength,
                });
                saveWarning = false;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or SerializationException)
            {
                if (saveWarning) return;
                saveWarning = true;
                warn?.Invoke("Screen effect settings could not be saved. TopiaForge will retry on the next change.");
            }
        }

        private static float ValidStrength(float strength) =>
            float.IsFinite(strength) ? Math.Clamp(strength, 0f, 1f) : 1f;

        [DataContract]
        private sealed class ScreenEffectDocument
        {
            [DataMember(Name = "schemaVersion")]
            public int SchemaVersion { get; set; }

            [DataMember(Name = "mode")]
            public UiScreenEffectsMode? Mode { get; set; }

            [DataMember(Name = "flashing")]
            public bool? Flashing { get; set; }

            [DataMember(Name = "strength")]
            public float? Strength { get; set; }
        }
    }
}
