using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.TestSupport;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiKitCaptureTests
    {
        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "AdvanceCaptions")]
        private static extern void AdvancePrivateCaptionFixture(FakeUiService viewer);

        private static void CapturePrivateVoiceReservation(FakeModContext context, UiCaptureViewport viewport,
            List<UiTreeCapture> frames, float pixels, int height)
        {
            var ui = context.Ui;
            var captions = ((IUiService)ui).Captions;
            using var lower = Make(ui, new UiSurfaceRequest("private-voice-hud", "Local watch", "",
                UiSurfaceKind.Hud, 240f, 112f, new UiText("Relay clear", UiTextStyle.Label))
                .WithHudAnchor(UiHudAnchor.Bottom).WithHudVisibility(UiHudVisibility.Always));
            var noVoice = RecordHud();
            var voice = new FakePlayerDialogueInputService(context.Lifetime);
            Check(RecordHud() == noVoice, "Constructing a dialogue service leaves space available until its capability is registered.");
            using var publisher = context.Extensions.Register<IPlayerDialogueInputService>(voice).Value!;
            var empty = RecordHud();
            Check(empty < noVoice && ui.CaptureCaptions(viewport).Band.Count == 0,
                "Voice capability reserves an empty private row before any recording.");

            for (var index = 0; index < 10; index++)
            {
                if (index == 8) Step(.5);
                Check(captions.Show(new UiCaptionRequest("Reading " + index).WithMinimumDuration(15d)).Succeeded,
                    "A full ordinary band and eight-item queue are admitted.");
            }
            var before = Take();
            var visible = ui.CaptureCaptions(viewport);
            var dock = RecordHud();
            var ordinary = before.Nodes.Where(node => node.Kind == "CaptionBand").ToDictionary(node => node.SemanticLabel);
            Check(visible.Band.Count == 2 && visible.Queued == 8, "The ordinary caption queue is saturated before voice input.");

            voice.NextTranscript = "A private relay inspection returned stable status";
            using (var recording = voice.BeginVoiceCapture().Value!)
            {
                var listening = Take();
                var captured = ui.CaptureCaptions(viewport);
                Check(recording.IsRecording && captured.Band.Count == 3 && captured.Band.Last().Listening &&
                    captured.Band.Last().Speaker == "You" && captured.Queued == 8 &&
                    listening.Nodes.Any(node => node.Kind == "CaptionMicrophone"),
                    "Listening has a separate row immediately despite both readings and a saturated queue.");
                AssertStable(listening, captured);
                var allocated = AllocationProbe.Measure("settled Fake private caption", () => AdvancePrivateCaptionFixture(ui), 4096, 32);
                Check(allocated == 0, "Publishing a private Fake row creates no settled allocations.");
                Check(recording.StopAsync().GetAwaiter().GetResult().Succeeded, "The headless capture returns the authored fixture text.");
            }

            var heard = Take();
            var heardFacts = ui.CaptureCaptions(viewport);
            Check(heardFacts.Band.Last().Tags.SequenceEqual(new[] { "heard" }) && heardFacts.Band.Last().Speaker == "You" &&
                string.Join(" ", heardFacts.Band.Last().Lines) == voice.NextTranscript,
                "The private outcome replaces Listening with the full tagged readable transcript at stop.");
            AssertStable(heard, heardFacts);

            voice.NextTranscript = string.Empty;
            using var next = voice.BeginVoiceCapture().Value!;
            Check(Take().Nodes.Any(node => node.Kind == "CaptionMicrophone"), "A new recording replaces the previous private outcome immediately.");
            Check(!next.StopAsync().GetAwaiter().GetResult().Succeeded, "An empty local recording has the expected miss.");
            var missed = Take();
            var missedFacts = ui.CaptureCaptions(viewport);
            Check(missedFacts.Band.Last().Lines.Single() == "[Didn't catch that]" &&
                Math.Abs(missedFacts.Band.Last().HidesAt - ui.ClockTime - 2d) < .001,
                "Stopping a miss publishes the private cue and exact two-second deadline immediately.");
            AssertStable(missed, missedFacts);
            Step(1.99);
            AssertStable(Take(), ui.CaptureCaptions(viewport));
            Step(.02);
            Check(Take().Nodes.Count(node => node.Kind == "CaptionBand") == 2 && RecordHud() == dock,
                "When the miss expires the empty row stays reserved and both ordinary readings continue.");
            Step(13);
            Check(Take().Nodes.Where(node => node.Kind == "CaptionText").Select(node => node.Text)
                .SequenceEqual(new[] { "Reading 2", "Reading 3" }), "Private work preserves the ordinary queue order and deadlines.");

            using var sceneRecording = voice.BeginVoiceCapture().Value!;
            context.Scenes.Load("Caption Gallery final");
            Check(Take().Nodes.Count == 0 && RecordHud() == empty, "Scene exit clears private and ordinary cues and keeps the new scene's capability reservation.");
            voice.IsVoiceAvailable = false;
            Check(RecordHud() == noVoice, "An unavailable dialogue input releases the private row.");
            voice.IsVoiceAvailable = true;
            Check(RecordHud() == empty, "Restoring the registered capability reserves the empty row again.");
            publisher.Dispose();
            Check(RecordHud() == noVoice, "Retiring the capability registration releases the private row and its cue.");

            UiTreeCapture Take()
            {
                var frame = CaptureCaptionTree(ui, viewport);
                frames.Add(frame);
                return frame;
            }

            float RecordHud()
            {
                var frame = lower.Capture(viewport);
                frames.Add(frame);
                return frame.Nodes[0].Y;
            }

            void AssertStable(UiTreeCapture capture, UiCaptionCapture facts)
            {
                var priv = capture.Nodes.Single(node => node.Kind == "CaptionBand" && node.Path == "/captions/voice[0]");
                Check(facts.Queued == 8 && facts.Band.Count == 3 &&
                    facts.Band.Take(2).Select(item => item.HidesAt).SequenceEqual(visible.Band.Select(item => item.HidesAt)) &&
                    capture.Nodes.Where(node => node.Kind == "CaptionBand" && node.Path != priv.Path).All(node =>
                        node.Y == ordinary[node.SemanticLabel].Y && node.Y + node.Height + 8f * pixels <= priv.Y + .002f) &&
                    Math.Abs(priv.Y + priv.Height - (.88f * height - 16f * pixels)) < .003f && RecordHud() == dock,
                    "The private row and subtitle area stay disjoint while ordinary bounds, timers and the HUD dock are stable.");
            }

            void Step(double time) => context.AdvanceFrame(TimeSpan.FromSeconds(time));
        }
    }
}