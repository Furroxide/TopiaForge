using System;
using System.Collections.Generic;

namespace TopiaForge.Mods
{
    /// <summary>Specifies the primary direction of a UI sequence.</summary>
    [RequiresTopiaForge(UiKitRelease.K3)]
    public enum UiAxis
    {
        /// <summary>Flows across and wraps when the next item needs more room.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        Horizontal = 0,

        /// <summary>Stacks items from top to bottom.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        Vertical = 1,
    }

    /// <summary>Describes the progress of an authored step.</summary>
    [RequiresTopiaForge(UiKitRelease.K3)]
    public enum UiStepStatus
    {
        /// <summary>The step is waiting to begin.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        Pending = 0,

        /// <summary>The step is currently in progress.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        Active = 1,

        /// <summary>The step completed successfully.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        Done = 2,

        /// <summary>The step ended unsuccessfully.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        Failed = 3,

        /// <summary>The sequence advanced past the step.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        Skipped = 4,
    }

    /// <summary>One immutable label, status and optional deadline in a sequence.</summary>
    [RequiresTopiaForge(UiKitRelease.K3)]
    public sealed class UiStep
    {
        internal const int MaximumLabelLength = 32;
        internal const int MaximumDetailLength = 64;

        /// <summary>Creates a read-only step.</summary>
        /// <param name="label">One to 32 units of single-line plain text.</param>
        /// <param name="status">The authored state of this step.</param>
        /// <param name="detail">Optional single-line plain text of up to 64 units.</param>
        /// <param name="countdown">The optional countdown bound to the composition's clock epoch.</param>
        /// <exception cref="ArgumentException">The text is invalid or exceeds its limit.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="status"/> is outside the supported states.</exception>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiStep(string label, UiStepStatus status = UiStepStatus.Pending,
            string? detail = null, UiCountdown? countdown = null)
        {
            if (label == null) throw new ArgumentNullException(nameof(label));
            if (label.Length > MaximumLabelLength || !UiPlainText.IsSingleLine(label))
                throw new ArgumentException("A step label must contain 1 to 32 units of single-line plain text.", nameof(label));
            if ((uint)status > (uint)UiStepStatus.Skipped)
                throw new ArgumentOutOfRangeException(nameof(status));

            if (detail is { Length: > 0 } &&
                (detail.Length > MaximumDetailLength || !UiPlainText.IsSingleLine(detail)))
                throw new ArgumentException("A step detail must contain at most 64 units of single-line plain text.", nameof(detail));

            Label = label;
            Status = status;
            Detail = string.IsNullOrEmpty(detail) ? null : detail;
            Countdown = countdown;
        }

        /// <summary>Gets the step's plain-text label.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public string Label { get; }

        /// <summary>Gets the authored status.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiStepStatus Status { get; }

        /// <summary>Gets the optional second line of plain text.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public string? Detail { get; }

        /// <summary>Gets the optional clock-bound deadline.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiCountdown? Countdown { get; }
    }

    /// <summary>A read-only sequence that displays named steps and their current status.</summary>
    [RequiresTopiaForge(UiKitRelease.K3)]
    public sealed class UiSteps : UiNode
    {
        internal const int MaximumSteps = 12;

        /// <summary>Creates an immutable sequence of one to twelve steps with at most one active step.</summary>
        /// <param name="steps">The steps in display order.</param>
        /// <param name="direction">The sequence's primary flow direction.</param>
        /// <param name="id">An optional stable identifier in the composition.</param>
        /// <exception cref="ArgumentException">The sequence is outside its bounds, contains a null entry, or has more than one active step.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="direction"/> is outside the supported directions.</exception>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiSteps(IEnumerable<UiStep> steps, UiAxis direction = UiAxis.Horizontal, string? id = null) : base(id)
        {
            if (steps == null) throw new ArgumentNullException(nameof(steps));
            if ((uint)direction > (uint)UiAxis.Vertical) throw new ArgumentOutOfRangeException(nameof(direction));

            var copy = new List<UiStep>();
            List<UiCountdown>? deadlines = null;
            var hasActive = false;
            foreach (var step in steps)
            {
                if (step == null || copy.Count == MaximumSteps)
                    throw new ArgumentException("A sequence needs 1 to 12 non-null steps.", nameof(steps));
                if (step.Status == UiStepStatus.Active)
                {
                    if (hasActive) throw new ArgumentException("A sequence can have only one active step.", nameof(steps));
                    hasActive = true;
                }

                copy.Add(step);
                if (step.Countdown is { } deadline)
                    (deadlines ??= new List<UiCountdown>()).Add(deadline);
            }

            if (copy.Count == 0) throw new ArgumentException("A sequence needs at least one step.", nameof(steps));
            Steps = copy.AsReadOnly();
            Deadlines = deadlines == null ? Array.Empty<UiCountdown>() : deadlines.AsReadOnly();
            Direction = direction;
        }

        /// <summary>Gets the steps in authored order.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public IReadOnlyList<UiStep> Steps { get; }

        /// <summary>Gets the direction of the sequence.</summary>
        [RequiresTopiaForge(UiKitRelease.K3)]
        public UiAxis Direction { get; }

        internal IReadOnlyList<UiCountdown> Deadlines { get; }
    }
}
