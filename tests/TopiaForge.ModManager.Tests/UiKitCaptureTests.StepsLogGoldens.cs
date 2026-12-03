using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TopiaForge.Mods;
using TopiaForge.Mods.Testing;
using TopiaForge.UiGallery;
using TopiaForge.UiGallery.Pages;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiKitCaptureTests
    {
        private const string StepsLogGoldenPath = "tests/fixtures/ui-kit/k3-steps-log-captures.json";
        private const string StepsLogPackage = "io.github.furroxide.topiaforge.uigallery";
        private const string StepsLogEpoch = "gallery-steps-log";
        private static readonly byte[] StepsLogDigest = new byte[32];

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "SetLogRowOffset")]
        private static extern bool SetGalleryLogOffset(FakeUiSurface surface, string id, double offset);

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "SetLogHorizontalPosition")]
        private static extern bool SetGalleryLogHorizontalPosition(FakeUiSurface surface, string id, double position);

        internal static void WriteStepsLogGoldenManifest(string outputPath) =>
            File.WriteAllText(outputPath, CreateStepsLogGoldenManifest(), new UTF8Encoding(false));

        internal static void VerifyStepsLogGoldenManifest()
        {
            var expected = File.ReadAllText(Path.Combine(Program.FindRepoRoot(), StepsLogGoldenPath));
            var actual = CreateStepsLogGoldenManifest();
            if (expected == actual) return;

            using var baseline = JsonDocument.Parse(expected);
            using var candidate = JsonDocument.Parse(actual);
            var oldCases = baseline.RootElement.GetProperty("cases");
            foreach (var item in candidate.RootElement.GetProperty("cases").EnumerateObject())
                Check(oldCases.TryGetProperty(item.Name, out var old) && JsonElement.DeepEquals(old, item.Value),
                    "K3 Steps and Log capture changed for " + item.Name + ".");
            Check(false, "K3 Steps and Log capture coverage or the sample palette changed.");
        }

        private static string CreateStepsLogGoldenManifest()
        {
            var samplePath = Path.Combine(Program.FindRepoRoot(), "mods", "TopiaForge.UiGallery", "ui", "themes", "survival-identities.json");
            var sampleBytes = File.ReadAllBytes(samplePath);
            var sampleJson = Encoding.UTF8.GetString(sampleBytes);
            var cases = new SortedDictionary<string, GoldenCase>(StringComparer.Ordinal);
            using var senderLife = new FakeModLifetime();
            var sender = new FakeUiService(senderLife);
            GalleryDecorationAssets.Install(sender);
            Check(sender.AddThemeFixture(sampleJson).Succeeded, "Register the owned Gallery Survival identity pack.");
            var sampleDescriptor = ThemeForWire(sender, IdentityGalleryPages.SampleTheme)!;

            foreach (var sample in new[] { false, true })
                foreach (var kind in new[] { UiSurfaceKind.Window, UiSurfaceKind.Hud })
                    foreach (var (width, height) in new[] { (1920, 1080), (2560, 1440) })
                        foreach (var scale in new[] { 1, 2 })
                            foreach (var high in new[] { false, true })
                            {
                                var view = new UiCaptureViewport(width, height);
                                var descriptor = sample ? sampleDescriptor : UiThemePackParser.Default;
                                var environment = FormattableString.Invariant(
                                    $"{descriptor.Id}/{kind}/{width}x{height}/{scale}/{(high ? "high" : "standard")}");

                                foreach (var guest in new[] { false, true })
                                {
                                    foreach (var reduced in new[] { false, true })
                                        foreach (var direction in new[] { UiAxis.Horizontal, UiAxis.Vertical })
                                        {
                                            var key = $"steps/{direction}/{environment}/{(guest ? "guest-local" : "host-local")}/{(reduced ? "reduced" : "full")}";
                                            var preferences = new UiAccessibilityPreferences(high, scale, reduced);
                                            cases.Add(key, CaptureStepExample(key, sampleJson, sample, kind, direction, guest, view, preferences));
                                        }

                                    foreach (var newestFirst in new[] { false, true })
                                    {
                                        var key = $"log/{(newestFirst ? "newest-first" : "oldest-first")}/{environment}/{(guest ? "guest-wire-bounded" : "host-local")}";
                                        var preferences = new UiAccessibilityPreferences(high, scale);
                                        cases.Add(key, CaptureLogExample(key, sampleJson, descriptor, sample, kind, newestFirst, guest, view, preferences));
                                    }
                                }
                            }

            return JsonSerializer.Serialize(new
            {
                schema = 1,
                sampleSha256 = Convert.ToHexString(SHA256.HashData(sampleBytes)),
                cases,
            }, CaptureJson) + "\n";
        }

        private static GoldenCase CaptureStepExample(string key, string sampleJson, bool sample, UiSurfaceKind kind,
            UiAxis direction, bool guest, UiCaptureViewport viewport, UiAccessibilityPreferences preferences)
        {
            using var life = new FakeModLifetime();
            var viewer = new FakeUiService(life);
            PrepareStepsLogViewer(viewer, sampleJson, preferences);
            var now = guest ? 300d : 100d;
            var epoch = StepsLogEpoch + (guest ? "-guest" : "-host");
            ((IUiClockReceiver)viewer).FollowClock(() => now, () => epoch);
            var request = StepsLogGalleryPages.Steps(kind, direction, now, sample);
            var opening = viewer.CreateSurface(request);
            Check(opening.Succeeded, key + ": " + opening.ErrorMessage);
            using var surface = Make(opening);
            viewer.CompletePendingThemeRegistrations();

            using var digest = new StepsLogCaptureDigest(key, surface, viewport);
            var painted = digest.Capture("initial");
            var rows = painted.Nodes.Where(node => node.Kind == nameof(UiStep)).ToArray();
            var expected = ((UiSteps)request.Content!).Steps;
            Check(rows.Length == expected.Count && rows.Select(node => node.StateText).Distinct().Count() == 5,
                key + " shows all five authored step statuses.");
            var rowCount = rows.Select(item => Math.Round(item.Y, 2)).Distinct().Count();
            Check(rowCount == (direction == UiAxis.Horizontal ? 2 : 5),
                key + " places all complete cards across the required rows. Observed " + rowCount + ".");
            for (var index = 0; index < rows.Length; index++)
                VerifyStepMarks(key, painted, rows[index], expected[index], index, preferences.ReducedMotion);
            if (direction == UiAxis.Vertical) return digest.Finish();

            ObserveCountdown(key, painted, 12d, "0:12");
            now += 6d;
            ObserveCountdown(key, digest.Capture("counting-down"), 6d, "0:06");
            epoch += "-replacement";
            ObserveCountdown(key, digest.Capture("retained-epoch-zero"), 0d, "0:00");
            Check(ReferenceEquals(request.Content, surface.Content), key + " retains the original steps across the clock change.");
            return digest.Finish();
        }

        private static void VerifyStepMarks(string key, UiTreeCapture capture, UiCapturedNode row, UiStep step, int index, bool reduced)
        {
            Check(row.IsRendered && !row.Clipped && row.SemanticLabel == step.Label + ", " + step.Status &&
                row.StateText == step.Status.ToString(), key + " exposes the authored label and word for " + step.Label + ".");
            var children = ChildrenOf(capture, row).ToArray();
            var numeral = (index + 1).ToString(CultureInfo.InvariantCulture);
            var mark = step.Status switch
            {
                UiStepStatus.Pending or UiStepStatus.Active => children.Any(node => node.Kind == "StepNumber" && node.Text == numeral),
                UiStepStatus.Done => children.Any(node => node.Kind == "StepGlyph" && node.Path.EndsWith("glyph:Check", StringComparison.Ordinal)),
                UiStepStatus.Failed => children.Any(node => node.Kind == "StepGlyph" && node.Path.EndsWith("glyph:Cross", StringComparison.Ordinal)),
                UiStepStatus.Skipped => children.Any(node => node.Kind == "StepDash"),
                _ => false,
            };
            Check(mark && children.Any(node => node.Kind == "StepStatus" && node.Text == step.Status.ToString()),
                key + " shows a mark and readable status word for " + step.Label + ".");
            Check(children.Any(node => node.Kind == "StepActiveRing") == (step.Status == UiStepStatus.Active && !reduced),
                key + " active rings respect reduced motion.");
        }

        private static void ObserveCountdown(string key, UiTreeCapture capture, double remaining, string text)
        {
            var digits = capture.Nodes.Single(node => node.Kind == "StepCountdownDigits");
            Check(digits.Id == StepsLogGalleryPages.CountdownId && digits.RemainingSeconds == remaining && digits.Text == text &&
                ChildrenOf(capture, capture.Nodes.Single(node => node.Path == digits.Path[..digits.Path.LastIndexOf('/')]))
                    .Any(node => node.Kind == "StepCountdownCue") == (remaining <= 8d),
                key + " shows the formatted deadline, actual remaining seconds and threshold cue.");
        }

        private static GoldenCase CaptureLogExample(string key, string sampleJson, UiThemeDescriptor descriptor, bool sample,
            UiSurfaceKind kind, bool newestFirst, bool guest, UiCaptureViewport viewport, UiAccessibilityPreferences preferences)
        {
            using var context = new FakeModContext();
            var viewer = context.Ui;
            PrepareStepsLogViewer(viewer, sampleJson, preferences);
            var controller = new GalleryLogPreview(kind, newestFirst, sample, context.Logger);
            var request = guest ? StepsLogGalleryPages.Log(kind, newestFirst, sample, bounded: true) : controller.Request();
            var next = StepsLogGalleryPages.Log(kind, newestFirst, sample, bounded: guest, appended: true);
            var expectedCount = guest ? StepsLogGalleryPages.BoundedLogSize : StepsLogGalleryPages.LogSize;
            using var first = OpenLogFixture(viewer, controller, request, descriptor, guest);
            using var digest = new StepsLogCaptureDigest(key, first, viewport);
            var initial = digest.Capture("newest-before");
            VerifyLogInitial(key, initial, kind, newestFirst, descriptor, preferences.HighContrast, sample);
            VerifyWideLog(key, initial, kind);
            ReadLog(key, first, expectedCount);
            if (!guest && !sample && !newestFirst && kind == UiSurfaceKind.Window &&
                preferences.UiScale == 1f && !preferences.HighContrast)
            {
                var held = first.Content!;
                var bytes = TopiaForge.TestSupport.AllocationProbe.Measure("settled Gallery log",
                    () => _ = first.SetContent(held), frames: 1024, warmups: 64);
                Check(bytes == 0 && ReferenceEquals(held, first.Content),
                    "A settled 512-entry Gallery log retains the original tree with zero allocation.");
            }
            AppendLogFixture(key, controller, first, next, descriptor, guest);
            var appended = digest.Capture("newest-after");
            VerifyLogTip(key, appended, newestFirst, appended: true);
            ReadLog(key, first, expectedCount);
            Check(!first.TryFindNode(StepsLogGalleryPages.AppendId, out _), key + " retires the canonical append action after its one replacement.");

            if (kind == UiSurfaceKind.Hud)
            {
                Check(!SetGalleryLogOffset(first, StepsLogGalleryPages.LogId, 1d) &&
                    !SetGalleryLogHorizontalPosition(first, StepsLogGalleryPages.LogId, 1d), key + " is read-only in the HUD.");
                return digest.Finish();
            }

            Check(SetGalleryLogHorizontalPosition(first, StepsLogGalleryPages.LogId, 1d),
                key + " can scroll to the rightmost part of the live long entry.");
            var farRight = digest.Capture("horizontal-end");
            var longRow = farRight.Nodes.Single(node => node.Id == StepsLogGalleryPages.EntryId(511));
            Check(ChildrenOf(farRight, longRow).Any(node => node.Kind == "LogTag" && node.IsRendered && !node.Clipped &&
                node.Text == StepsLogGalleryPages.WideLogLastTag), key + " fully reveals the final authored tag.");
            first.Dispose();
            var scrolledController = new GalleryLogPreview(kind, newestFirst, sample, context.Logger);
            var scrolledRequest = guest ? request : scrolledController.Request();
            using var scrolled = OpenLogFixture(viewer, scrolledController, scrolledRequest, descriptor, guest);
            Check(SetGalleryLogOffset(scrolled, StepsLogGalleryPages.LogId, guest ? 1d : 8d), key + " allows window scrolling.");
            var before = VisibleLogRows(digest.Capture("scrolled-before", scrolled));
            AppendLogFixture(key, scrolledController, scrolled, next, descriptor, guest);
            var after = VisibleLogRows(digest.Capture("scrolled-after", scrolled));
            Check(before.Length == StepsLogGalleryPages.VisibleLogRows && before.SequenceEqual(after) &&
                !after.Contains(StepsLogGalleryPages.EntryId(512)), key + " preserves the same visible entry IDs and row order on append.");
            return digest.Finish();
        }

        private static FakeUiSurface OpenLogFixture(FakeUiService viewer, GalleryLogPreview controller, UiSurfaceRequest request,
            UiThemeDescriptor descriptor, bool guest)
        {
            FakeUiSurface surface;
            if (guest)
            {
                var (content, envelope) = DecodeGalleryLog(request, descriptor, 1);
                var incoming = new UiSurfaceRequest(request.Id, request.Title, request.Body, request.Kind, request.Width, request.Height, content);
                if (request.Kind == UiSurfaceKind.Hud)
                    incoming = incoming.WithHudAnchor(request.HudAnchor).WithHudVisibility(request.HudVisibility);
                surface = Make(CreateReceivedSurface(viewer, incoming, envelope));
            }
            else
            {
                surface = Make(viewer, request);
                controller.Attach(surface);
            }
            viewer.CompletePendingThemeRegistrations();
            return surface;
        }

        private static void AppendLogFixture(string key, GalleryLogPreview controller, FakeUiSurface surface, UiSurfaceRequest next,
            UiThemeDescriptor descriptor, bool guest)
        {
            if (guest)
            {
                var (content, _) = DecodeGalleryLog(next, descriptor, 2);
                Check(surface.SetContent(content).Succeeded, key + " admits the decoded bounded Log replacement.");
            }
            else if (surface.Request.Kind == UiSurfaceKind.Window)
                Check(surface.ActivateButton(StepsLogGalleryPages.AppendId).Succeeded, key + " invokes the real Gallery append button.");
            else
                controller.Append();
        }

        private static (UiNode Content, UiWireEnvelope Envelope) DecodeGalleryLog(UiSurfaceRequest request,
            UiThemeDescriptor descriptor, ulong generation)
        {
            var theme = request.Theme == null ? null : descriptor;
            var envelope = new UiWireEnvelope(StepsLogPackage, StepsLogDigest, generation, theme?.Id,
                theme == null ? StepsLogDigest : theme.Digest.Span);
            Check(UiWireCodec.RequiredContractVersion(request.Content) == UiWireCodec.IdentityContractVersion,
                "The bounded Log uses the v4 contract.");
            var writer = new WorldWireWriter();
            UiWireCodec.Write(writer, request.Content!, StepsLogEpoch, envelope);
            var reader = new WorldWireReader();
            reader.Reset(writer.Segment.ToArray());
            var decoded = UiWireCodec.ReadWithEnvelope(reader, (_, _) => { }, StepsLogEpoch, out var received);
            UiWireCodec.End(reader);
            Check(decoded != null && received != null && received.OwnerPackageId == StepsLogPackage &&
                received.ThemeId == theme?.Id && received.Generation == generation, "Preserve the fixture envelope during decoding.");
            return (decoded!, received!);
        }

        private static void ReadLog(string key, FakeUiSurface surface, int expectedCount)
        {
            Check(surface.TryFindNode(StepsLogGalleryPages.LogId, out var found) && found is UiLog log &&
                log.Entries.Count == expectedCount && log.Entries.Select(entry => entry.Id).Distinct().Count() == expectedCount,
                key + " retains the full declared data with unique stable IDs.");
        }

        private static void VerifyLogInitial(string key, UiTreeCapture capture, UiSurfaceKind kind, bool newestFirst,
            UiThemeDescriptor descriptor, bool highContrast, bool sample)
        {
            VerifyLogTip(key, capture, newestFirst, appended: false);
            Check(capture.Nodes.Any(node => node.Kind == "LogViewport" && node.IsRendered) == (kind == UiSurfaceKind.Window),
                key + " exposes a scroll viewport in the window route.");
            var known = capture.Nodes.Single(node => node.Id == StepsLogGalleryPages.EntryId(506));
            var literal = capture.Nodes.Single(node => node.Id == StepsLogGalleryPages.EntryId(507));
            var identity = IdentityGalleryPalette.For(sample).Entries[0];
            Check(known.ThemeId == descriptor.Id && known.Identity == identity.Id && known.IdentityNumber == identity.Number &&
                ChildrenOf(capture, known).Any(node => node.Kind == "LogSpeaker" && node.Text == "Mara:") &&
                ChildrenOf(capture, known).Any(node => node.Kind == "IdentityNumber" && node.Text == "1"),
                key + " resolves the first speaker's numbered identity in the active palette.");
            Check(literal.Identity == null && ChildrenOf(capture, literal).Any(node => node.Kind == "LogSpeaker" && node.Text == "Ivo:") &&
                ChildrenOf(capture, literal).Any(node => node.Kind == "LogText" && node.Text == "<b>Gate</b> clear"),
                key + " shows a speaker without identity and sanitizes a newline while preserving literal markup.");
            Check(capture.Nodes.Where(node => node.Kind == "LogTime").Select(node => node.Text).ToHashSet(StringComparer.Ordinal)
                .IsSupersetOf(new[] { "0:00", "0:07", "1:10", "1:00:07" }), key + " shows clamped, minute and hour formats.");
            var scheme = descriptor.SelectScheme(kind == UiSurfaceKind.Hud, highContrast);
            var tags = capture.Nodes.Where(node => node.Kind == "LogTag").ToArray();
            foreach (var role in Enum.GetValues<UiPaintRole>())
            {
                var colors = scheme.GetPair(role);
                Check(tags.Any(node => node.Text == role.ToString() && node.InkColor == colors.On.ToString() &&
                    node.FillColor == colors.Fill.ToString() && node.IsRendered), key + " paints the " + role + " tag.");
            }
        }

        private static void VerifyWideLog(string key, UiTreeCapture capture, UiSurfaceKind kind)
        {
            var row = capture.Nodes.Single(node => node.Id == StepsLogGalleryPages.EntryId(511));
            var children = ChildrenOf(capture, row);
            var message = children.Single(node => node.Kind == "LogText");
            Check(message.SemanticLabel == StepsLogGalleryPages.WideLogText && message.TextHeightPixels >= 20f,
                key + " preserves the full event and body role size.");
            if (kind == UiSurfaceKind.Window)
            {
                Check(message.Text == StepsLogGalleryPages.WideLogText && message.Clipped &&
                    message.Width > capture.Nodes.Single(node => node.Kind == "LogViewport").Width,
                    key + " preserves the complete single-line text in the horizontal scroller.");
            }
            else
            {
                Check(message.Text.EndsWith("…", StringComparison.Ordinal) && message.IsRendered && !message.Clipped &&
                    children.Any(node => node.Kind == "LogSpeaker" && node.SemanticLabel == "Maintenance Dispatch:" && node.IsRendered) &&
                    children.Any(node => node.Kind == "IdentityNumber" && node.IsRendered) &&
                    children.Count(node => node.Kind == "LogTag" && node.IsRendered) == 2,
                    key + " shows the HUD ellipsis at role size with every authored cue.");
            }
        }

        private static void VerifyLogTip(string key, UiTreeCapture capture, bool newestFirst, bool appended)
        {
            var expected = Enumerable.Range(appended ? 507 : 506, StepsLogGalleryPages.VisibleLogRows);
            if (newestFirst) expected = expected.Reverse();
            Check(VisibleLogRows(capture).SequenceEqual(expected.Select(StepsLogGalleryPages.EntryId)),
                key + " reveals exactly the newest bounded rows in the authored order.");
        }

        private static string?[] VisibleLogRows(UiTreeCapture capture) => capture.Nodes
            .Where(node => node.Kind == nameof(UiLogEntry) && node.IsRendered).Select(node => node.Id).ToArray();

        private static IEnumerable<UiCapturedNode> ChildrenOf(UiTreeCapture capture, UiCapturedNode root) =>
            capture.Nodes.Where(node => node.IsRendered && node.Path.StartsWith(root.Path + "/", StringComparison.Ordinal));

        private static void PrepareStepsLogViewer(FakeUiService ui, string sample, UiAccessibilityPreferences preferences)
        {
            GalleryDecorationAssets.Install(ui);
            Check(ui.AddThemeFixture(sample).Succeeded, "Install the Gallery sample theme for this viewer.");
            Check(ui.ApplyAccessibility(preferences).Succeeded, "Use the fixture's exact scale, contrast and motion settings.");
        }

        private sealed class StepsLogCaptureDigest : IDisposable
        {
            private readonly string key;
            private readonly FakeUiSurface surface;
            private readonly UiCaptureViewport viewport;
            private readonly IncrementalHash digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            private int snapshots;
            private int visible;

            internal StepsLogCaptureDigest(string key, FakeUiSurface surface, UiCaptureViewport viewport) =>
                (this.key, this.surface, this.viewport) = (key, surface, viewport);

            internal UiTreeCapture Capture(string stage, FakeUiSurface? alternate = null)
            {
                var capture = (alternate ?? surface).Capture(viewport);
                var issues = capture.CheckAccessibility();
                Check(issues.Count == 0, key + "/" + stage + ": " +
                    string.Join(", ", issues.Select(issue => issue.Kind + " at " + issue.Path)));
                digest.AppendData(JsonSerializer.SerializeToUtf8Bytes(new
                {
                    stage,
                    nodes = capture.Nodes.Select(node => new
                    {
                        basic = GoldenNode(node),
                        node.State,
                        node.StateText,
                        node.RemainingSeconds,
                        node.Identity,
                        node.IdentityNumber,
                        node.IdentityPattern,
                    }),
                }, CaptureJson));
                snapshots++;
                visible += capture.Nodes.Count(node => node.IsRendered);
                return capture;
            }

            internal GoldenCase Finish() => new GoldenCase(snapshots, visible, Convert.ToHexString(digest.GetHashAndReset()));
            public void Dispose() => digest.Dispose();
        }
    }
}
