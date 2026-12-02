using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using TopiaForge.Mods;
using TopiaForge.TestSupport;

namespace TopiaForge.ModManager.Tests
{
    internal static class UiCaptionContractTests
    {
        internal static void Run()
        {
            RequestsStayBoundedAndImmutable();
            OldUiHostsRetainTheirDefaults();
            ConversationCopiesKeepEveryExistingOption();
            PagesWrapAtMeasuredWidths();
            PagesKeepReadingTime();
            ReflowRetainsAnchorAndPlayback();
            BandBoundsAndOverflowWork();
            PlaybackCompletionTargetsOneOccurrence();
            OwnerRetirementClearsEveryCue();
            SettledQueuesAllocateNothing();
            Console.WriteLine("K3 caption contracts passed for safe requests, literal paging, owner lifetime and bounded delivery.");
        }

        private static void RequestsStayBoundedAndImmutable()
        {
            var speaker = new UiSpeaker("Lookout", new UiIdentityRef("sky"));
            var request = new UiCaptionRequest(" \n<b>Alarm</b>\t\u202e now \r ", speaker);
            Require(request.Text == "<b>Alarm</b> now" && ReferenceEquals(request.Speaker, speaker) &&
                request.Kind == UiCaptionKind.Speech && request.Source == null && request.MinimumDuration == 0d &&
                request.Tags.Count == 0, "Caption defaults retain literal text and remove controls.");
            var tags = new[] { " Rain\n outside ", new string('t', 24) };
            var entity = DispatchProxy.Create<IEntity, NoReadProxy>();
            var copy = request.WithTags(tags).WithSource(entity).WithMinimumDuration(15d);
            tags[0] = "Changed";
            Require(copy.Tags is ["Rain outside", { Length: 24 }] && ReferenceEquals(copy.Source, entity) &&
                copy.MinimumDuration == 15d && ReferenceEquals(copy.Speaker, speaker) && copy.Text == request.Text &&
                request.Tags.Count == 0 && request.Source == null && request.MinimumDuration == 0d,
                "Caption options keep independent snapshots and an opaque source reference.");
            Require(copy.WithTags(null).WithSource(null).WithMinimumDuration(0d) is
                { Source: null, Tags.Count: 0, MinimumDuration: 0d }, "Optional caption values can be cleared.");
            Throws<NotSupportedException>(() => ((IList<string>)copy.Tags)[0] = "Changed");

            Require(new UiCaptionRequest(new string('a', 510) + "\U0001F4A1").Text.Length == 512,
                "A complete scalar may occupy the last two of the 512 text units.");
            Require(new UiCaptionRequest("x\ud800").Text == "x\ufffd", "A malformed surrogate becomes a replacement glyph.");
            Throws<ArgumentNullException>(() => new UiCaptionRequest(null!));
            Throws<ArgumentException>(() => new UiCaptionRequest("\t \u202e \n"));
            Throws<ArgumentException>(() => new UiCaptionRequest(new string('a', 513)));
            Throws<ArgumentException>(() => new UiCaptionRequest(new string('a', 511) + " \U0001F4A1" + new string('b', 40)));
            Throws<ArgumentOutOfRangeException>(() => new UiCaptionRequest("Alarm", kind: (UiCaptionKind)(-1)));
            Throws<ArgumentException>(() => request.WithTags(new[] { "" }));
            Throws<ArgumentException>(() => request.WithTags(new[] { new string('t', 25) }));
            Throws<ArgumentNullException>(() => request.WithTags(new string[] { null! }));
            Throws<ArgumentException>(() => request.WithTags(TooManyTags()));
            foreach (var invalid in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -1, 15.01 })
                Throws<ArgumentOutOfRangeException>(() => request.WithMinimumDuration(invalid));
        }

        private static IEnumerable<string> TooManyTags()
        {
            yield return "one";
            yield return "two";
            yield return "three";
            throw new InvalidOperationException("The tag reader moved past the first excess item.");
        }

