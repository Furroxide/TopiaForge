using System;
using System.Linq;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;

namespace TopiaForge.ModManager.Tests
{
    internal static class UiStepsFakeTests
    {
        internal static void Run(bool report)
        {
            using var lifetime = new FakeModLifetime();
            var viewer = new FakeUiService(lifetime);
            var now = 95.25d;
            var epoch = "step-first";
            ((IUiClockReceiver)viewer).FollowClock(() => now, () => epoch);
            var timer = UiCountdown.WithFormat(120, "Dispatch", UiCountdownFormat.MinutesSeconds,
                new UiThresholds(30, 15), id: "dispatch");
            var states = new[]
            {
                new UiStep("Get ready"),
                new UiStep("Wait here", UiStepStatus.Active, "Permit pending", timer),
                new UiStep("Check gate", UiStepStatus.Done),
                new UiStep("Try the relay", UiStepStatus.Failed),
                new UiStep("Optional stop", UiStepStatus.Skipped),
            };
            var source = new UiSteps(states, UiAxis.Horizontal, "workflow");
            var opened = viewer.CreateSurface(new UiSurfaceRequest("workflow-window", "Workflow", "", width: 860f, height: 470f, content: source));
            Require(opened.Succeeded, opened.ErrorMessage);
            var viewport = new UiCaptureViewport(1920, 1080);
            var initial = viewer.Capture("workflow-window", viewport);
            Require(initial.Nodes.Where(node => node.Kind == "UiStep").Select(node => node.StateText)
                    .SequenceEqual(new[] { "Pending", "Active", "Done", "Failed", "Skipped" }) &&
                initial.Nodes.Count(node => node.Kind == "StepNumber") == 2 &&
                initial.Nodes.Count(node => node.Kind == "StepGlyph") == 2 &&
                initial.Nodes.Count(node => node.Kind == "StepDash") == 1 &&
                initial.Nodes.Single(node => node.Kind == "StepCountdownDigits").Text == "0:25" &&
                initial.Nodes.Any(node => node.Kind == "StepActiveRing") && initial.CheckAccessibility().Count == 0,
                "Every step shows its authored word and a noncolor cue, including the bound tabular countdown.");

            epoch = "step-next";
            Require(viewer.ApplyAccessibility(new UiAccessibilityPreferences(highContrast: true, reducedMotion: true)).Succeeded,
                "Enable the contrast and reduced-motion settings.");
            var next = viewer.Capture("workflow-window", viewport);
            Require(next.Nodes.Single(node => node.Kind == "StepCountdownDigits") is
            { Text: "0:00", State: "Critical", RemainingSeconds: 0 } &&
                next.Nodes.Any(node => node.Kind == "StepCountdownCue") &&
                next.Nodes.All(node => node.Kind != "StepActiveRing") &&
                next.Nodes.Any(node => node is { Kind: "StepNumber", Text: "2" }) && next.CheckAccessibility().Count == 0,
                "The retained step reaches zero on epoch change and active state keeps its word and number without animation.");

            Require(viewer.ApplyAccessibility(new UiAccessibilityPreferences(uiScale: 2f, highContrast: true)).Succeeded,
                "Use the double-scale Gallery profile.");
            var many = new UiSteps(Enumerable.Range(1, 12).Select(index => new UiStep("Review station " + index)));
            var wrapped = viewer.CreateSurface(new UiSurfaceRequest("wrap-steps", "Wrap sequence", "", width: 820f, height: 500f, content: many));
            Require(wrapped.Succeeded, wrapped.ErrorMessage);
            var capture = viewer.Capture("wrap-steps", viewport);
            var cards = capture.Nodes.Where(node => node.Kind == "UiStep").ToArray();
            Require(cards.Length == 12 && cards.Select(node => node.Y).Distinct().Count() > 1 &&
                cards.All(node => node.IsRendered && !node.Clipped) && capture.CheckAccessibility().Count == 0,
                "The twelve-step board wraps at scale 2.0 with all state words and step labels readable.");
            if (report) Console.WriteLine("Fake Steps passed all state cues, reduced motion, formatted epoch zero and 12-step wrapping at scale 2.0.");
        }

        private static void Require(bool satisfied, string message)
        {
            if (!satisfied) throw new InvalidOperationException(message);
        }
    }
}
