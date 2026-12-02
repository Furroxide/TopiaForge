using System;
using System.Globalization;
using TopiaForge.Mods;

namespace TopiaForge.UiGallery.Pages
{
    internal static class SoundGalleryPages
    {
        internal const string SurfaceId = "gallery-sound-cues";
        internal const string StatusId = "sound-cue-status";
        internal const string SwitcherId = "sound-cue-switcher";
        internal static readonly UiSoundRef Feedback = new UiSoundRef("gallery-sounds", "switch.click");
        internal static readonly UiSoundRef Notification = new UiSoundRef("survival", "wave.start");
        internal static readonly UiSoundRef Alert = new UiSoundRef("gallery-sounds", "alert.chime");
        internal static readonly UiSoundRef CaptionTap = new UiSoundRef("gallery-sounds", "caption.tap");
        internal static readonly UiThemeRef StingerTheme = new UiThemeRef("survival");
        internal static readonly UiStyleRef StingerStyle = new UiStyleRef("stinger.wave");

        internal static UiStingerRequest Stinger() => new UiStingerRequest("Wave starting", "Prepare for the next wave",
            glyph: UiGlyph.Warning, role: UiPaintRole.Warning, style: StingerStyle);

        internal static UiAnimatedSwitcher Switcher(int revision) =>
            new UiAnimatedSwitcher(SwitcherId, new UiText((revision & 1) == 0 ? "Relay ready" : "Relay online", UiTextStyle.Label),
                revision.ToString(CultureInfo.InvariantCulture), UiTransition.Fade, cue: Feedback);

        internal static UiNode Content(int revision, string status, Action<UiSoundRef, string> play,
            Action switchRelay, Action showStinger, Action showCaptionLimit, Action openSettings) =>
            new UiColumn(
                new UiButton("sound-feedback", "Feedback cue", () => play(Feedback, "Feedback cue requested")),
                new UiButton("sound-notification", "Notification cue", () => play(Notification, "Notification cue requested")),
                new UiButton("sound-alert", "Alert cue", () => play(Alert, "Alert cue requested")),
                new UiButton("sound-switch", "Change relay status", switchRelay, UiButtonStyle.Secondary),
                Switcher(revision),
                new UiButton("sound-stinger", "Show wave stinger", showStinger, UiButtonStyle.Secondary),
                new UiButton("sound-cap", "Play four cues", showCaptionLimit, UiButtonStyle.Secondary),
                new UiButton("sound-settings", "Sound settings", openSettings, UiButtonStyle.Secondary),
                new UiText(status, UiTextStyle.Body, id: StatusId));

        internal static UiSurfaceRequest Request(UiNode content, UiThemeRef? theme) =>
            new UiSurfaceRequest(SurfaceId, "Sound cues", "", width: 600f, height: 560f, content: content).WithTheme(theme);
    }
}