        private static void OldUiHostsRetainTheirDefaults()
        {
            IUiService local = new LegacyUi();
            IPlayerUi player = new LegacyUi();
            var request = new UiCaptionRequest("Preview line");
            var localResult = local.Captions.Show(request);
            var remoteResult = player.Captions.Show(request);
            Require(ReferenceEquals(local.Captions, player.Captions) && ReferenceEquals(localResult, remoteResult) &&
                !localResult.Succeeded && localResult.ErrorCode == ModErrorCode.Unavailable,
                "Pre-caption hosts share an immutable unavailable result.");
            Require(typeof(IUiService).GetProperty(nameof(IUiService.Captions))!
                .GetCustomAttribute<RequiresTopiaForgeAttribute>()?.Version == UiKitRelease.K3 &&
                typeof(IPlayerUi).GetProperty(nameof(IPlayerUi.Captions))!
                .GetCustomAttribute<RequiresTopiaForgeAttribute>()?.Version == UiKitRelease.K3 &&
                typeof(RobotConversationRequest).GetMethod(nameof(RobotConversationRequest.WithSpeaker))!
                .GetCustomAttribute<RequiresTopiaForgeAttribute>()?.Version == UiKitRelease.K3,
                "New SDK entry points carry the K3 loader floor.");
        }

        private static void ConversationCopiesKeepEveryExistingOption()
        {
            var decisions = new List<string> { "WAIT" };
            var facts = new Dictionary<string, string> { ["state"] = "ready" };
            Func<IReadOnlyDictionary<string, string>?> liveFacts = static () =>
                throw new InvalidOperationException("Copying a request invoked its live callback.");
            var outputs = new List<BrainOutputField> { new BrainOutputField("sector", "Active sector") };
            var request = new RobotConversationRequest("Frame", decisions, facts, liveFacts, 7, .25f, "test-scope",
                "Reply", "Decision", 128, outputs);
            var agent = DispatchProxy.Create<IRobotAgent, NoReadProxy>();
            var copy = request.WithSpeaker(agent);
            decisions[0] = "GO";
            facts["state"] = "changed";
            outputs.Clear();
            Require(copy.SystemFrame == "Frame" && ReferenceEquals(copy.DecisionOptions, request.DecisionOptions) &&
                copy.DecisionOptions[0] == "WAIT" && ReferenceEquals(copy.GroundTruthFacts, request.GroundTruthFacts) &&
                copy.GroundTruthFacts!["state"] == "ready" && ReferenceEquals(copy.LiveFacts, liveFacts) &&
                copy.MaxTurns == 7 && copy.Temperature == .25f && copy.Usage == "test-scope" &&
                copy.ReplyGuidance == "Reply" && copy.DecisionGuidance == "Decision" && copy.MaxReplyChars == 128 &&
                ReferenceEquals(copy.ExtraOutputs, request.ExtraOutputs) && copy.ExtraOutputs!.Count == 1,
                "Changing the speaker keeps every authored option, callback and immutable snapshot.");
            Require(ReferenceEquals(copy.Speaker, agent) && request.Speaker == null && copy.WithSpeaker(null).Speaker == null &&
                ReferenceEquals(copy, copy.WithSpeaker(agent)), "The optional robot can be changed and cleared independently.");
        }

        private static void PagesWrapAtMeasuredWidths()
        {
            var request = new UiCaptionRequest("Wide tiny tiny WW");
            var pages = Prepare(request, 8d, VariableWidth);
            Require(pages.Count == 2 && pages[0].FirstLine == "Wide" && pages[0].SecondLine == "tiny" &&
                pages[1].FirstLine == "tiny" && pages[1].SecondLine == "WW",
                "Caption paging follows measured glyph widths and keeps words intact when they fit.");

            const string grapheme = "\U0001F469\u200d\U0001F4BB";
            var unicode = Prepare(new UiCaptionRequest(grapheme + "e\u0301" + grapheme), 1d,
                static line => new StringInfo(line).LengthInTextElements);
            Require(unicode.Count == 2 && unicode[0].FirstLine == grapheme && unicode[0].SecondLine == "e\u0301" &&
                unicode[1].FirstLine == grapheme && unicode[1].SecondLine == null,
                "Wrapping an overlong word keeps a multi-scalar grapheme together.");

            var sound = Prepare(new UiCaptionRequest("alarm sounds", new UiSpeaker("Alarm"), UiCaptionKind.Sound), 32d);
            Require(sound[0] is { FirstLine: "[alarm sounds]", SecondLine: null },
                "Sound text gets the kit's brackets.");
            Require(!UiCaptionPages.TryCreate(request, .5, VariableWidth, out var tooSmall) && tooSmall == null &&
                !UiCaptionPages.TryCreate(request, 8d, static _ => double.NaN, out var invalid) && invalid == null,
                "A layout that cannot display even one measured character fails without publishing partial pages.");
        }

