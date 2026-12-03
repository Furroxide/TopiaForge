using System;
using System.Collections.Generic;
using TopiaForge.Mods;

namespace TopiaForge.UiGallery.Pages
{
    internal enum CaptionExample
    {
        Speech, LongLine, Queue, Sound, Anchored, ThinkingBubble, ThinkingBand, Listening, Heard, Missed,
    }

    internal static class CaptionGalleryPages
    {
        internal const string Id = "gallery-captions";
        internal const float AnchorRange = 20f;
        internal const string AimAtEntity = "Aim at a nearby robot or prop before opening this example.";
        internal const string LongLine = "The survey relay is clear beyond the ridge. Follow the blue cable past the " +
            "broken pump and leave the west hatch closed. If the warning bell rings, wait beside the supply " +
            "crate until the spotter returns. Bring the spare battery back by the lower path. The far staircase " +
            "is blocked, but the landing beside the lift is open. Look for the yellow lamp at the next door. " +
            "When you find it, leave a marker for the rest of the team and call in your position before you move on.";
        private static readonly UiIdentityRef Sky = new UiIdentityRef("sky");
        private static readonly UiIdentityRef Pine = new UiIdentityRef("pine");

        internal static UiSurfaceRequest Controls(Action<CaptionExample> show) =>
            new UiSurfaceRequest(Id, "Captions", "", UiSurfaceKind.Window, 760f, 410f,
                new UiColumn(new UiGrid(new UiNode[]
                {
                    Button(CaptionExample.Speech, "Scripted robot line", show),
                    Button(CaptionExample.LongLine, "Long line", show),
                    Button(CaptionExample.Queue, "Two speakers and queue", show),
                    Button(CaptionExample.Sound, "Sound caption", show),
                    Button(CaptionExample.Anchored, "Caption an aimed entity", show),
                    Button(CaptionExample.ThinkingBubble, "Thinking bubble", show),
                    Button(CaptionExample.ThinkingBand, "Thinking in the band", show),
                    Button(CaptionExample.Listening, "Start a listening sample", show),
                    Button(CaptionExample.Heard, "Finish with sample text", show),
                    Button(CaptionExample.Missed, "Finish with no text", show),
                }, 260f, maximumColumns: 2),
                new UiText("Open Accessibility in the manager to change caption size, speaker names, or speech bubbles.",
                    UiTextStyle.Label)));

        internal static string ButtonId(CaptionExample example) => example switch
        {
            CaptionExample.Speech => "gallery-caption-speech",
            CaptionExample.LongLine => "gallery-caption-long",
            CaptionExample.Queue => "gallery-caption-queue",
            CaptionExample.Sound => "gallery-caption-sound",
            CaptionExample.Anchored => "gallery-caption-anchor",
            CaptionExample.ThinkingBubble => "gallery-caption-thinking-bubble",
            CaptionExample.ThinkingBand => "gallery-caption-thinking-band",
            CaptionExample.Listening => "gallery-caption-listening",
            CaptionExample.Heard => "gallery-caption-heard",
            CaptionExample.Missed => "gallery-caption-missed",
            _ => throw new ArgumentOutOfRangeException(nameof(example)),
        };

        internal static IReadOnlyList<UiCaptionRequest> Requests(CaptionExample example, bool survival, IEntity? source = null)
        {
            var speaker = new UiSpeaker("Survey robot", survival ? Pine : Sky);
            return example switch
            {
                CaptionExample.Speech => new[] { new UiCaptionRequest("The relay is back online.", speaker)
                    .WithTags(new[] { "radio", "survey" }).WithMinimumDuration(5) },
                CaptionExample.LongLine => new[] { new UiCaptionRequest(LongLine, speaker).WithMinimumDuration(15) },
                CaptionExample.Queue => new[]
                {
                    new UiCaptionRequest("The lower path is clear.", speaker).WithMinimumDuration(4),
                    new UiCaptionRequest("I have the spare battery.", new UiSpeaker("Spotter")).WithMinimumDuration(4),
                    new UiCaptionRequest("Leave it beside the lift.", speaker),
                    new UiCaptionRequest("On my way.", new UiSpeaker("Spotter")),
                },
                CaptionExample.Sound => new[] { new UiCaptionRequest("warning bell rings", kind: UiCaptionKind.Sound)
                    .WithMinimumDuration(5) },
                CaptionExample.Anchored when source != null => new[] { new UiCaptionRequest("Look for the lamp by the lift.", speaker)
                    .WithTags(new[] { "survey" }).WithSource(source).WithMinimumDuration(12) },
                _ => throw new ArgumentOutOfRangeException(nameof(example)),
            };
        }

        private static UiButton Button(CaptionExample example, string label, Action<CaptionExample> show) =>
            new UiButton(ButtonId(example), label, () => show(example), UiButtonStyle.Secondary);
    }
}
