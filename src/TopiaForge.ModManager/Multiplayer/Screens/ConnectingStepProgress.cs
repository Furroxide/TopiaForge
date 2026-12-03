using System;
using TopiaForge.Mods;

namespace TopiaForge.ModManager.Sessions
{
    /// <summary>Projects the presenter's connection phases and late progress into one retained Steps node.</summary>
    internal sealed class ConnectingStepProgress
    {
        private readonly string?[] details = new string?[ConnectingSteps.Count];
        private UiSteps? content;
        private int version;

        internal UiSteps Read(IConnectingScreen screen)
        {
            var steps = screen.Steps;
            if (content != null && version == steps.Version && SameDetails(screen)) return content;

            var labels = screen.StepLabels;
            var entries = new UiStep[ConnectingSteps.Count];
            for (var index = 0; index < entries.Length; index++)
            {
                details[index] = screen.DetailOf(index);
                entries[index] = new UiStep(labels[index], StatusOf(steps, index), details[index]);
            }
            content = new UiSteps(entries, UiAxis.Vertical);
            version = steps.Version;
            return content;
        }

        private bool SameDetails(IConnectingScreen screen)
        {
            for (var index = 0; index < details.Length; index++)
                if (!string.Equals(details[index], screen.DetailOf(index), StringComparison.Ordinal)) return false;
            return true;
        }

        private static UiStepStatus StatusOf(ConnectingSteps steps, int index)
        {
            var current = steps.Failed >= 0 ? steps.Failed : steps.Active;
            if (steps.Complete || index < current)
                return steps.IsSkipped(index) ? UiStepStatus.Skipped : UiStepStatus.Done;
            if (index == current) return steps.Failed >= 0 ? UiStepStatus.Failed : UiStepStatus.Active;

            // As in the existing replay, a jump backwards clears skips beyond the current step.
            return current < 0 && steps.IsSkipped(index) ? UiStepStatus.Skipped : UiStepStatus.Pending;
        }
    }
}