        private static void PagesKeepReadingTime()
        {
            var request = new UiCaptionRequest("alpha beta gamma delta");
            var pages = Prepare(request, 5d);
            Require(pages.Count == 2 && pages[0] is { FirstLine: "alpha", SecondLine: "beta" } &&
                pages[1] is { FirstLine: "gamma", SecondLine: "delta" }, "Each page contains at most two measured lines.");
            Near(pages[0].DurationSeconds, 1.5 + 9d / 15d, "The first page gets its own reading time.");
            Near(pages[1].DurationSeconds, 1.5 + 10d / 15d, "The second page gets its own reading time.");
            var minimum = Prepare(request.WithMinimumDuration(15d), 5d);
            Near(minimum[0].DurationSeconds, 7.5d, "An explicit minimum applies across every page.");
            Near(minimum[1].DurationSeconds, 7.5d, "An explicit minimum applies across every page.");
            Near(Prepare(new UiCaptionRequest(new string('a', 512)), 512d)[0].DurationSeconds, 8d,
                "The ordinary reading time is capped at eight seconds.");
            Near(Prepare(new UiCaptionRequest("Wait").WithMinimumDuration(15d), 50d)[0].DurationSeconds, 15d,
                "An explicit minimum may exceed the ordinary reading-time cap.");

            var queue = new UiCaptionQueue<int>();
            var cue = new UiCaptionCue<int>(new object(), request, pages, 1);
            queue.Enqueue(cue, 0d);
            var first = queue.GetShown(0);
            Require(!queue.Advance(first.ReadingEndsAt - .01d) && queue.GetShown(0).PageIndex == 0,
                "A page stays on screen for its full measured reading time.");
            Require(queue.Advance(20d) && queue.GetShown(0) is { PageIndex: 1, ShownAt: 20d },
                "A frame delay still lets the next page be read.");
            Near(queue.GetShown(0).ReadingEndsAt, 20d + pages[1].DurationSeconds, "The next page gets its full time.");
            Require(queue.Advance(queue.GetShown(0).ReadingEndsAt) && queue.ShownCount == 0,
                "The final page expires at its advertised deadline.");
        }

        private static void ReflowRetainsAnchorAndPlayback()
        {
            var request = new UiCaptionRequest("one two six red dot tea").WithMinimumDuration(12d);
            var narrow = Prepare(request, 3d);
            var wide = Prepare(request, 7d);
            var queue = new UiCaptionQueue<int>();
            var cue = new UiCaptionCue<int>(new object(), request, narrow, 1, holdForPlayback: true);
            queue.Enqueue(cue, 0d);
            queue.Advance(4d);
            Require(queue.GetShown(0) is { PageIndex: 1, PageCount: 3, Page.FirstLine: "six", ReadingEndsAt: 8d },
                "The first resize begins at the second page.");
            Require(queue.Reflow(cue, Prepare(request, 4d), 4.25d) && queue.GetShown(0).ReadingEndsAt == 8d,
                "Reflow with unchanged text and timing keeps the existing deadline.");
            Require(queue.Reflow(cue, wide, 4.5d) && queue.GetShown(0) is
                { PageIndex: 0, PageCount: 2, Page.SecondLine: "six red", WaitingForPlayback: true, ReadingEndsAt: 10.5d } &&
                queue.GetShown(0).Cue == cue, "A wider layout includes the same source anchor and keeps playback ownership.");
            Require(queue.Reflow(cue, narrow, 4.75d) && queue.GetShown(0) is
                { PageIndex: 1, Page.FirstLine: "six", ReadingEndsAt: 10.5d },
                "Switching size again keeps the original source anchor and does not shorten outstanding reading time.");
            Require(!queue.Reflow(cue, narrow, 4.75d) && queue.FinishPlayback(cue, 5d) &&
                !queue.GetShown(0).WaitingForPlayback, "Reflow is idempotent and the original playback end still applies.");
        }

