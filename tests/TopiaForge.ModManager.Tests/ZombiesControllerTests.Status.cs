using System;
using System.Linq;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.Zombies;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class ZombiesControllerTests
    {
        private static void WaveStepsFollowTheActualRun()
        {
            var config = FastConfig();
            config.StartingCountdownSeconds = 2f;
            config.InterWaveDelaySeconds = 1f;
            config.ShopEnabled = true;
            using var harness = new Harness(config, activeScene: "WrongArena");
            var hud = FindSurface(harness.Context, "zombies-status");
            harness.Advance(.25f);
            Assert(harness.Controller.TestingPhase == ZombiesPhase.WaitingForWorld, "The arena is still loading.");
            ReadWaveSteps(hud, UiStepStatus.Pending, UiStepStatus.Pending, UiStepStatus.Pending);
            var waiting = ReadPhaseSwitcher(hud, "LINKING TO ARENA");
            Assert(!UiSwitcherChange.Between(null, waiting).HasVisibleChange && harness.Context.Ui.PlayedSounds.Count == 0,
                "The first approved phase label appears settled and silent");
            var waitingTree = hud.Content;

            harness.Context.Scenes.Load("ZombiesArena");
            harness.Advance(.25f);
            Assert(harness.Controller.TestingPhase == ZombiesPhase.Starting, "The ready arena starts the actual preparation timer.");
            ReadWaveSteps(hud, UiStepStatus.Active, UiStepStatus.Pending, UiStepStatus.Pending);
            var ready = ReadPhaseSwitcher(hud, "SYSTEM BOOT  //  2s");
            var enteredBoot = UiSwitcherChange.Between(waitingTree, ready);
            Assert(enteredBoot.Enters && enteredBoot.Exits, "The real phase change switches both Fade presentations");
            Assert(harness.Context.Ui.PlayedSounds.Count == 1 && harness.Context.Ui.PlayedSounds[0] is
            { PackId: "survival", SoundId: "wave.start", Source: "switcher:" + ZombiesHudPresenter.PhaseSwitcherId },
                "The committed Zombies phase change uses the actual Survival sound once");
            var bootTree = hud.Content;

            harness.Advance(1f);
            var ticking = ReadPhaseSwitcher(hud, "SYSTEM BOOT  //  1s");
            Assert(ticking.Key == ready.Key && !UiSwitcherChange.Between(bootTree, ticking).HasVisibleChange &&
                harness.Context.Ui.PlayedSounds.Count == 1,
                "A countdown label update keeps the phase key and does not replay sound or Fade");

            harness.Advance(1f);
            Assert(harness.Controller.TestingPhase == ZombiesPhase.Wave && harness.Controller.TestingWave == 1, "The timer begins the first actual wave.");
            var firstWave = ReadWaveSteps(hud, UiStepStatus.Done, UiStepStatus.Active, UiStepStatus.Pending);
            var defending = ReadPhaseSwitcher(hud, "HORDE ACTIVE");
            Assert(hud.TryFindNode(ZombiesHudPresenter.FireSlotId, out var fire) && fire is UiActionSlot &&
                hud.TryFindNode(ZombiesHudPresenter.RequisitionsSlotId, out var shop) &&
                shop is UiActionSlot { UnavailableReason: "After the wave" },
                "The wave tracker keeps the fire binding and the existing shop availability.");

            var maximumConcurrent = 0;
            PumpUntil(harness, () => harness.Robots.Agents.ActiveAgents.Count == 1, ref maximumConcurrent,
                "the real first wave spawns an enemy");
            AimAtProxy(harness, (FakeRobotAgent)harness.Robots.Agents.ActiveAgents[0]);
            harness.Context.Input.SetValue("zapper-fire", 1f);
            harness.Advance(.01f);
            harness.Context.Input.SetValue("zapper-fire", 0f);
            PumpUntil(harness, () => harness.Controller.TestingPhase == ZombiesPhase.InterWave, ref maximumConcurrent,
                "defeating the enemy completes the real first wave");
            ReadWaveSteps(hud, UiStepStatus.Done, UiStepStatus.Done, UiStepStatus.Active);
            var betweenWaves = hud.Content;
            Assert(ReadPhaseSwitcher(hud, "REQUISITIONS OPEN").Key != defending.Key,
                "Requisitions gets a fresh switch away from the live wave label");
            Assert(hud.TryFindNode(ZombiesHudPresenter.InterWaveTimerNodeId, out var timer) && timer is UiCountdown &&
                hud.TryGetCountdownSeconds(ZombiesHudPresenter.InterWaveTimerNodeId, out var seconds) && seconds == 1 &&
                hud.TryFindNode(ZombiesHudPresenter.RequisitionsSlotId, out shop) &&
                shop is UiActionSlot { UnavailableReason: null },
                "The intermission keeps the actual timer and makes the existing requisitions action available.");

            harness.Advance(1f);
            Assert(harness.Controller.TestingPhase == ZombiesPhase.Wave && harness.Controller.TestingWave == 2 &&
                ReferenceEquals(firstWave, ReadWaveSteps(hud, UiStepStatus.Done, UiStepStatus.Active, UiStepStatus.Pending)) &&
                !hud.TryFindNode(ZombiesHudPresenter.InterWaveTimerNodeId, out _),
                "The second wave returns to Defend and reuses the immutable wave tracker.");
            var secondWave = ReadPhaseSwitcher(hud, "HORDE ACTIVE");
            Assert(secondWave.Key == defending.Key && UiSwitcherChange.Between(betweenWaves, secondWave).HasVisibleChange,
                "The next wave reuses the defending phase key and fades from intermission");

            harness.Controller.TestingDamagePlayer(config.PlayerIntegrity);
            harness.Advance(.01f);
            Assert(harness.Controller.TestingPhase == ZombiesPhase.GameOver && hud.IsVisible &&
                !hud.TryFindNode(ZombiesWaveSteps.NodeId, out _) &&
                hud.TryFindNode(ZombiesHudPresenter.PhaseNodeId, out var phase) && phase is UiText { Text: "SYSTEM FAILURE" },
                "The terminal HUD keeps the failure title and removes the live wave tracker.");
        }

        private static UiAnimatedSwitcher ReadPhaseSwitcher(FakeUiSurface hud, string label)
        {
            var style = label is "INTERMISSION" or "REQUISITIONS OPEN" ? UiTextStyle.Heading : UiTextStyle.Title;
            hud.TryFindNode(ZombiesHudPresenter.PhaseSwitcherId, out var found);
            Assert(found is UiAnimatedSwitcher
            {
                Enter: UiTransition.Fade, Exit: UiTransition.Fade,
                Cue: { PackId: "survival", SoundId: "wave.start" },
                Child: UiText { Id: ZombiesHudPresenter.PhaseNodeId, Tone: UiTone.Primary } text
            } &&
                text.Style == style && text.Text == label && hud.TryFindNode(ZombiesHudPresenter.PhaseNodeId, out var visible) &&
                ReferenceEquals(visible, text),
                "The stable phase switcher fades the existing accessible phase label");
            return (UiAnimatedSwitcher)found!;
        }

        private static UiSteps ReadWaveSteps(FakeUiSurface hud, params UiStepStatus[] expected)
        {
            hud.TryFindNode(ZombiesWaveSteps.NodeId, out var found);
            Assert(hud.IsVisible && found is UiSteps { Direction: UiAxis.Horizontal } actual &&
                actual.Steps.Select(step => step.Label).SequenceEqual(new[] { "Prepare", "Defend", "Intermission" }) &&
                actual.Steps.Select(step => step.Status).SequenceEqual(expected),
                "The Zombies HUD publishes the Steps for the actual phase: " + string.Join(", ", expected));
            return (UiSteps)found!;
        }

        private static void InterWaveHudTracksAndFreezesControlTime()
        {
            var config = FastConfig();
            config.InterWaveDelaySeconds = 12f;
            config.ShopEnabled = true;
            using var harness = new Harness(config, withChronos: true);
            harness.Controller.TestingSetWavePhase();
            harness.Advance(.25f);

            var hud = FindSurface(harness.Context, "zombies-status");
            const string timerId = ZombiesHudPresenter.InterWaveTimerNodeId;
            Assert(harness.Controller.TestingPhase == ZombiesPhase.InterWave &&
                hud.TryFindNode(timerId, out var node) &&
                node is UiCountdown
                {
                    Format: UiCountdownFormat.MinutesSeconds,
                    Thresholds: { Warning: 10, Critical: 5, Direction: UiThresholdDirection.AtOrBelow }
                } &&
                hud.TryGetCountdownSeconds(timerId, out var seconds) && seconds == 12,
                "An inter-wave countdown starts from the real phase timer with the approved thresholds.");
            Assert(hud.TryFindNode(ZombiesHudPresenter.IntegrityNodeId, out var integrity) &&
                integrity is UiStatBar
                {
                    Value: 1000, Maximum: 1000,
                    Thresholds: { Warning: 500, Critical: 250, Direction: UiThresholdDirection.AtOrBelow }
                },
                "The status tree uses the real integrity maximum and AtOrBelow thresholds.");

            var activeTree = hud.Content;
            harness.Advance(2f);
            Assert(ReferenceEquals(hud.Content, activeTree) && hud.TryGetCountdownSeconds(timerId, out seconds) && seconds == 10,
                "Aligned clocks advance the visible countdown without replacing the tree.");

            harness.Chronos!.Advance(.25f);
            harness.Context.AdvanceFrame(TimeSpan.FromSeconds(2.25));
            Assert(!ReferenceEquals(hud.Content, activeTree) && hud.TryGetCountdownSeconds(timerId, out seconds) && seconds == 10,
                "A divergent UI clock re-anchors to the authoritative remaining whole second.");

            harness.Context.Input.SetValue("field-requisitions", 1f);
            harness.Advance(.25f);
            harness.Context.Input.SetValue("field-requisitions", 0f);
            var shop = FindSurface(harness.Context, "zombies-requisitions");
            Assert(shop.IsVisible && hud.TryFindNode(timerId, out node) && node is UiText { Text: "Next wave paused 0:10" },
                "The requisitions pause shows the exact frozen time and removes the active deadline.");
            var pausedTree = hud.Content;
            harness.Advance(8f);
            Assert(ReferenceEquals(hud.Content, pausedTree) && harness.Controller.TestingPhase == ZombiesPhase.InterWave,
                "Wall time neither rebuilds the paused readout nor advances the gameplay phase.");

            shop.Hide();
            harness.Advance(.25f);
            Assert(hud.TryFindNode(timerId, out node) && node is UiCountdown resumed &&
                resumed.EndsAt > harness.Context.Ui.ClockTime && hud.TryGetCountdownSeconds(timerId, out seconds) && seconds == 10,
                "Closing the pause resumes from the remaining gameplay time with a fresh deadline.");
            var resumedTree = hud.Content;
            harness.Advance(5f);
            Assert(ReferenceEquals(hud.Content, resumedTree) && hud.TryGetCountdownSeconds(timerId, out seconds) && seconds == 5,
                "The resumed countdown crosses the critical threshold without another authored tree.");
        }
    }
}
