using System;
using System.Collections.Generic;
using TopiaForge.Mods;
using TopiaForge.TestSupport;

namespace TopiaForge.ModManager.Tests
{
    internal static class UiStepsContractTests
    {
        internal static void Run()
        {
            var pending = new UiStep("<b>Survey</b>", detail: string.Empty);
            var countdown = UiCountdown.WithFormat(120, "Dispatch", UiCountdownFormat.MinutesSeconds, id: "dispatch");
            var active = new UiStep("Relay", UiStepStatus.Active, "Establish signal", countdown);
            var source = new List<UiStep> { pending, active };
            var steps = new UiSteps(source, UiAxis.Vertical, "steps");
            source.Clear();
            Require(steps is { Direction: UiAxis.Vertical, Id: "steps" } && steps.Steps.Count == 2 &&
                ReferenceEquals(steps.Steps[1].Countdown, countdown) &&
                pending is { Label: "<b>Survey</b>", Status: UiStepStatus.Pending, Detail: null, Countdown: null },
                "Steps preserve authored order, literal text and deadline identity after the input list changes.");

            Reject(() => new UiStep(string.Empty), "label");
            Reject(() => new UiStep("A\u2028B"), "label");
            Reject(() => new UiStep(new string('A', 33)), "label");
            Reject(() => new UiStep("Label", (UiStepStatus)5), "status");
            Reject(() => new UiStep("Label", detail: new string('x', 65)), "detail");
            Reject(() => new UiStep("Label", detail: "B\nC"), "detail");
            Reject(() => new UiSteps(Array.Empty<UiStep>()), "steps");
            Reject(() => new UiSteps(new[] { active, active }), "steps");
            Reject(() => new UiSteps(new UiStep[] { pending, null! }), "steps");
            Reject(() => new UiSteps(new[] { pending }, (UiAxis)2), "direction");

            var reads = 0;
            Reject(() => new UiSteps(TooMany()), "steps");
            Require(reads == 13, "An unbounded input is rejected as soon as it exceeds twelve steps.");
            IEnumerable<UiStep> TooMany()
            {
                while (true)
                {
                    reads++;
                    yield return pending;
                }
            }

            var inLayout = new UiColumn(new UiNode[] { new UiText("Sequence"), steps });
            Require(!UiComposition.ContainsInteractive(inLayout), "A countdown step is presentation-only.");
            UiClockBinding.Bind(inLayout, "first-epoch");
            Require(UiClockBinding.IsCurrent(inLayout, "first-epoch") &&
                !UiClockBinding.IsCurrent(inLayout, "next-epoch") && countdown.ClockEpoch == "first-epoch",
                "A countdown inside a step participates in binding and stale clock detection.");
            var probe = false;
            var allocated = AllocationProbe.Measure("retained step clock", () => probe = UiClockBinding.IsCurrent(inLayout, "first-epoch"),
                frames: 10_000, warmups: 128);
            Require(probe && allocated == 0, "Settled step countdown traversal allocates zero bytes.");
            try { UiClockBinding.Check(inLayout, "next-epoch"); }
            catch (ArgumentException error)
            {
                Require(error.Message.Contains("ended clock epoch", StringComparison.Ordinal),
                    "A stale replacement fails with the existing countdown guidance.");
                return;
            }

            throw new InvalidOperationException("A stale step countdown was admitted as new content.");
        }

        private static void Reject(Action build, string parameter)
        {
            try { build(); }
            catch (ArgumentException error) when (error.ParamName == parameter) { return; }
            throw new InvalidOperationException("Invalid step input was accepted for " + parameter + ".");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