        private static void BandBoundsAndOverflowWork()
        {
            var owner = new object();
            var retired = new List<UiCaptionCue<int>>();
            var queue = new UiCaptionQueue<int>(retired.Add);
            var sound = new UiCaptionRequest("Bell", kind: UiCaptionKind.Sound);
            var soundPages = Prepare(sound, 25d);
            var speech = new UiCaptionRequest("Ready");
            var speechPages = Prepare(speech, 25d);
            var first = new UiCaptionCue<int>(owner, speech, speechPages, 1);
            var second = new UiCaptionCue<int>(owner, speech, speechPages, 2);
            queue.Enqueue(first, 0d);
            queue.Enqueue(second, 0d);
            var oldest = new UiCaptionCue<int>(owner, sound, soundPages, 3);
            var dropped = new UiCaptionCue<int>(owner, speech, speechPages, 4);
            Require(queue.Enqueue(oldest, 0d) == UiCaptionAdmission.Queued &&
                queue.Enqueue(dropped, 0d) == UiCaptionAdmission.Queued,
                "A caption band shows only two captions at once.");
            for (var index = 5; index <= 10; index++)
                queue.Enqueue(new UiCaptionCue<int>(owner, sound, soundPages, index), 0d);
            var added = new UiCaptionCue<int>(owner, speech, speechPages, 11);
            Require(queue.Enqueue(added, 0d) == UiCaptionAdmission.QueuedAfterDrop &&
                queue.WaitingCount == 8 && retired is [var removed] && ReferenceEquals(dropped, removed),
                "A full waiting queue drops its oldest speech before any older sound.");
            Require(!queue.Advance(1.49d) && queue.GetShown(0).Cue == first && queue.GetShown(1).Cue == second,
                "Queued arrivals leave a visible caption its reading time, with the newest at the bottom.");
            Require(queue.Advance(15d) && queue.GetShown(0).Cue == oldest && queue.GetShown(0).ShownAt == 15d &&
                queue.GetShown(1).Cue.Presentation == 5 && queue.WaitingCount == 6,
                "Promotion is FIFO after the drop, starting each cue's full visible duration now.");
        }

        private static void PlaybackCompletionTargetsOneOccurrence()
        {
            var retired = new List<UiCaptionCue<int>>();
            var queue = new UiCaptionQueue<int>(retired.Add);
            var owner = new object();
            var robotKey = new object();
            var request = new UiCaptionRequest("Ready");
            var pages = Prepare(request, 20d);
            var first = new UiCaptionCue<int>(owner, request, pages, 1, robotKey, holdForPlayback: true);
            var unrelated = new UiCaptionCue<int>(new object(), request, pages, 2, robotKey, holdForPlayback: true);
            var latest = new UiCaptionCue<int>(owner, request, pages, 3, robotKey, holdForPlayback: true);
            queue.Enqueue(first, 0d);
            queue.Enqueue(unrelated, 0d);
            Require(queue.Enqueue(latest, .5d) == UiCaptionAdmission.Replaced &&
                queue.GetShown(0).Cue == unrelated && queue.GetShown(1).Cue == latest &&
                retired is [var prior] && prior == first, "A new robot line replaces its old cue only within its exact owner.");
            Require(!queue.FinishPlayback(first, 2d) && queue.GetShown(1).WaitingForPlayback,
                "A delayed end event for an earlier delivery cannot cancel the replacement.");
            Require(!queue.Advance(7d) && queue.GetShown(1).Cue == latest,
                "A cue remains after reading time while its speech is still playing.");

            var queued = new UiCaptionCue<int>(owner, request, pages, 4, holdForPlayback: true);
            queue.Enqueue(queued, 7d);
            Require(queue.FinishPlayback(queued, 8d) && queue.WaitingCount == 1 &&
                queue.FinishPlayback(latest, 8d) && queue.GetShown(1).Cue == queued &&
                !queue.GetShown(1).WaitingForPlayback && queue.GetShown(1).ShownAt == 8d,
                "Playback may end while a caption waits, and promotion still preserves all reading time.");
            Require(queue.Remove(unrelated, 8d) && !queue.Remove(unrelated, 8d) &&
                queue.GetShown(0).Cue == queued, "Ending a transient status removes only its exact cue.");
            Require(queue.Advance(queue.GetShown(0).ReadingEndsAt) && queue.ShownCount == 0,
                "A promoted cue retires after reading time once playback has ended.");
        }

