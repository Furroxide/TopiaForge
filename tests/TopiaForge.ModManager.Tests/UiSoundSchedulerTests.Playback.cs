namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiSoundSchedulerTests
    {
        private const string PlaybackCases = """
            using System;
            using System.Linq;
            using TopiaForge.Mods;

            namespace TopiaForge.ModManager
            {
                internal static partial class SoundScheduleCases
                {
                    public static void Prove()
                    {
                        EnforcesClipDeadline();
                        PreservesExactBucketAndDuplicateWindow();
                        BoundsWaitingLoad();
                        PicksOldestPermittedVoice();
                        KeepsTheOldVoiceOnPlaybackFailure();
                        AppliesViewerGainAndAcceptedResult();
                        BindsCaptionVisibilityAndExpiry();
                        RetiresOnlyTheNamedPackage();
                        RunsWithoutFrameAllocations();
                    }

                    private static void EnforcesClipDeadline()
                    {
                        var speaker = new Output();
                        var schedule = new UiSoundScheduler(speaker);
                        schedule.SetPreferences(new UiSoundPreferences(1, 1, 1, 1, captions: true));
                        var rightOnTime = new Clip { Status = UiSoundClipState.Loading };
                        var accepted = Play(schedule, "owned", "ready", rightOnTime, 0);
                        schedule.Tick(249_999);
                        Check(accepted.Succeeded && speaker.PlayCalls == 0 && schedule.PendingCount == 1,
                            "The accepted loading cue waits without starting prematurely.");
                        rightOnTime.Status = UiSoundClipState.Ready;
                        schedule.Tick(250_000);
                        Check(speaker.PlayCalls == 1 && schedule.PendingCount == 0 && schedule.DroppedLate == 0 &&
                            Caption(schedule, "ready").ExpiresAtMicros == 2_250_000,
                            "A ready clip at exactly 250 ms plays and starts its caption at playback.");

                        var late = new Clip { Status = UiSoundClipState.Loading };
                        Play(schedule, "owned", "late", late, 400_000);
                        schedule.Tick(650_000);
                        var polls = late.Polls;
                        late.Status = UiSoundClipState.Ready;
                        schedule.Tick(650_001);
                        Check(speaker.PlayCalls == 1 && schedule.PendingCount == 0 && schedule.DroppedLate == 1 &&
                            late.Polls == polls && CaptionCount(schedule) == 1,
                            "A clip after 250 ms is counted and discarded before its ready state can start playback.");

                        var failed = new Clip { Status = UiSoundClipState.Loading };
                        Play(schedule, "owned", "failed", failed, 700_000);
                        failed.Status = UiSoundClipState.Failed;
                        schedule.Tick(710_000);
                        Check(schedule.FailedPlayback == 1 && schedule.PendingCount == 0 && speaker.PlayCalls == 1,
                            "An unavailable clip retires promptly without a voice or caption.");
                    }

                    private static void PreservesExactBucketAndDuplicateWindow()
                    {
                        var speaker = new Output();
                        var schedule = new UiSoundScheduler(speaker);
                        var ready = new Clip();
                        for (var index = 0; index < 16; index++)
                            Check(Play(schedule, "owned", "burst-" + index, ready, 0).Succeeded,
                                "All 16 fresh cues fit the admitted burst.");
                        var rejected = new Clip();
                        Check(Play(schedule, "owned", "unpaid", rejected, 0).ErrorCode == ModErrorCode.RateLimited &&
                            rejected.Polls == 0 && speaker.PlayCalls == 16,
                            "The seventeenth fresh cue is rate limited before observing its clip.");
                        Check(schedule.ActiveVoiceCount == 4 && speaker.Count == 4,
                            "One package can occupy exactly four voices during its burst.");
                        Check(Play(schedule, "owned", "burst-15", rejected, 49_999).Succeeded && rejected.Polls == 0 &&
                            speaker.PlayCalls == 16, "The duplicate consumes neither a token nor a clip read.");
                        Check(Play(schedule, "second", "burst-15", ready, 49_999).Succeeded && speaker.PlayCalls == 17,
                            "Another package has its own identical cue and rate budget.");
                        Check(Play(schedule, "owned", "unpaid", rejected, 124_999).ErrorCode == ModErrorCode.RateLimited &&
                            Play(schedule, "owned", "unpaid", rejected, 125_000).Succeeded && rejected.Polls == 1,
                            "The eighth-per-second refill admits one new cue at exactly 125 ms.");
                        Check(Play(schedule, "owned", "backwards", rejected, 1).ErrorCode == ModErrorCode.RateLimited,
                            "A reversed clock cannot refill the owner budget.");

                        speaker = new Output();
                        schedule = new UiSoundScheduler(speaker);
                        Play(schedule, "owned", "same", ready, 0);
                        Play(schedule, "owned", "same", ready, 49_999);
                        Check(speaker.PlayCalls == 1, "An equal ordinal pack and cue coalesces below 50 ms.");
                        Play(schedule, "owned", "same", ready, 50_000);
                        Check(speaker.PlayCalls == 2, "The independent replay at exactly 50 ms is fresh.");
                        Play(schedule, "owned", "same", ready, 50_000, pack: "other-pack");
                        Check(speaker.PlayCalls == 3, "Pack identity is part of cue coalescence.");
                    }

                    private static void BoundsWaitingLoad()
                    {
                        var speaker = new Output();
                        var schedule = new UiSoundScheduler(speaker);
                        var held = new Clip { Status = UiSoundClipState.Loading };
                        for (var index = 0; index < 16; index++) Play(schedule, "owned", "waiting-" + index, held, 0);
                        Play(schedule, "owned", "integral-one", held, 125_000);
                        Play(schedule, "owned", "integral-two", held, 250_000);
                        Check(schedule.PendingCount == 18 && schedule.DroppedCapacity == 0 && schedule.ActiveVoiceCount == 0,
                            "The pending cap holds one burst plus the two exact deadline-window refills.");
                        held.Status = UiSoundClipState.Ready;
                        schedule.Tick(250_000);
                        Check(schedule.PendingCount == 0 && schedule.ActiveVoiceCount == 4 && speaker.PlayCalls == 18,
                            "Pending promotion uses the ordinary package voice limit for every start.");
                    }

                    private static void PicksOldestPermittedVoice()
                    {
                        var speaker = new Output();
                        var schedule = new UiSoundScheduler(speaker);
                        var oldestAlert = new Clip();
                        var earliestNotice = new Clip();
                        var oldestFeedback = new Clip();
                        var nextFeedback = new Clip();
                        Play(schedule, "source", "alert", oldestAlert, 0, UiSoundCategory.Alert);
                        Play(schedule, "source", "notice", earliestNotice, 0, UiSoundCategory.Notification);
                        Play(schedule, "source", "old-feedback", oldestFeedback, 0);
                        Play(schedule, "source", "next-feedback", nextFeedback, 0);
                        FillAlerts(schedule, "one");
                        FillAlerts(schedule, "two");
                        var freshFeedback = new Clip();
                        Check(schedule.ActiveVoiceCount == 12 && speaker.Count == 12, "The voice pool holds exactly twelve slots.");
                        Play(schedule, "third", "fresh-feedback", freshFeedback, 0);
                        Check(!speaker.Has(oldestFeedback) && speaker.Has(nextFeedback) && speaker.Has(earliestNotice) &&
                            speaker.Has(oldestAlert) && schedule.ActiveVoiceCount == 12,
                            "At global capacity the oldest feedback goes first even when alert and notification are older.");
                        var newNotice = new Clip();
                        Play(schedule, "fourth", "new-notice", newNotice, 0, UiSoundCategory.Notification);
                        Check(!speaker.Has(nextFeedback) && speaker.Has(freshFeedback),
                            "Equal priority is resolved by actual start order at one timestamp.");
                        Play(schedule, "fifth", "fresh-alert", new Clip(), 0, UiSoundCategory.Alert);
                        Check(!speaker.Has(freshFeedback) && speaker.Has(earliestNotice) && speaker.Has(newNotice),
                            "An alert also takes feedback before notification.");
                        var limited = Play(schedule, "sixth", "lower", new Clip(), 0);
                        Check(limited.Succeeded && schedule.DroppedCapacity == 1 && speaker.Has(earliestNotice) &&
                            speaker.Has(newNotice) && speaker.Has(oldestAlert),
                            "Feedback cannot replace a higher priority when feedback is exhausted.");
                        Play(schedule, "seventh", "next-alert", new Clip(), 0, UiSoundCategory.Alert);
                        Check(!speaker.Has(earliestNotice) && speaker.Has(newNotice) && speaker.Has(oldestAlert),
                            "The highest eligible arrival replaces the oldest notification.");
                        Play(schedule, "eighth", "another-alert", new Clip(), 0, UiSoundCategory.Alert);
                        var before = speaker.PlayCalls;
                        foreach (var category in Enum.GetValues<UiSoundCategory>())
                            Check(Play(schedule, "ninth", "highest-" + category.ToString().ToLowerInvariant(), new Clip(), 0, category).Succeeded,
                                "Saturation does not reveal a private viewer setting or backend result through Play.");
                        Check(schedule.DroppedCapacity == 4 && speaker.PlayCalls == before && speaker.Has(oldestAlert),
                            "An all-alert pool drops arrivals without evicting an alert.");

                        speaker = new Output();
                        schedule = new UiSoundScheduler(speaker);
                        FillAlerts(schedule, "locked");
                        var outside = new Clip();
                        Play(schedule, "other", "outside", outside, 0);
                        Play(schedule, "locked", "fifth", new Clip(), 0, UiSoundCategory.Alert);
                        Check(speaker.Has(outside) && speaker.Count == 5 && schedule.DroppedCapacity == 1,
                            "The package cap cannot borrow free or lower-priority slots from other owners.");
                    }

                    private static void KeepsTheOldVoiceOnPlaybackFailure()
                    {
                        var speaker = new Output();
                        var schedule = new UiSoundScheduler(speaker);
                        var old = new Clip();
                        Play(schedule, "root", "old", old, 0);
                        for (var index = 0; index < 3; index++)
                            Play(schedule, "root", "later-" + index, new Clip(), 0);
                        speaker.Reject = true;
                        Play(schedule, "root", "replacement", new Clip(), 0, UiSoundCategory.Alert);
                        Check(speaker.Has(old) && schedule.ActiveVoiceCount == 4 && schedule.FailedPlayback == 1 &&
                            speaker.Stops == 0, "A failed replacement preserves the old voice and ownership.");
                        speaker.Reject = false;
                        speaker.Finish(old);
                        schedule.Tick(1);
                        Check(!speaker.Has(old) && speaker.Stops == 1 && schedule.ActiveVoiceCount == 3,
                            "An ended voice releases its native slot.");
                    }

                    private static void FillAlerts(UiSoundScheduler schedule, string owner)
                    {
                        for (var index = 0; index < 4; index++)
                            Play(schedule, owner, "urgent-" + index, new Clip(), 0, UiSoundCategory.Alert);
                    }

                    private static OperationResult<bool> Play(UiSoundScheduler schedule, string owner, string id, Clip clip, long at,
                        UiSoundCategory category = UiSoundCategory.Feedback, float volume = 1f, string pack = "fixture") =>
                        schedule.Play(owner, new UiSoundRef(pack, id), category, volume, id, clip, at);

                    private static void Check(bool value, string message)
                    {
                        if (!value) throw new InvalidOperationException(message);
                    }

                    private sealed class Clip : IUiSoundClipSource
                    {
                        internal UiSoundClipState Status = UiSoundClipState.Ready;
                        internal int Polls;
                        public UiSoundClipState State { get { Polls++; return Status; } }
                    }

                    private sealed class Output : IUiSoundVoiceOutput
                    {
                        private readonly Clip?[] playing = new Clip[16];
                        private readonly bool[] completed = new bool[16];
                        private readonly float[] gain = new float[16];
                        internal bool Reject;
                        internal int PlayCalls;
                        internal int Stops;
                        internal int Count => playing.Count(clip => clip != null);

                        public bool TryPlay(int slot, IUiSoundClipSource clip, float volume)
                        {
                            PlayCalls++;
                            if (Reject) return false;
                            playing[slot] = (Clip)clip;
                            gain[slot] = volume;
                            completed[slot] = false;
                            return true;
                        }

                        public bool IsPlaying(int slot) => playing[slot] != null && !completed[slot];
                        public void SetGain(int slot, float volume) => gain[slot] = volume;
                        public void Stop(int slot) { Stops++; playing[slot] = null; }
                        internal bool Has(Clip clip) => Array.IndexOf(playing, clip) >= 0;
                        internal void Finish(Clip clip) => completed[Array.IndexOf(playing, clip)] = true;
                        internal float Gain(Clip clip) => gain[Array.IndexOf(playing, clip)];
                    }
                }
            }
            """;
    }
}
