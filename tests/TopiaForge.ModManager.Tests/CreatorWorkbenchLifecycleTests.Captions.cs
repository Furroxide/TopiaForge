using System;
using TopiaForge.CreatorTools.Shared;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class CreatorWorkbenchLifecycleTests
    {
        private static void TestSandboxRobotChatSetsItsCaptionSpeaker()
        {
            using var context = CreateGameplayContext();
            using var content = new FakeCreatorContentService(context.Lifetime);
            var robots = new FakeRobotKit(context.Lifetime);
            var agents = new RobotCaptionAgentService(robots.Agents);
            var conversation = new RobotCaptionConversationProbe(robots.Conversations);
            using var registration = context.Extensions.Register<IRobotConversationService>(conversation).Value!;
            using var workbench = new CreatorWorkbench(context, SandboxOptions("creator-caption", conversationEnabled: true),
                content, agents, () => { }, () => { });

            Assert(workbench.Open().Succeeded && workbench.SpawnRobot().Succeeded,
                "caption regression opens the real Sandbox workbench and spawns its answering robot");
            var first = agents.LastSpawn!;
            Assert(workbench.SpawnRobot().Succeeded, "a second robot can be selected for chat");
            var selected = agents.LastSpawn!;
            var window = Surface(context, "creator-caption-window");
            var ordinaryName = "<b>Scout</b>";
            Assert(window.ChangeText("robot-name", ordinaryName).Succeeded &&
                window.ActivateButton("apply-robot-appearance").Succeeded && selected.Agent.Name == ordinaryName &&
                window.ActivateButton("start-program-chat").Succeeded,
                "the editable roster name reaches the actual Sandbox chat control");
            Assert(ReferenceEquals(conversation.Request?.Speaker, selected.Agent) &&
                selected.CaptionCalls == 1 && selected.Speaker?.Name == ordinaryName && first.CaptionCalls == 0,
                "Sandbox names the selected answering robot and assigns its literal display label only to that robot");

            var longName = new string('r', 30) + "\U0001F916 scout";
            Assert(window.ChangeText("robot-name", longName).Succeeded &&
                window.ActivateButton("apply-robot-appearance").Succeeded && selected.Agent.Name == longName &&
                window.ActivateButton("start-program-chat").Succeeded &&
                selected.Speaker?.Name == new string('r', 30) + "\u2026",
                "Sandbox fits the speaker limit without splitting a surrogate or changing the robot's name");

            Assert(window.ChangeText("robot-name", "Unsafe \u202e label").Succeeded &&
                window.ActivateButton("apply-robot-appearance").Succeeded &&
                window.ActivateButton("start-program-chat").Succeeded &&
                selected.CaptionCalls == 3 && selected.Speaker == null && robots.Conversations.ActiveConversationCount == 1,
                "Sandbox keeps chat available with the kit's default speaker for an invalid caption label");

            Assert(window.ChangeText("robot-name", "Scout").Succeeded &&
                window.ActivateButton("apply-robot-appearance").Succeeded, "restore a displayable roster name");
            selected.RefuseCaptionMetadata = true;
            robots.Conversations.EnqueueTurn("I will wait at this spot.", "CHAT");
            Assert(window.ActivateButton("start-program-chat").Succeeded && selected.CaptionCalls == 4 &&
                window.ChangeText("program-line", "Please wait here.").Succeeded &&
                window.ActivateButton("send-program-line").Succeeded, "refused caption metadata still permits a turn");
            context.AdvanceFrame(TimeSpan.Zero);
            Assert(window.CallbackErrors.Count == 0 && ContainsChatReply(window.Content, "Scout: I will wait at this spot."),
                "the Sandbox chat presents the reply through its original asynchronous path");

            Assert(workbench.EndSession().Value == true && robots.Conversations.ActiveConversationCount == 0 &&
                robots.Agents.ActiveAgents.Count == 0 && context.LocalPlayer.ActiveControlLeaseCount == 0,
                "ending the workbench still releases its conversation, robot and control leases");
            workbench.Dispose();
            registration.Dispose();
            context.Dispose();
            context.AssertNoLeaks();
        }

        private static bool ContainsChatReply(UiNode? node, string expected)
        {
            if (node == null) return false;
            if (node is UiText text && string.Equals(text.Text, expected, StringComparison.Ordinal)) return true;
            var children = UiNodeChildren.Of(node);
            for (var index = 0; index < children.Count; index++)
                if (ContainsChatReply(children[index], expected)) return true;
            return false;
        }
    }
}
