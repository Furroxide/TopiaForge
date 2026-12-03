using System;
using System.Linq;
using System.Runtime.CompilerServices;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;

namespace TopiaForge.ModManager.Tests
{
    internal static class UiLogFakeTests
    {
        private static readonly UiCaptureViewport Viewport = new UiCaptureViewport(1920, 1080);

        internal static void Run(bool report = true)
        {
            using var lifetime = new FakeModLifetime();
            var viewer = new FakeUiService(lifetime);
            var entries = Enumerable.Range(0, 6).Select(Entry).ToArray();
            var extra = entries.Append(Entry(6)).ToArray();
            var result = viewer.CreateSurface(new UiSurfaceRequest("log-window", "Event log", "",
                width: 780f, height: 450f, content: Log(entries)));
            Require(result.Succeeded, result.ErrorMessage);
            var window = (FakeUiSurface)result.Value!;
            var initial = viewer.Capture("log-window", Viewport);
            Require(Rows(initial).Select(node => node.Id).SequenceEqual(new[] { "entry-4", "entry-5" }) &&
                initial.Nodes.Any(node => node is { Kind: "LogViewport", IsRendered: true }) &&
                initial.Nodes.Any(node => node is { Kind: "LogTime", Text: "0:04" }) &&
                initial.Nodes.Any(node => node is { Kind: "LogText", Text: "<b>update</b> 4" }) &&
                initial.Nodes.Any(node => node is { Kind: "LogSpeaker", Text: "Relay:" }) &&
                initial.Nodes.Any(node => node is { Kind: "IdentityNumber", Text: "1" }) &&
                initial.Nodes.Where(node => node.Kind == "LogTag").Select(node => node.Text)
                    .SequenceEqual(new[] { "Signal", "Local", "Signal", "Local" }),
                "The log opens on the newest rows with literal text, elapsed time, an identity number and both semantic tags.");
            CheckAccessibility(initial);

            Require(SetLogRowOffset(window, "events", 1.25d), "The visible window exposes its own scroll position.");
            var before = viewer.Capture("log-window", Viewport);
            Require(Rows(before).Select(node => node.Id).SequenceEqual(new[] { "entry-1", "entry-2", "entry-3" }) &&
                Rows(before).First().Clipped && Rows(before).Last().Clipped, "The viewport captures both partially visible edge rows.");
            CheckAccessibility(before);
            // Move the named log and reconstruct every entry, as on a received content replacement.
            var received = new UiRow(new UiNode[] { Log(Enumerable.Range(0, 7).Select(Entry)) });
            Require(window.SetContent(received).Succeeded, "Replace the window contents.");
            var after = viewer.Capture("log-window", Viewport);
            Require(Rows(after).Select(node => node.Id).SequenceEqual(Rows(before).Select(node => node.Id)) &&
                Math.Abs(Rows(after).First().Y - Rows(before).First().Y) < .001f,
                "A named log preserves its scroll anchor and fractional offset when moved and independently reconstructed.");
            CheckAccessibility(after);

            Require(SetLogRowOffset(window, "events", 5d) && window.SetContent(Log(extra.Append(Entry(7)))).Succeeded,
                "Move to the newest edge and append another event.");
            Require(Rows(viewer.Capture("log-window", Viewport)).Select(node => node.Id)
                .SequenceEqual(new[] { "entry-6", "entry-7" }), "The newest edge follows newly appended entries.");

            var tool = viewer.CreateSurface(new UiSurfaceRequest("log-tool", "Event projects", "", UiSurfaceKind.FullscreenTool,
                content: Log(extra)));
            Require(tool.Succeeded && SetLogRowOffset((FakeUiSurface)tool.Value!, "events", 0d) &&
                Rows(viewer.Capture("log-tool", Viewport)).Select(node => node.Id)
                    .SequenceEqual(new[] { "entry-0", "entry-1" }),
                "A fullscreen tool can scroll its event log to old entries just like a window.");

            Require(viewer.ApplyAccessibility(new UiAccessibilityPreferences(uiScale: 2f, highContrast: true)).Succeeded,
                "Use the large high-contrast profile.");
            var hudResult = viewer.CreateSurface(new UiSurfaceRequest("log-hud", "Recent events", "", UiSurfaceKind.Hud,
                650f, 280f, Log(Enumerable.Range(0, 512).Select(Entry), newestFirst: true)).WithHudVisibility(UiHudVisibility.Always));
            Require(hudResult.Succeeded, hudResult.ErrorMessage);
            var hud = viewer.Capture("log-hud", Viewport);
            Require(Rows(hud).Select(node => node.Id).SequenceEqual(new[] { "entry-511", "entry-510" }) &&
                hud.Nodes.All(node => node.Kind != "LogViewport") &&
                !SetLogRowOffset((FakeUiSurface)hudResult.Value!, "events", 4d),
                "A 512-entry HUD paints only two newest rows in reverse author order and has no input.");
            CheckAccessibility(hud);
            hudResult.Value!.Dispose();
            LongLineAtDoubleScale(viewer);
            if (report) Console.WriteLine("Fake Log passed literal paint, numbered identities, two-axis scroll anchoring and HUD ellipsis at scale 2.0.");
        }

