using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.TestSupport;

namespace TopiaForge.ModManager.Tests
{
    internal static class UiThinkingCaptionFakeTests
    {
        private const int ViewportHeight = 1080;
        private static readonly UiCaptureViewport Viewport = new UiCaptureViewport(1920, ViewportHeight);

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "CaptureCaptionTree")]
        private static extern UiTreeCapture CaptureTree(FakeUiService ui, UiCaptureViewport viewport);

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "EnqueuePendingTurn")]
        private static extern void EnqueuePending(FakeRobotConversationService service,
            ControlledOperation<RobotConversationTurnResult> turn);

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "AdvanceCaptions")]
        private static extern void AdvanceCaptions(FakeUiService ui);

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "CaptionFrame")]
        private static extern UiCaptionViewport CaptionFrame(FakeUiService ui, UiCaptureViewport viewport);

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "VisitCaptionRows")]
        private static extern int VisitCaptionRows(FakeUiService ui, UiCaptionViewport frame,
            List<UiCapturedNode>? nodes, List<UiCapturedCaption>? band, List<UiCapturedCaption>? bubbles);

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "ShowTargetedCaption")]
        private static extern OperationResult<bool> ShowTargetedCaption(FakeUiService viewer, UiCaptionRequest request, FakeUiService origin);

        internal static int Run()
        {
            ConcurrentTurnsKeepIndependentLifetimes();
            ThoughtAndSpeechShareOneBubble(speechFirst: true);
            ThoughtAndSpeechShareOneBubble(speechFirst: false);
            ThoughtAndSourcedSoundShareOneBubble();
            ThoughtRequiresExactOwnerAndSource(differentOwner: true);
            ThoughtRequiresExactOwnerAndSource(differentOwner: false);
            Console.WriteLine("Passed six concurrent fake thinking caption scenarios.");
            return 6;
        }

        private static void ConcurrentTurnsKeepIndependentLifetimes()
        {
            using var context = new FakeModContext();
            using var unrelated = new FakeModContext();
            var kit = new FakeRobotKit(context.Lifetime);
            var robot = SetUpActor(context, kit);
            using var firstSession = Begin(kit, robot);
            using var secondSession = Begin(kit, robot);
            using var older = new ControlledOperation<RobotConversationTurnResult>();
            using var newer = new ControlledOperation<RobotConversationTurnResult>();
            EnqueuePending(kit.Conversations, older);
            var olderTurn = firstSession.SubmitAsync("Older private prompt");
            context.AdvanceFrame(TimeSpan.FromSeconds(1));
            EnqueuePending(kit.Conversations, newer);
            var newerTurn = secondSession.SubmitAsync("Newer private prompt");
            var ui = context.Ui;
            var together = ui.CaptureCaptions(Viewport);
            Require(together.Bubbles.Count == 1 && together.Bubbles[0].Thinking &&
                together.Bubbles[0].HidesAt == 31d && ui.Captions.Count == 1 && together.Queued == 0,
                "Same-actor turns share one admitted thinking cue, its latest deadline and one history occurrence.");

            var allocated = AllocationProbe.Measure("settled concurrent fake thinking",
                () => AdvanceCaptions(ui), frames: 4096, warmups: 64);
            Require(allocated == 0, "Two unchanged thinking occurrences allocate no bytes during presentation ticks.");
            Console.WriteLine("Concurrent fake thinking allocated " + allocated + " B over 4096 settled ticks.");

            newer.Fail(ModErrorCode.External, "Fixture newer failure");
            Require(newerTurn.GetAwaiter().GetResult().ErrorCode == ModErrorCode.External, "The later turn terminates first.");
            var surviving = ui.CaptureCaptions(Viewport).Bubbles;
            Require(!olderTurn.IsCompleted && surviving.Count == 1 && surviving[0].Thinking && surviving[0].HidesAt == 30d,
                "The newer turn's failure leaves the older thinking cue and its original deadline.");
            firstSession.Dispose();
            Require(olderTurn.GetAwaiter().GetResult().ErrorCode == ModErrorCode.Cancelled &&
                ui.CaptureCaptions(Viewport).Bubbles.Count == 0,
                "Disposing the final pending turn retires the shared thinking cue.");

            using var earlySession = Begin(kit, robot);
            using var lateSession = Begin(kit, robot);
            using var early = new ControlledOperation<RobotConversationTurnResult>();
            using var late = new ControlledOperation<RobotConversationTurnResult>();
            EnqueuePending(kit.Conversations, early);
            var earlyTurn = earlySession.SubmitAsync("Earlier timed prompt");
            context.AdvanceFrame(TimeSpan.FromSeconds(.5));
            EnqueuePending(kit.Conversations, late);
            var lateTurn = lateSession.SubmitAsync("Later timed prompt");
            context.AdvanceFrame(TimeSpan.FromSeconds(29.5));
            var laterOnly = ui.CaptureCaptions(Viewport).Bubbles;
            Require(!earlyTurn.IsCompleted && !lateTurn.IsCompleted && laterOnly.Count == 1 && laterOnly[0].HidesAt == 31.5d,
                "The first 30-second deadline leaves a younger pending occurrence visible.");
            context.AdvanceFrame(TimeSpan.FromSeconds(.5));
            Require(!lateTurn.IsCompleted && ui.CaptureCaptions(Viewport).Bubbles.Count == 0 &&
                unrelated.Ui.Captions.Count == 0 && ui.Captions.Count == 2 &&
                ui.Captions.All(caption => caption.Request.Text == "Thinking"),
                "Every occurrence expires separately without exposing prompts or reaching another viewer.");
        }

        private static void ThoughtAndSpeechShareOneBubble(bool speechFirst)
        {
            using var context = new FakeModContext();
            var kit = new FakeRobotKit(context.Lifetime);
            var robot = SetUpActor(context, kit);
            var ui = context.Ui;
            var roomyView = ViewWithHeadY(robot.HeadPosition, ViewportHeight * .55f);
            context.LocalPlayer.Snapshot = roomyView;
            Require(ui.ApplyAccessibility(new UiAccessibilityPreferences(highContrast: true, uiScale: 2)).Succeeded,
                "The fixture uses high contrast at scale two.");
            using var conversation = Begin(kit, robot);
            using var pending = new ControlledOperation<RobotConversationTurnResult>();
            var longLine = new string('W', 90);
            void Speak() => Require(robot.SayAsync(longLine, new[] { "radio priority check", "network relay verified" }).GetAwaiter().GetResult().Value,
                "The production speech extension delivers an actual paged line to the fake viewer.");

            UiCapturedCaption? speechAtTightAnchor = null;
            if (speechFirst)
            {
                Speak();
                var speechHeight = CaptureTree(ui, Viewport).Nodes.Single(node => node.Kind == "CaptionBubble").Height;
                context.LocalPlayer.Snapshot = ViewWithHeadY(robot.HeadPosition, speechHeight + UiHudViewport.SafeMargin + 24f);
                var tightBubbles = ui.CaptureCaptions(Viewport).Bubbles;
                Require(tightBubbles.Count == 1, "The tight projected anchor still fits the original speech bubble.");
                speechAtTightAnchor = tightBubbles[0];
                ui.SetCaptionSettings(captions: false, bubbles: true);
            }
            EnqueuePending(kit.Conversations, pending);
            var turn = conversation.SubmitAsync("Private prompt");
            if (!speechFirst) Speak();

            if (speechAtTightAnchor != null)
            {
                var fallback = ui.CaptureCaptions(Viewport);
                Require(fallback.Band.Count == 0 && fallback.Bubbles.Count == 1 && !fallback.Bubbles[0].Thinking &&
                    SameSpeech(fallback.Bubbles[0], speechAtTightAnchor) && ui.Captions.Count == 1,
                    "With the band disabled, the tight anchor preserves the exact speech bubble when the combined bubble cannot fit.");
                var fallbackTree = CaptureTree(ui, Viewport);
                Require(fallbackTree.Nodes.Count(node => node.Kind == "CaptionBubble") == 1 &&
                    fallbackTree.Nodes.Where(node => node.Kind == "CaptionText").Select(node => node.Text)
                        .SequenceEqual(speechAtTightAnchor.Lines) &&
                    !fallbackTree.Nodes.Any(node => node.Kind == "CaptionThinkingStatus" || node.Kind == "CaptionThinkingDots") &&
                    fallbackTree.CheckAccessibility().Count == 0,
                    "Accessibility capture matches the unclipped fallback speech and its two original body lines.");
                var allocated = AllocationProbe.Measure("settled tight caption bubble fallback",
                    () => AdvanceCaptions(ui), frames: 4096, warmups: 64);
                Require(allocated == 0, "The unchanged speech-only fallback allocates no bytes while thinking is pending.");
                Console.WriteLine("Tight caption bubble fallback allocated " + allocated + " B over 4096 settled ticks.");

                ui.SetCaptionSettings(captions: true, bubbles: true);
                RequireTightThinkingFallback(context, robot, speechAtTightAnchor);
                context.LocalPlayer.Snapshot = roomyView;
            }

            var mixed = ui.CaptureCaptions(Viewport);
            var spoken = mixed.Band.Single();
            Require(spoken.Lines.Count == 2 && spoken.Pages > 1 && mixed.Bubbles.Count == 1 &&
                mixed.Bubbles[0].Thinking && SameSpeech(mixed.Bubbles[0], spoken) && !spoken.Thinking,
                "A single combined bubble preserves both spoken lines and shows thinking in either onset order.");
            var full = CaptureTree(ui, Viewport);
            var fullBubble = full.Nodes.Single(node => node.Kind == "CaptionBubble");
            var children = full.Nodes.Where(node => node.Path.StartsWith(fullBubble.Path + "/", StringComparison.Ordinal)).ToArray();
            var heading = children.Single(node => node.Kind == "CaptionThinkingStatus");
            var body = children.Where(node => node.Kind == "CaptionText").ToArray();
            Require(heading.Text == "Thinking" && heading.SemanticLabel == "Thinking" &&
                body.Select(node => node.Text).SequenceEqual(spoken.Lines) &&
                heading.TextHeightPixels > 0f && heading.TextHeightPixels < body[0].TextHeightPixels &&
                children.Count(node => node.Kind == "CaptionThinkingDots") == 1 && full.CheckAccessibility().Count == 0,
                "Full motion paints the semantic Label heading and dots with two accessible body rows.");

            if (!speechFirst)
            {
                var speechHeight = full.Nodes.Single(node => node.Kind == "CaptionBand").Height;
                context.LocalPlayer.Snapshot = ViewWithHeadY(robot.HeadPosition, speechHeight + UiHudViewport.SafeMargin + 24f);
                RequireTightThinkingFallback(context, robot, spoken);
                context.LocalPlayer.Snapshot = roomyView;
            }

            Require(ui.ApplyAccessibility(new UiAccessibilityPreferences(highContrast: true, uiScale: 2, reducedMotion: true)).Succeeded,
                "The fixture can switch to reduced motion without disturbing the active cue.");
            ui.SetCaptionSettings(speakerNames: false);
            var still = ui.CaptureCaptions(Viewport);
            var stillTree = CaptureTree(ui, Viewport);
            Require(still.Bubbles.Count == 1 && still.Bubbles[0].Thinking && still.Bubbles[0].Speaker == null &&
                still.Bubbles[0].Lines.SequenceEqual(spoken.Lines) &&
                stillTree.Nodes.Any(node => node.Kind == "CaptionThinkingStatus" && node.Text == "… Thinking") &&
                !stillTree.Nodes.Any(node => node.Kind == "CaptionThinkingDots") && stillTree.CheckAccessibility().Count == 0,
                "Reduced motion and hidden speaker names retain an accessible static thinking heading and the exact lines.");

            ui.SetCaptionSettings(bubbles: false);
            var bandOnly = ui.CaptureCaptions(Viewport);
            Require(bandOnly.Bubbles.Count == 0 && bandOnly.Band.Count == 2 &&
                bandOnly.Band.Single(row => row.Thinking).Lines.Single() == "… Thinking" &&
                bandOnly.Band.Single(row => !row.Thinking).Lines.SequenceEqual(spoken.Lines),
                "With bubbles off, separate thought and speech rows follow the existing band.");
            ui.SetCaptionSettings();
            context.LocalPlayer.Snapshot = ViewInDirection(new Vec3(0, 0, -1));
            var offscreen = ui.CaptureCaptions(Viewport);
            Require(offscreen.Bubbles.Count == 0 && offscreen.Band.Count == 2 &&
                offscreen.Band.Count(row => row.Thinking) == 1 && offscreen.Band.All(row => row.Direction == "Behind"),
                "An off-screen actor still uses two directed band entries.");
            context.LocalPlayer.Snapshot = roomyView;

            if (speechFirst)
            {
                pending.Fail(ModErrorCode.External, "Fixture turn end");
                Require(turn.GetAwaiter().GetResult().ErrorCode == ModErrorCode.External, "The turn stops while speech is visible.");
                var remainingSpeech = ui.CaptureCaptions(Viewport).Bubbles;
                Require(remainingSpeech.Count == 1 && !remainingSpeech[0].Thinking && SameSpeech(remainingSpeech[0], spoken),
                    "Ending thought preserves the currently visible speech page and clears its heading.");
            }
            else
            {
                for (var page = 1; page <= spoken.Pages; page++)
                {
                    var speech = ui.CaptureCaptions(Viewport).Band.Single();
                    context.AdvanceFrame(TimeSpan.FromSeconds(speech.HidesAt - ui.ClockTime + .01));
                }

                var remainingThought = ui.CaptureCaptions(Viewport);
                Require(!turn.IsCompleted && remainingThought.Band.Count == 0 && remainingThought.Bubbles.Count == 1 &&
                    remainingThought.Bubbles[0].Thinking && remainingThought.Bubbles[0].Lines.Single() == "… Thinking",
                    "Speech expiry restores the still-pending standalone reduced-motion thought.");
            }
        }

        private static void RequireTightThinkingFallback(FakeModContext context, IRobotAgent robot, UiCapturedCaption original)
        {
            var ui = context.Ui;
            var tight = ui.CaptureCaptions(Viewport);
            Require(tight.Band.Count == 1 && SameSpeech(tight.Band[0], original) && !tight.Band[0].Thinking &&
                tight.Bubbles.Count == 1 && tight.Bubbles[0].Thinking &&
                tight.Bubbles[0].Lines.SequenceEqual(new[] { "Thinking" }) && tight.Bubbles[0].Tags.Count == 0,
                "A tight anchor keeps the complete line in the band and fits a standalone Thinking bubble.");
            var tree = CaptureTree(ui, Viewport);
            var popup = tree.Nodes.Single(node => node.Kind == "CaptionBubble");
            var children = tree.Nodes.Where(node => node.Path.StartsWith(popup.Path + "/", StringComparison.Ordinal)).ToArray();
            Require(children.Count(node => node.Kind == "CaptionText" && node.Text == "Thinking" && node.SemanticLabel == "Thinking") == 1 &&
                children.Count(node => node.Kind == "CaptionThinkingDots") == 1 &&
                !children.Any(node => node.Kind == "CaptionThinkingStatus") &&
                tree.CheckAccessibility().Count == 0 && ui.Captions.Count(row => row.Request.Text == "Thinking") == 1,
                "Standalone geometry, semantic text and history describe exactly the painted Thinking cue.");

            var frame = CaptionFrame(ui, Viewport);
            Require(VisitCaptionRows(ui, frame, null, null, null) == 3, "The band and standalone bubble each mark their own visible occurrence.");
            var allocated = AllocationProbe.Measure("settled tight Thinking placement",
                () => _ = VisitCaptionRows(ui, frame, null, null, null), frames: 4096, warmups: 64);
            Require(allocated == 0, "The production path for tight Thinking placement allocates no bytes at rest.");
            Console.WriteLine("Tight standalone Thinking placement allocated " + allocated + " B over 4096 settled calls.");

            var tightSnapshot = context.LocalPlayer.Snapshot;
            ui.SetCaptionSettings(captions: false);
            context.LocalPlayer.Snapshot = ViewWithHeadY(robot.HeadPosition, popup.Height + UiHudViewport.SafeMargin + 24f);
            var bubblesOnly = ui.CaptureCaptions(Viewport);
            Require(bubblesOnly.Band.Count == 0 && bubblesOnly.Bubbles.Count == 1 &&
                bubblesOnly.Bubbles[0].Thinking && bubblesOnly.Bubbles[0].Lines.Single() == "Thinking",
                "With no band or fitting speech bubble, the shorter Thinking bubble remains available.");
            var bubblesOnlyFrame = CaptionFrame(ui, Viewport);
            Require(AllocationProbe.Measure("settled bubbles-only thought",
                () => _ = VisitCaptionRows(ui, bubblesOnlyFrame, null, null, null), frames: 4096, warmups: 64) == 0,
                "The bubbles-only fallback allocates no bytes at rest.");

            context.LocalPlayer.Snapshot = ViewWithHeadY(robot.HeadPosition, UiHudViewport.SafeMargin + 12f);
            var noCaption = ui.CaptureCaptions(Viewport);
            Require(noCaption.Band.Count == 0 && noCaption.Bubbles.Count == 0,
                "With no band and an anchor too tight for either bubble, no clipped caption is shown.");
            ui.SetCaptionSettings(captions: true);
            context.LocalPlayer.Snapshot = tightSnapshot;

            ui.SetLineOfSight(static (_, _) => true);
            var occluded = ui.CaptureCaptions(Viewport);
            Require(occluded.Bubbles.Count == 0 && occluded.Band.Count == 1 && SameSpeech(occluded.Band[0], original),
                "Solid geometry still prevents a standalone Thinking bubble.");
            ui.SetLineOfSight(null);
            context.LocalPlayer.Snapshot = ViewWithHeadY(robot.HeadPosition, UiHudViewport.SafeMargin + 12f);
            var noRoom = ui.CaptureCaptions(Viewport);
            Require(noRoom.Bubbles.Count == 0 && noRoom.Band.Count == 1 && SameSpeech(noRoom.Band[0], original),
                "When the standalone Thinking bubble cannot fit, only the existing band row is visible.");
        }

        private static void ThoughtRequiresExactOwnerAndSource(bool differentOwner)
        {
            using var context = new FakeModContext();
            using var other = new FakeModContext();
            var kit = new FakeRobotKit(context.Lifetime);
            var robot = SetUpActor(context, kit);
            var ui = context.Ui;
            using var conversation = Begin(kit, robot);
            using var pending = new ControlledOperation<RobotConversationTurnResult>();
            EnqueuePending(kit.Conversations, pending);
            var turn = conversation.SubmitAsync("Private prompt");

            var source = differentOwner ? (IEntity)robot :
                new FakeEntity(robot.Id, "Other actor", robot.HeadPosition - new Vec3(0f, 1.8f, 0f));
            var line = new UiCaptionRequest("Independent line", new UiSpeaker("Radio")).WithSource(source);
            var accepted = differentOwner ? ShowTargetedCaption(ui, line, other.Ui) : ((IUiService)ui).Captions.Show(line);
            Require(accepted.Succeeded, "The independent line reaches the same viewer by its ordinary caption route.");
            var captured = ui.CaptureCaptions(Viewport);
            var bubble = captured.Bubbles.Single();
            Require(!turn.IsCompleted && !bubble.Thinking && bubble.Lines.SequenceEqual(new[] { "Independent line" }),
                differentOwner
                    ? "A different caption owner cannot borrow the ongoing Thinking cue."
                    : "A different source instance with the same id cannot borrow the ongoing Thinking cue.");
        }

        private static void ThoughtAndSourcedSoundShareOneBubble()
        {
            using var context = new FakeModContext();
            var kit = new FakeRobotKit(context.Lifetime);
            var robot = SetUpActor(context, kit);
            var ui = context.Ui;
            ui.SetCaptionSettings(captions: false, bubbles: true);
            IUiCaptions captions = ((IUiService)ui).Captions;
            var sound = new UiCaptionRequest("Radio chirp", kind: UiCaptionKind.Sound).WithSource(robot);
            Require(captions.Show(sound).Succeeded, "The public caption service admits a sound with a live source.");
            using var conversation = Begin(kit, robot);
            using var pending = new ControlledOperation<RobotConversationTurnResult>();
            EnqueuePending(kit.Conversations, pending);
            var turn = conversation.SubmitAsync("Private prompt");

            var mixed = ui.CaptureCaptions(Viewport);
            Require(mixed.Band.Count == 0 && mixed.Bubbles.Count == 1 && mixed.Bubbles[0].Thinking &&
                mixed.Bubbles[0].Kind == UiCaptionKind.Sound && mixed.Bubbles[0].Speaker == null &&
                mixed.Bubbles[0].Lines.SequenceEqual(new[] { "[Radio chirp]" }),
                "A sourced Sound and a thinking cue from the same owner share one bubble with the complete sound line.");
            var tree = CaptureTree(ui, Viewport);
            Require(tree.Nodes.Any(node => node.Kind == "CaptionThinkingStatus" && node.Text == "Thinking") &&
                tree.Nodes.Any(node => node.Kind == "CaptionText" && node.Text == "[Radio chirp]") &&
                tree.CheckAccessibility().Count == 0,
                "The mixed sound bubble exposes accessible body text and a separate thinking heading.");

            ui.SetCaptionSettings(captions: true, bubbles: false);
            var band = ui.CaptureCaptions(Viewport);
            Require(band.Bubbles.Count == 0 && band.Band.Count == 2 &&
                band.Band.Any(row => row.Kind == UiCaptionKind.Sound && row.Lines.SequenceEqual(new[] { "[Radio chirp]" })) &&
                band.Band.Any(row => row.Thinking && row.Lines.SequenceEqual(new[] { "Thinking" })) &&
                !turn.IsCompleted, "With bubbles off, sound and the ongoing turn remain separate band captions.");
        }

        private static bool SameSpeech(UiCapturedCaption observed, UiCapturedCaption spoken) =>
            observed.Kind == UiCaptionKind.Speech && observed.Lines.SequenceEqual(spoken.Lines) &&
            observed.Tags.SequenceEqual(spoken.Tags) && observed.Page == spoken.Page && observed.Pages == spoken.Pages &&
            observed.HidesAt == spoken.HidesAt && observed.Speaker == spoken.Speaker;

        private static IRobotAgent SetUpActor(FakeModContext context, FakeRobotKit kit)
        {
            context.Scenes.Load("Concurrent caption fixture room");
            context.LocalPlayer.Snapshot = ViewInDirection(new Vec3(0, 0, 1));
            var robot = kit.Agents.Spawn(new RobotAgentSpawnRequest(new Vec3(0, 0, 8))).Value!;
            Require(robot.SetCaptionSpeaker(new UiSpeaker("Relay")).Succeeded, "The fake host owns the actor's caption metadata.");
            return robot;
        }

        private static PlayerSnapshot ViewWithHeadY(Vec3 head, float screenY)
        {
            var halfHeight = ViewportHeight * .5d;
            var focalLength = halfHeight / Math.Tan(Math.PI / 6d);
            var elevation = Math.Atan2(head.Y, head.Z) - Math.Atan((halfHeight - screenY) / focalLength);
            return ViewInDirection(new Vec3(0, (float)Math.Sin(elevation), (float)Math.Cos(elevation)));
        }

        private static PlayerSnapshot ViewInDirection(Vec3 direction) => new PlayerSnapshot(Vec3.Zero, new Ray(Vec3.Zero, direction));

        private static IRobotConversation Begin(FakeRobotKit kit, IRobotAgent robot) =>
            kit.Conversations.BeginConversation(new RobotConversationRequest("Fixture", new[] { "reply" }).WithSpeaker(robot)).Value!;

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
