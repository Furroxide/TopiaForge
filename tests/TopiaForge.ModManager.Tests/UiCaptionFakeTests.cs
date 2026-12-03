using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.TestSupport;

namespace TopiaForge.ModManager.Tests
{
    internal static class UiCaptionFakeTests
    {
        private static readonly UiCaptureViewport Viewport = new UiCaptureViewport(1920, 1080);

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "CaptureCaptionTree")]
        private static extern UiTreeCapture CaptureTree(FakeUiService ui, UiCaptureViewport viewport);

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "EnqueuePendingTurn")]
        private static extern void EnqueuePending(FakeRobotConversationService service,
            ControlledOperation<RobotConversationTurnResult> turn);

        internal static int Run()
        {
            RobotSpeechSharesTheViewerAndReplacesItsLine();
            ThinkingFollowsTheActualConversationTurn();
            ListeningAndResultsStayWithTheRecordingViewer();
            CapturesFollowPagingAndProtectedBubblePlacement();
            HistoryTracksOnlyShownCaptionsAndIsBounded();
            Console.WriteLine("Passed five fake caption scenarios and settled allocation proof.");
            return 5;
        }

        private static void RobotSpeechSharesTheViewerAndReplacesItsLine()
        {
            using var context = new FakeModContext();
            using var observer = new FakeModContext();
            var ui = context.Ui;
            var kit = new FakeRobotKit(context.Lifetime);
            context.Scenes.Load("Caption fixture room");
            context.LocalPlayer.Snapshot = Looking(Vec3.Zero, new Vec3(0, 0, 1));
            var robot = Spawn(kit, new Vec3(0, 0, 6));
            var speaker = new UiSpeaker("Dispatch", new UiIdentityRef("sky"));
            Require(robot.SetCaptionSpeaker(speaker).Succeeded && robot.SayAsync("First transmission").GetAwaiter().GetResult().Value,
                "Old SayAsync automatically shows the chosen speaker to the in-earshot fake viewer.");
            var first = ui.CaptureCaptions(Viewport);
            Require(first.Band.Count == 1 && first.Bubbles.Count == 1 &&
                first.Band[0].Speaker == "Dispatch" && first.Band[0].Identity == "sky" &&
                first.Band[0].Tags.Count == 0 && first.Bubbles[0].Lines.Single() == "First transmission" &&
                ui.Captions.Single().Request.Speaker == speaker && observer.Ui.CaptureCaptions(Viewport).Band.Count == 0,
                "The same context owns the band, projected bubble and visible history. Other viewers receive nothing.");

            Require(robot.SayAsync("Replacement transmission", new[] { "radio", "urgent" }).GetAwaiter().GetResult().Value,
                "The original RobotKit extension routes a tagged line to the same local fake UI.");
            var replacement = ui.CaptureCaptions(Viewport);
            Require(replacement.Band.Single().Lines.Single() == "Replacement transmission" &&
                replacement.Bubbles.Single().Tags.SequenceEqual(new[] { "radio", "urgent" }) &&
                first.Band[0].Lines[0] == "First transmission" && ui.Captions.Count == 2,
                "A later line replaces this robot's prior caption, and earlier capture results remain immutable.");

            ui.SetCaptionSettings(captions: false, speakerNames: false);
            var bubbleOnly = ui.CaptureCaptions(Viewport);
            Require(bubbleOnly.Band.Count == 0 && bubbleOnly.Bubbles.Single().Speaker == null && bubbleOnly.Bubbles[0].Identity == null,
                "Caption-off and hidden names affect only their own viewer settings.");
            ui.SetCaptionSettings(bubbles: false);
            context.LocalPlayer.Snapshot = Looking(Vec3.Zero, new Vec3(0, 0, -1));
            Require(ui.CaptureCaptions(Viewport).Band.Single().Direction == "Behind" && ui.CaptureCaptions(Viewport).Bubbles.Count == 0,
                "Offscreen direction uses the fake local camera and bubbles follow their independent toggle.");

            Require(robot.SetCaptionSpeaker(null).Succeeded && robot.SayAsync("Restored speaker", default).GetAwaiter().GetResult().Value &&
                ui.CaptureCaptions(Viewport).Band.Single().Speaker == "Robot",
                "The legacy default call is untagged and null restores the default speaker.");

            var before = ui.Captions.Count;
            Require(robot.SayAsync("Invalid tags", new[] { "one", "two", "three" }).GetAwaiter().GetResult().ErrorCode ==
                ModErrorCode.InvalidArgument, "Invalid tags are rejected by the real SDK extension.");
            kit.Agents.RunAsGuest(() =>
            {
                Require(robot.SetCaptionSpeaker(new UiSpeaker("Forbidden")).ErrorCode == ModErrorCode.NotAuthoritative &&
                    robot.SayAsync("Forbidden speech").GetAwaiter().GetResult().ErrorCode == ModErrorCode.NotAuthoritative,
                    "Guest-origin calls cannot impersonate the host robot.");
            });
            context.LocalPlayer.Snapshot = Looking(new Vec3(0, 0, 100), new Vec3(0, 0, 1));
            var inaudible = robot.SayAsync("Nobody heard this").GetAwaiter().GetResult();
            Require(inaudible.Succeeded && !inaudible.Value && ui.Captions.Count == before,
                "Unavailable listeners do not receive a caption or change the recorded history.");
        }

        private static void ThinkingFollowsTheActualConversationTurn()
        {
            using var context = new FakeModContext();
            using var observer = new FakeModContext();
            var ui = context.Ui;
            var kit = new FakeRobotKit(context.Lifetime);
            context.Scenes.Load("Caption fixture room");
            context.LocalPlayer.Snapshot = Looking(Vec3.Zero, new Vec3(0, 0, 1));
            var robot = Spawn(kit, new Vec3(0, 0, 6));
            Require(robot.SetCaptionSpeaker(new UiSpeaker("Operator")).Succeeded, "The real fake agent accepts its host's speaker.");
            using var conversation = Conversation(kit, robot);

            using var first = new ControlledOperation<RobotConversationTurnResult>();
            EnqueuePending(kit.Conversations, first);
            var submit = conversation.SubmitAsync("Private player question");
            var thinking = ui.CaptureCaptions(Viewport);
            Require(!submit.IsCompleted && thinking.Band.Count == 0 && thinking.Bubbles.Single().Thinking &&
                thinking.Bubbles[0].Speaker == "Operator" && thinking.Bubbles[0].Lines.Single() == "Thinking" &&
                thinking.Bubbles[0].HidesAt == 30d && CaptureTree(ui, Viewport).Nodes.Any(node => node.Kind == "CaptionThinkingDots"),
                "An actual pending WithSpeaker turn shows animated thinking only at the onscreen robot.");

            Require(ui.ApplyAccessibility(new UiAccessibilityPreferences(reducedMotion: true)).Succeeded, "Reduced motion is available.");
            ui.SetCaptionSettings(bubbles: false);
            var still = ui.CaptureCaptions(Viewport);
            Require(still.Band.Single().Thinking && still.Band[0].Lines.Single() == "… Thinking" &&
                !CaptureTree(ui, Viewport).Nodes.Any(node => node.Kind == "CaptionThinkingDots") && still.Bubbles.Count == 0,
                "Reduced motion substitutes static thinking, and bubbles-off moves it to the band.");

            Require(robot.SayAsync("Independent line").GetAwaiter().GetResult().Value &&
                ui.CaptureCaptions(Viewport).Band.Any(cue => cue.Thinking),
                "A line from the same robot may coexist with its pending thinking cue.");

            first.Fail(ModErrorCode.External, "Fixture failure");
            var failed = submit.GetAwaiter().GetResult();
            var afterFailure = ui.CaptureCaptions(Viewport).Band;
            Require(failed.ErrorCode == ModErrorCode.External && afterFailure.Count == 1 &&
                afterFailure[0].Lines.Single() == "Independent line",
                "A failed turn retires its own thinking cue and preserves the robot's separate spoken line.");

            using var cancelled = new ControlledOperation<RobotConversationTurnResult>();
            using var cancellation = new CancellationTokenSource();
            EnqueuePending(kit.Conversations, cancelled);
            var second = conversation.SubmitAsync("Another private prompt", cancellation.Token);
            Require(ui.CaptureCaptions(Viewport).Band.Any(cue => cue.Thinking), "Each pending turn starts its own cue.");
            cancellation.Cancel();
            Require(second.GetAwaiter().GetResult().ErrorCode == ModErrorCode.Cancelled &&
                !ui.CaptureCaptions(Viewport).Band.Any(cue => cue.Thinking), "Caller cancellation clears its exact cue.");

            using var timed = new ControlledOperation<RobotConversationTurnResult>();
            EnqueuePending(kit.Conversations, timed);
            var third = conversation.SubmitAsync("Long turn");
            context.AdvanceFrame(TimeSpan.FromSeconds(30));
            Require(!third.IsCompleted && ui.CaptureCaptions(Viewport).Band.Count == 0,
                "Thinking expires at 30 seconds without ending the underlying turn.");
            timed.Succeed(new RobotConversationTurnResult("Reply stays in result", "reply",
                new System.Collections.Generic.Dictionary<string, string>()));
            Require(third.GetAwaiter().GetResult().Succeeded && observer.Ui.Captions.Count == 0 &&
                ui.Captions.All(caption => !caption.Request.Text.Contains("Private", StringComparison.Ordinal) &&
                    !caption.Request.Text.Contains("Reply", StringComparison.Ordinal)),
                "Completing the turn does not caption the private prompt or unspoken reply.");

            using var retiring = new ControlledOperation<RobotConversationTurnResult>();
            EnqueuePending(kit.Conversations, retiring);
            var fourth = conversation.SubmitAsync("Disposed turn");
            Require(ui.CaptureCaptions(Viewport).Band.Single().Thinking, "The next pending turn is visible.");
            conversation.Dispose();
            Require(fourth.GetAwaiter().GetResult().ErrorCode == ModErrorCode.Cancelled &&
                ui.CaptureCaptions(Viewport).Band.Count == 0 && kit.Conversations.ActiveConversationCount == 0,
                "Conversation disposal clears only its pending cue and releases the existing resource.");
        }

        private static void ListeningAndResultsStayWithTheRecordingViewer()
        {
            using var context = new FakeModContext();
            using var observer = new FakeModContext();
            var kit = new FakeRobotKit(context.Lifetime);
            var input = kit.DialogueInput;
            var ui = context.Ui;
            var voice = input.BeginVoiceCapture().Value!;
            var listening = ui.CaptureCaptions(Viewport).Band.Single();
            Require(listening.Listening && listening.Speaker == "You" && listening.Lines.Single() == "Listening" &&
                double.IsPositiveInfinity(listening.HidesAt) && CaptureTree(ui, Viewport).Nodes.Any(node => node.Kind == "CaptionMicrophone"),
                "BeginVoiceCapture shows the local microphone, speaker and Listening status for the recording lifetime.");

            const string raw = "Radio\ncheck";
            input.NextTranscript = raw;
            Require(voice.StopAsync().GetAwaiter().GetResult().Value!.Text == raw && input.ActiveCaptureCount == 0,
                "The original voice result and capture lifetime are preserved.");
            var heardBand = ui.CaptureCaptions(Viewport).Band;
            Require(heardBand.Count == 1, "Heard replaces the microphone row instead of appending a second row.");
            var heard = heardBand[0];
            Require(heard.Speaker == "You" && heard.Lines.Single() == "Radio check" && !heard.Listening &&
                heard.Tags.SequenceEqual(new[] { "heard" }) && observer.Ui.Captions.Count == 0 &&
                ui.CaptureCaptions(Viewport).Bubbles.Count == 0 && observer.Ui.CaptureCaptions(Viewport).Band.Count == 0,
                "The heard result replaces the exact mic row, uses sanitized display text and stays local.");

            context.AdvanceFrame(TimeSpan.FromSeconds(4));
            var earlier = input.BeginVoiceCapture().Value!;
            var later = input.BeginVoiceCapture().Value!;
            input.NextTranscript = "Superseded transcript";
            earlier.StopAsync().GetAwaiter().GetResult();
            Require(ui.CaptureCaptions(Viewport).Band.Single().Listening &&
                ui.Captions.All(caption => caption.Request.Text != "Superseded transcript"),
                "A superseded mic completion cannot overwrite the current recording.");
            input.NextTranscript = " ";
            Require(later.StopAsync().GetAwaiter().GetResult().ErrorCode == ModErrorCode.NotFound,
                "An empty fake transcript retains the pre-existing input result.");
            var missed = ui.CaptureCaptions(Viewport).Band.Single();
            Require(!missed.Listening && missed.Kind == UiCaptionKind.Sound && missed.Speaker == null &&
                missed.Lines.Single() == "[Didn't catch that]" && missed.HidesAt == ui.ClockTime + 2d,
                "The current recording becomes a two-second sound caption when nothing was heard.");
            context.AdvanceFrame(TimeSpan.FromSeconds(1));
            Require(ui.CaptureCaptions(Viewport).Band.Count == 1, "The miss remains during its two-second reading interval.");
            context.AdvanceFrame(TimeSpan.FromSeconds(1));
            Require(ui.CaptureCaptions(Viewport).Band.Count == 0, "The miss expires exactly at two seconds.");

            using var cancelled = input.BeginVoiceCapture().Value!;
            using var signal = new CancellationTokenSource();
            signal.Cancel();
            input.NextTranscript = "Cancelled private transcript";
            var result = cancelled.StopAsync(signal.Token).GetAwaiter().GetResult();
            var cancelledBand = ui.CaptureCaptions(Viewport).Band;
            Require(result.ErrorCode == ModErrorCode.Cancelled && cancelledBand.Count == 1 &&
                cancelledBand[0].Lines.SequenceEqual(new[] { "[Didn't catch that]" }) &&
                ui.Captions.All(caption => caption.Request.Text != "Cancelled private transcript") &&
                observer.Ui.CaptureCaptions(Viewport).Band.Count == 0,
                "An explicit fake StopAsync cancellation shows only its local missed caption.");
            context.AdvanceFrame(TimeSpan.FromSeconds(2));
            Require(ui.CaptureCaptions(Viewport).Band.Count == 0, "The cancelled recording's missed caption expires in two seconds.");
            using var abandoned = input.BeginVoiceCapture().Value!;
            abandoned.Dispose();
            Require(ui.CaptureCaptions(Viewport).Band.Count == 0 && input.ActiveCaptureCount == 0,
                "Disposing a recording without StopAsync clears its private cue quietly.");
            ui.SetCaptionSettings(captions: false);
            var hiddenCount = ui.Captions.Count;
            using var hidden = input.BeginVoiceCapture().Value!;
            input.NextTranscript = "Hidden by viewer setting";
            Require(hidden.StopAsync().GetAwaiter().GetResult().Succeeded &&
                ui.CaptureCaptions(Viewport).Band.Count == 0 && ui.Captions.Count == hiddenCount,
                "Only visible captions enter the local history when the viewer has captions disabled.");
        }

        private static void CapturesFollowPagingAndProtectedBubblePlacement()
        {
            using var context = new FakeModContext();
            var ui = context.Ui;
            var kit = new FakeRobotKit(context.Lifetime);
            context.Scenes.Load("Caption fixture room");
            context.LocalPlayer.Snapshot = Looking(Vec3.Zero, new Vec3(0, 0, 1));
            var left = Spawn(kit, new Vec3(-.1f, 0, 6));
            var right = Spawn(kit, new Vec3(.1f, 0, 6));
            Require(left.SayAsync("Left signal").GetAwaiter().GetResult().Value &&
                right.SayAsync("Right signal").GetAwaiter().GetResult().Value,
                "Two nearby robots contribute separate captions.");
            var projected = CaptureTree(ui, Viewport);
            var bubbles = projected.Nodes.Where(node => node.Kind == "CaptionBubble").ToArray();
            Require(ui.CaptureCaptions(Viewport).Bubbles.Count == 2 && bubbles.Length == 2 &&
                (bubbles[0].Y + bubbles[0].Height <= bubbles[1].Y || bubbles[1].Y + bubbles[1].Height <= bubbles[0].Y) &&
                projected.CheckAccessibility().Count == 0,
                "Structured capture sees both bubbles and the older one clears the newer bubble's paint.");

            context.Scenes.Load("Caption paging room");
            Require(ui.CaptureCaptions(Viewport).Band.Count == 0 && ui.Captions.Count == 2,
                "Scene replacement retires old paint and preserves the bounded inspection history.");
            Require(ui.ApplyAccessibility(new UiAccessibilityPreferences(highContrast: true, uiScale: 2, reducedMotion: true)).Succeeded,
                "The requested high contrast and scale are available.");
            ui.SetCaptionSettings(large: true, speakerNames: false);
            var longLine = new UiCaptionRequest(new string('W', 512), new UiSpeaker("Hidden")).WithTags(new[] { "fixture" });
            Require(((IUiService)ui).Captions.Show(longLine).Succeeded, "The real mod interface admits long plain captions.");
            var current = ui.CaptureCaptions(Viewport).Band.Single();
            var pages = current.Pages;
            Require(pages > 1, "The long caption is paged at scale two.");
            var length = 0;
            for (var page = 1; page <= pages; page++)
            {
                Require(current.Page == page && current.Pages == pages && current.Lines.Count is >= 1 and <= 2 &&
                    current.Speaker == null && current.Tags.SequenceEqual(new[] { "fixture" }) &&
                    CaptureTree(ui, Viewport).CheckAccessibility().Count == 0,
                    "Captured pages expose the same large, readable lines and viewer settings as the accessibility tree.");
                length += current.Lines.Sum(line => line.Length);
                context.AdvanceFrame(TimeSpan.FromSeconds(current.HidesAt - ui.ClockTime + .02));
                if (page != pages) current = ui.CaptureCaptions(Viewport).Band.Single();
            }

            Require(ui.CaptureCaptions(Viewport).Band.Count == 0 && length == 512 && ui.Captions.Count == 3,
                "Paging presents all 512 text units once and records one caption in history.");
        }

        private static void HistoryTracksOnlyShownCaptionsAndIsBounded()
        {
            using var context = new FakeModContext();
            var ui = context.Ui;
            var history = ui.Captions;
            var mod = ((IUiService)ui).Captions;
            var first = new UiCaptionRequest("First hold").WithMinimumDuration(15);
            Require(mod.Show(first).Succeeded && mod.Show(new UiCaptionRequest("Second hold").WithMinimumDuration(15)).Succeeded &&
                mod.Show(new UiCaptionRequest("Queued")).Succeeded && history.Count == 2 && ui.CaptureCaptions(Viewport).Queued == 1,
                "The public history records two shown cues and never includes a waiting caption.");
            context.AdvanceFrame(TimeSpan.FromSeconds(15));
            Require(history.Count == 3 && history[2].Request.Text == "Queued" && history[2].ShownAt == 15d,
                "A waiting caption enters history at actual presentation time.");

            for (var index = 0; index < 260; index++)
            {
                context.AdvanceFrame(TimeSpan.FromSeconds(4));
                Require(mod.Show(new UiCaptionRequest("Caption " + index)).Succeeded, "Timed admissions replenish the normal mod budget.");
            }

            Require(ReferenceEquals(history, ui.Captions) && history.Count == 256 &&
                history[0].Request.Text == "Caption 4" && history[255].Request.Text == "Caption 259",
                "The stable read-only history maintains exactly the last 256 captions, oldest first.");
            var settled = AllocationProbe.Measure("settled fake captions and history", () =>
            {
                ui.SetCaptionSettings();
                if (ui.Captions.Count != 256) throw new InvalidOperationException("The visible history changed at rest.");
            }, frames: 4096, warmups: 64);
            Require(settled == 0, "Unchanged caption processing and history reads allocate no bytes.");
            Console.WriteLine("Fake caption settings, presentation tick and history allocated " + settled + " B over 4096 calls.");
        }

        private static PlayerSnapshot Looking(Vec3 position, Vec3 direction) =>
            new PlayerSnapshot(position, new Ray(position, direction));

        private static IRobotAgent Spawn(FakeRobotKit kit, Vec3 position) =>
            kit.Agents.Spawn(new RobotAgentSpawnRequest(position)).Value!;

        private static IRobotConversation Conversation(FakeRobotKit kit, IRobotAgent robot) =>
            kit.Conversations.BeginConversation(new RobotConversationRequest("Private turn fixture", new[] { "reply" }, maxTurns: 10)
                .WithSpeaker(robot)).Value!;

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
