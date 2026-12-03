using TopiaForge.Mods;

namespace TopiaForge.Zombies
{
    internal static class ZombiesWaveSteps
    {
        internal const string NodeId = "zombies-wave-steps";

        private static readonly UiSteps Waiting = Create();
        private static readonly UiSteps Preparing = Create(UiStepStatus.Active);
        private static readonly UiSteps Defending = Create(UiStepStatus.Done, UiStepStatus.Active);
        private static readonly UiSteps Recovering = Create(UiStepStatus.Done, UiStepStatus.Done, UiStepStatus.Active);

        internal static UiSteps? For(ZombiesPhase phase) => phase switch
        {
            ZombiesPhase.WaitingForWorld => Waiting,
            ZombiesPhase.Starting => Preparing,
            ZombiesPhase.Wave => Defending,
            ZombiesPhase.InterWave => Recovering,
            _ => null,
        };

        private static UiSteps Create(UiStepStatus prepare = UiStepStatus.Pending, UiStepStatus defend = UiStepStatus.Pending,
            UiStepStatus intermission = UiStepStatus.Pending) => new UiSteps(new[]
            {
                new UiStep("Prepare", prepare),
                new UiStep("Defend", defend),
                new UiStep("Intermission", intermission),
            }, id: NodeId);
    }
}
