using System;
using System.Linq;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;
using TopiaForge.Mods.Testing;
using TopiaForge.Mods.UnityUi;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiKitCaptureTests
    {
        private static void CaptureAutomaticCaptionExamples(FakeUiService ui, Action<CaptionExample> press,
            Func<UiTreeCapture> take, Action<double> step, bool reduced)
        {
            const string speaker = "Survey robot:";
            var thinkingText = reduced ? "… Thinking" : "Thinking";
            ConfigureCaptionViewer(ui, CaptionCameraForward, captions: true, bubbles: true, large: false, speakerNames: true);
            press(CaptionExample.ThinkingBubble);
            step(.25);
            var bubble = take();
            Check(CaptionPart(bubble, "CaptionBubble").IsRendered &&
                bubble.Nodes.All(node => node.Kind != "CaptionBand") &&
                CaptionPart(bubble, "CaptionSpeaker").Text == speaker &&
                CaptionPart(bubble, "CaptionText").Text == thinkingText &&
                bubble.Nodes.Any(node => node.Kind == "CaptionThinkingDots") == !reduced,
                "An on-screen thinker has a bubble with the full or reduced-motion cue.");

            ConfigureCaptionViewer(ui, CaptionCameraRight, captions: true, bubbles: true, large: false, speakerNames: true);
            var turned = take();
            Check(CaptionPart(turned, "CaptionBand").IsRendered &&
                turned.Nodes.All(node => node.Kind != "CaptionBubble") &&
                CaptionPart(turned, "CaptionDirection").SemanticLabel == "Left" &&
                CaptionPart(turned, "CaptionText").Text == thinkingText,
                "The same thinking cue follows the source from bubble to band as the viewer turns.");

            press(CaptionExample.ThinkingBand);
            step(.25);
            var band = take();
            Check(CaptionPart(band, "CaptionBand").IsRendered &&
                band.Nodes.All(node => node.Kind is not ("CaptionBubble" or "CaptionDirection")) &&
                CaptionPart(band, "CaptionText").Text == thinkingText,
                "The band sample shows the thinking state without an entity anchor.");

            press(CaptionExample.Listening);
            step(.25);
            var listening = take();
            Check(CaptionPart(listening, "CaptionText").Text == "Listening" &&
                CaptionPart(listening, "CaptionSpeaker").Text == "You:" &&
                CaptionPart(listening, "CaptionMicrophone").IsRendered,
                "The voice preview shows the local player's microphone cue in its private row.");
            press(CaptionExample.Heard);
            var heard = take();
            Check(CaptionPart(heard, "CaptionText").Text == UiGalleryCaptionSamples.Transcript &&
                CaptionPart(heard, "CaptionSpeaker").Text == "You:" &&
                CaptionPart(heard, "CaptionTagText").Text == "heard" &&
                heard.Nodes.All(node => node.Kind != "CaptionMicrophone"),
                "Completing the fixed sample replaces Listening with the tagged local transcript.");
            step(5);
            Check(take().Nodes.Count == 0, "The heard sample retires after its reading time.");

            press(CaptionExample.Listening);
            step(.25);
            Check(CaptionPart(take(), "CaptionMicrophone").IsRendered, "A second sample has its own microphone cue.");
            press(CaptionExample.Missed);
            var missed = take();
            Check(CaptionPart(missed, "CaptionText").Text == "[Didn't catch that]" &&
                missed.Nodes.All(node => node.Kind is not ("CaptionMicrophone" or "CaptionSpeaker")),
                "Finishing the next sample without text replaces Listening with the bracketed missed cue.");
            step(1.98);
            Check(CaptionPart(take(), "CaptionText").Text == "[Didn't catch that]", "The missed cue lives for two seconds.");
            step(.04);
            Check(take().Nodes.Count == 0, "The missed cue is cleared after two seconds.");

            ConfigureCaptionViewer(ui, CaptionCameraForward, captions: false, bubbles: true, large: false, speakerNames: true);
            press(CaptionExample.Listening);
            Check(take().Nodes.Count == 0, "The voice preview respects the viewer's captions-off preference.");
            press(CaptionExample.Missed);
            step(2.1);
            ConfigureCaptionViewer(ui, CaptionCameraForward, captions: true, bubbles: true, large: false, speakerNames: true);
            Check(take().Nodes.Count == 0, "A completed private cue does not replay when captions turn on.");
        }

        private sealed class FakeGalleryCaptionPreview : IUiGalleryCaptionPreview
        {
            private readonly FakeUiService viewer;
            private readonly object thinkingSampleKey = new object();

            internal FakeGalleryCaptionPreview(FakeUiService viewer) => this.viewer = viewer;

            public IDisposable? BeginThinkingSample(IEntity? source) =>
                BeginFakeGalleryThinking(viewer, UiGalleryCaptionSamples.Thinking(source), thinkingSampleKey);

            public UiGalleryListeningSample? BeginListeningSample() =>
                ((IUiService)viewer as IInternalLocalCaptionInput)?.BeginListeningCaption() is { } cue
                    ? new UiGalleryListeningSample(cue)
                    : null;
        }
    }
}
