using System;
using TopiaForge.ModManager.TestDoubles;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;
using TopiaForge.TestSupport;

namespace TopiaForge.ModManager.Tests
{
    internal static class UiParticipantRuntimeTests
    {
        private static readonly ParticipantId Local = new ParticipantId("local");
        private static readonly ParticipantId Remote = new ParticipantId("remote");
        private static readonly UiParticipant Row = UiParticipants.For(Remote, style: UiParticipantStyle.Row);

        internal static void Run()
        {
            var log = new RecordingRuntimeLog();
            var source = new UiParticipantReadoutSource();
            var voice = new FakeVoiceService { Enabled = true };
            var mutedParticipants = new[] { Remote };
            var mutedDuringPump = true;
            var next = Roster("Sam");
            var voiceReads = 0;
            var detachDuringPump = false;
            FakeMultiplayerControl? control = null;
            MultiplayerRuntime? runtime = null;
            control = new FakeMultiplayerControl(phase =>
            {
                if (phase != "mp-pump") return;
                if (detachDuringPump)
                {
                    runtime!.Disconnect();
                    return;
                }

                control!.SnapshotOverride = next;
                if (mutedDuringPump)
                {
                    voice.SetListenerMutes(mutedParticipants);
                    mutedDuringPump = false;
                }
            })
            {
                Role = InternalSessionRole.ListenHost,
                VoiceSource = () =>
                {
                    voiceReads++;
                    return voice;
                }
            };

            var host = new MultiplayerRuntimeHost("2640", "0.2.0", log);
            runtime = new MultiplayerRuntime(() => control, host, log, source);
            var reachedPlayers = false;
            UiParticipantReadout atReceive = default;
            runtime.PlayersReceive = new RecordingFrameStage("players", _ =>
            {
                reachedPlayers = true;
                atReceive = runtime.Read(Row);
            });
            Require(runtime.Connect() && runtime.Read(Row).State == UiParticipantTalkState.Unknown,
                "Attaching waits for the provider's frame before making names available.");

            runtime.BeforeModsUpdate(.016f);
            Require(reachedPlayers && atReceive.Name == "Sam" && atReceive.State == UiParticipantTalkState.MutedByYou &&
                source.Read(Row).State == atReceive.State && voiceReads == 1,
                "The provider pump publishes exactly one roster and voice sample before PlayersReceive.");

            var bytes = AllocationProbe.Measure("settled participant runtime frame", () =>
            {
                runtime.BeforeModsUpdate(.016f);
                Require(runtime.Read(Row).State == UiParticipantTalkState.MutedByYou,
                    "The settled frame keeps reading the viewer's applied mute.");
            }, frames: 4096, warmups: 128);
            Require(bytes == 0, "Settled participant frame observation and reads must allocate zero bytes.");

            next = Roster(null);
            runtime.BeforeModsUpdate(.016f);
            Require(runtime.Read(Row) is { Name: "Sam", State: UiParticipantTalkState.Left },
                "The same session keeps the last observed name after that participant leaves.");

            var readsBeforeEnd = voiceReads;
            next = Roster("Sam", MultiplayerSessionState.Ended);
            runtime.BeforeModsUpdate(.016f);
            Require(runtime.Read(Row) is { Name: "Unknown player", State: UiParticipantTalkState.Unknown } &&
                source.Read(Row).State == UiParticipantTalkState.Unknown && voiceReads == readsBeforeEnd,
                "An ended roster clears the shared readout and stops sampling that session's voice.");

            next = Roster("Ana");
            runtime.BeforeModsUpdate(.016f);
            Require(runtime.Read(Row).Name == "Ana", "A newly observed roster can use the same opaque ID with its own name.");
            control.PumpFailure = new InvalidOperationException("The provider could not finish its frame.");
            runtime.BeforeModsUpdate(.016f);
            Require(runtime.Read(Row).State == UiParticipantTalkState.Unknown, "A failed pump discards its viewer state.");
            control.PumpFailure = null;
            runtime.BeforeModsUpdate(.016f);
            Require(source.Read(Row).Name == "Ana", "A successful pump restores the viewer state after a failure.");

            detachDuringPump = true;
            runtime.BeforeModsUpdate(.016f);
            Require(runtime.Control == null && source.Read(Row).State == UiParticipantTalkState.Unknown &&
                runtime.Read(Row).Name == "Unknown player",
                "Detaching during a pump clears the shared source without republishing the superseded provider.");

            Console.WriteLine("K3 participant runtime passed pump order, session end, provider detach and 4,096 settled frames at 0 B.");
        }

        internal static (IInternalMultiplayerControl Control, UiParticipant Node) SurfaceFixture() =>
            (new FakeMultiplayerControl { SnapshotOverride = Roster("Sam"), Role = InternalSessionRole.ListenHost }, Row);

        private static MultiplayerSessionSnapshot Roster(string? name, MultiplayerSessionState state = MultiplayerSessionState.Ready)
        {
            var local = new MultiplayerParticipant(Local, "Player", true, true, true,
                MultiplayerConnectionQuality.Unknown, null, default);
            var participants = name == null ? new[] { local } : new[] { local, new MultiplayerParticipant(Remote, name, false, true) };
            return new MultiplayerSessionSnapshot(new MultiplayerSessionId("readout-session"), state,
                MultiplayerProcessKind.Interactive, MultiplayerExecutionSide.Client | MultiplayerExecutionSide.Server,
                Local, participants, new NetworkTick(0), new SessionSeed(1), Local,
                state == MultiplayerSessionState.Ended ? MultiplayerSessionEndReason.HostEnded : MultiplayerSessionEndReason.None);
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