        private static void LongLineAtDoubleScale(FakeUiService viewer)
        {
            var line = new UiLogEntry(3_600_000_009d, new string('W', 256), new UiSpeaker(new string('N', 32), new UiIdentityRef("orange")),
                tags: new[] { new UiLogTag(new string('A', 24), UiPaintRole.Warning), new UiLogTag(new string('B', 24), UiPaintRole.Raised) },
                id: "wide");
            var entries = new[] { new UiLogEntry(0d, "Earlier", id: "earlier"), line,
                new UiLogEntry(3_600_000_010d, "Later", id: "later") };
            var log = new UiLog(entries, visibleRows: 2, id: "long-log");
            var windowResult = viewer.CreateSurface(new UiSurfaceRequest("long-window", "Long events", "",
                width: 660f, height: 250f, content: log));
            Require(windowResult.Succeeded, windowResult.ErrorMessage);
            var window = (FakeUiSurface)windowResult.Value!;
            var first = window.Capture(Viewport);
            var full = FindRowChild(first, "wide", "LogText");
            var viewport = first.Nodes.Single(node => node.Kind == "LogViewport");
            Require(full.Text == line.Text && full.SemanticLabel == line.Text && full.Clipped &&
                full.TextHeightPixels >= 40f && viewport.Width < full.Width,
                $"The long window keeps the full authored single line and measured body size inside a narrower horizontal viewport. " +
                $"Text length {full.Text.Length}, rendered {full.IsRendered}, clipped {full.Clipped}, " +
                $"text height {full.TextHeightPixels}, line width {full.Width}, viewport width {viewport.Width}.");
            CheckAccessibility(first);

            Require(SetLogHorizontalPosition(window, "long-log", 1d) && SetLogRowOffset(window, "long-log", .25d),
                "The focused Window can move horizontally and vertically with independent viewer state.");
            var atEnd = window.Capture(Viewport);
            var ending = FindRowChild(atEnd, "wide", "LogTag", line.Tags[1].Label);
            Require(ending.IsRendered && !ending.Clipped && ending.Text == line.Tags[1].Label &&
                FindRowChild(atEnd, "wide", "LogText").X < full.X, "The local horizontal offset reveals the whole trailing tag.");
            CheckAccessibility(atEnd);

            var previousRow = Rows(atEnd).Single(node => node.Id == "wide");
            var appended = new UiLog(entries.Append(new UiLogEntry(3_600_000_011d, "Next", id: "next")), visibleRows: 2, id: "long-log");
            Require(window.SetContent(appended).Succeeded, "Append another row to the horizontal viewing state.");
            var after = window.Capture(Viewport);
            var nextRow = Rows(after).Single(node => node.Id == "wide");
            Require(Math.Abs(nextRow.Y - previousRow.Y) < .001f && Math.Abs(nextRow.X - previousRow.X) < .001f,
                "Appending while reading a wide entry keeps the vertical anchor and the horizontal reveal.");
            CheckAccessibility(after);
            window.Dispose();

            var hudResult = viewer.CreateSurface(new UiSurfaceRequest("long-hud", "Long events", "", UiSurfaceKind.Hud,
                360f, 320f, log).WithHudAnchor(UiHudAnchor.Left).WithHudVisibility(UiHudVisibility.Always));
            Require(hudResult.Succeeded, hudResult.ErrorMessage);
            var hud = (FakeUiSurface)hudResult.Value!;
            var capture = hud.Capture(Viewport);
            var body = FindRowChild(capture, "wide", "LogText");
            var speaker = FindRowChild(capture, "wide", "LogSpeaker");
            var time = FindRowChild(capture, "wide", "LogTime");
            Require(body.IsRendered && !body.Clipped && body.SemanticLabel == line.Text && body.Text.EndsWith("…", StringComparison.Ordinal) &&
                body.TextHeightPixels == full.TextHeightPixels &&
                speaker.SemanticLabel == line.Speaker!.Name + ":" && speaker.Text.EndsWith("…", StringComparison.Ordinal) &&
                time.SemanticLabel == log.ElapsedAt(1) && time.Text.EndsWith("…", StringComparison.Ordinal),
                "The newest HUD rows ellipsize the full text, speaker and time while preserving readable role sizes and semantic labels.");
            Require(capture.Nodes.All(node => node.Kind != "LogViewport") &&
                !SetLogHorizontalPosition(hud, "long-log", 1d) &&
                FindRowChild(capture, "wide", "IdentityNumber") is { Text: "1", IsRendered: true } &&
                FindRowChild(capture, "wide", "IdentitySwatch") is { IsRendered: true } &&
                line.Tags.All(tag => FindRowChild(capture, "wide", "LogTag", tag.Label) is { IsRendered: true, Clipped: false } shown &&
                    shown.Text.EndsWith("…", StringComparison.Ordinal) && shown.Width > 0f),
                "The HUD retains the identity mark, readable number and distinct visible cues for both tags without enabling scroll.");
            CheckAccessibility(capture);

            var refused = hud.SetContent(new UiCard(new UiSizedBox(log, width: 70f)));
            Require(refused.ErrorCode == ModErrorCode.InvalidArgument && ReferenceEquals(hud.Content, log),
                "A HUD keeps its admitted log when a replacement is too narrow for the authored field cues.");
        }