        private static void OwnerRetirementClearsEveryCue()
        {
            var retired = new List<UiCaptionCue<int>>();
            var queue = new UiCaptionQueue<int>(retired.Add);
            var owner = new string('x', 5);
            var otherOwner = new string('x', 5);
            var request = new UiCaptionRequest("Ready");
            var pages = Prepare(request, 20d);
            queue.Enqueue(new UiCaptionCue<int>(owner, request, pages, 1), 0d);
            queue.Enqueue(new UiCaptionCue<int>(owner, request, pages, 2), 0d);
            queue.Enqueue(new UiCaptionCue<int>(owner, request, pages, 3), 0d);
            var stillLive = new UiCaptionCue<int>(otherOwner, request, pages, 4);
            queue.Enqueue(stillLive, 0d);
            Throws<ArgumentOutOfRangeException>(() => queue.RemoveOwner(owner, double.NaN));
            Require(queue.ShownCount == 2 && queue.WaitingCount == 2 && retired.Count == 0,
                "Invalid clock input leaves the queue unchanged.");
            queue.RemoveOwner(owner, .75d);
            Require(retired.Count == 3 && queue.WaitingCount == 0 && queue.ShownCount == 1 &&
                queue.GetShown(0).Cue == stillLive && queue.GetShown(0).ShownAt == .75d,
                "Stopping a scope retires its shown and queued cues and preserves equal-valued unrelated owners.");
            queue.Clear();
            Require(retired.Count == 4 && queue.ShownCount == 0 && queue.WaitingCount == 0,
                "An epoch clear releases every held cue without replay.");
            queue.Enqueue(stillLive, 0d);
            Require(queue.GetShown(0).ShownAt == 0d, "A new epoch can restart its monotonic clock.");
        }

        private static void SettledQueuesAllocateNothing()
        {
            var owner = new object();
            var request = new UiCaptionRequest("Ready");
            var pages = Prepare(request, 20d);
            var queue = new UiCaptionQueue<int>();
            queue.Enqueue(new UiCaptionCue<int>(owner, request, pages, 1, holdForPlayback: true), 0d);
            queue.Enqueue(new UiCaptionCue<int>(owner, request, pages, 2, holdForPlayback: true), 0d);
            queue.Enqueue(new UiCaptionCue<int>(owner, request, pages, 3), 0d);
            var step = 0d;
            var queueBytes = AllocationProbe.Measure("K3 caption queue settled frames", () =>
            {
                step += .001d;
                if (queue.Advance(step) || queue.ShownCount != 2 || queue.WaitingCount != 1 ||
                    queue.GetShown(1).Page.FirstLine != request.Text)
                    throw new InvalidOperationException("A held caption changed in a settled frame.");
            }, frames: 4096, warmups: 1024);

            IUiService legacy = new LegacyUi();
            var fallbackBytes = AllocationProbe.Measure("K3 caption default capability", () =>
            {
                if (legacy.Captions.Show(request).ErrorCode != ModErrorCode.Unavailable)
                    throw new InvalidOperationException("An old host changed its caption result.");
            }, frames: 4096, warmups: 1024);
            Require(queueBytes == 0 && fallbackBytes == 0,
                "The settled queue and old host capability allocate zero bytes per frame.");
            Console.WriteLine($"K3 captions measured {queueBytes} queue bytes and {fallbackBytes} fallback bytes over 4096 calls each.");
        }

        private static UiCaptionPages Prepare(UiCaptionRequest request, double width, Func<string, double>? measure = null) =>
            UiCaptionPages.TryCreate(request, width, measure ?? (static line => line.Length), out var pages)
                ? pages : throw new InvalidOperationException("The synthetic caption did not fit.");

        private static double VariableWidth(string line)
        {
            var width = 0d;
            foreach (var character in line)
                width += character == 'W' ? 4d : 1d;
            return width;
        }

        private static void Near(double actual, double expected, string message) =>
            Require(Math.Abs(actual - expected) < 1e-10, message);

        private static void Throws<T>(Action action) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new InvalidOperationException("Expected " + typeof(T).Name);
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        public class NoReadProxy : DispatchProxy
        {
            protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
                throw new InvalidOperationException("Creating or copying a caption read a game service.");
        }

        private sealed class LegacyUi : IUiService, IPlayerUi
        {
            public UiAccessibilityPreferences Accessibility => throw new NotSupportedException();
            public OperationResult<UiAccessibilityPreferences> ApplyAccessibility(UiAccessibilityPreferences preferences) =>
                throw new NotSupportedException();
            public OperationResult<IUiSurface> CreateSurface(UiSurfaceRequest request) => throw new NotSupportedException();
            public OperationResult<IUiModal> ShowModal(UiModalRequest request, Action<bool> completed) =>
                throw new NotSupportedException();
            public OperationResult<bool> ShowToast(string message, UiTone tone = UiTone.Neutral) =>
                throw new NotSupportedException();
        }
    }
}