        private static UiCapturedNode FindRowChild(UiTreeCapture capture, string rowId, string kind, string? label = null)
        {
            var row = capture.Nodes.Single(node => node.Kind == nameof(UiLogEntry) && node.Id == rowId);
            return capture.Nodes.Single(node => node.Path.StartsWith(row.Path + "/", StringComparison.Ordinal) && node.Kind == kind &&
                (label == null || node.SemanticLabel == label));
        }

        private static UiLog Log(System.Collections.Generic.IEnumerable<UiLogEntry> entries, bool newestFirst = false) =>
            new UiLog(entries, origin: 100d, visibleRows: 2, newestFirst: newestFirst, id: "events");

        private static UiLogEntry Entry(int index) => new UiLogEntry(100d + index, "<b>update</b> " + index,
            new UiSpeaker("Relay", new UiIdentityRef("orange")), tags: new[]
            {
                new UiLogTag("Signal", UiPaintRole.Accent), new UiLogTag("Local", UiPaintRole.Surface)
            }, id: "entry-" + index);

        private static UiCapturedNode[] Rows(UiTreeCapture capture) =>
            capture.Nodes.Where(node => node is { Kind: nameof(UiLogEntry), IsRendered: true }).ToArray();

        private static void CheckAccessibility(UiTreeCapture capture)
        {
            var issues = capture.CheckAccessibility();
            Require(issues.Count == 0, string.Join(", ", issues.Select(issue => issue.Path + " " + issue.Message)));
        }

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "SetLogHorizontalPosition")]
        private static extern bool SetLogHorizontalPosition(FakeUiSurface surface, string id, double position);

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "SetLogRowOffset")]
        private static extern bool SetLogRowOffset(FakeUiSurface surface, string id, double offset);

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
