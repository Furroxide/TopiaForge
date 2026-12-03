namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiSoundSchedulerTests
    {
        private const string PreferenceCases = """
            using System;
            using TopiaForge.Mods;

            namespace TopiaForge.ModManager
            {
                internal static partial class SoundScheduleCases
                {
                    private static void AppliesViewerGainAndAcceptedResult()
                    {
                        var speaker = new Output();
                        var schedule = new UiSoundScheduler(speaker);
                        schedule.SetPreferences(new UiSoundPreferences(.5f, .4f, .8f, .1f, captions: false));
                        var click = new Clip();
                        var banner = new Clip();
                        var siren = new Clip();
                        var accepted = Play(schedule, "source", "click", click, 0, volume: .8f);
                        Play(schedule, "source", "banner", banner, 0, UiSoundCategory.Notification, .8f);
                        Play(schedule, "source", "siren", siren, 0, UiSoundCategory.Alert, .8f);
                        Check(Near(speaker.Gain(click), .16f) && Near(speaker.Gain(banner), .32f) &&
                            Near(speaker.Gain(siren), .04f) && CaptionCount(schedule) == 0,
                            "Every category applies declared gain, its own setting and the viewer's master.");

                        schedule.SetPreferences(new UiSoundPreferences(0f, .4f, .8f, .1f, captions: true));
                        Check(speaker.Gain(click) == 0f && speaker.Gain(banner) == 0f && speaker.Gain(siren) == 0f &&
                            CaptionCount(schedule) == 0, "A live mute changes active gain without replaying past captions.");
                        var muted = new Clip();
                        var mutedResult = Play(schedule, "source", "new-muted", muted, 0, UiSoundCategory.Notification);
                        Check(ReferenceEquals(accepted, mutedResult) && speaker.Has(muted) && speaker.Gain(muted) == 0f &&
                            Caption(schedule, "new-muted").Repetitions == 1,
                            "Muted playback keeps the identical admission and still contributes its sound caption.");

                        var otherOutput = new Output();
                        var other = new UiSoundScheduler(otherOutput);
                        var otherClip = new Clip();
                        Check(ReferenceEquals(accepted, Play(other, "source", "unmuted", otherClip, 0,
                            UiSoundCategory.Notification)) && otherOutput.Gain(otherClip) == 1f && CaptionCount(other) == 0,
                            "Another viewer keeps independent sound and caption preferences.");
                    }

                    private static void BindsCaptionVisibilityAndExpiry()
                    {
                        var speaker = new Output();
                        var schedule = new UiSoundScheduler(speaker);
                        schedule.SetPreferences(new UiSoundPreferences(1, 1, 1, 1, captions: true));
                        var ready = new Clip();
                        Play(schedule, "source", "first", ready, 0);
                        Play(schedule, "source", "second", ready, 0);
                        Play(schedule, "other", "second", ready, 0);
                        Check(CaptionCount(schedule) == 3, "The exact owner is part of caption coalescence.");
                        var revision = schedule.CaptionRevision;
                        Play(schedule, "source", "fourth", ready, 0);
                        Check(CaptionCount(schedule) == 3 && schedule.DroppedCaptions == 1 && schedule.CaptionOverflow == 1 &&
                            schedule.CaptionRevision == revision + 1 && speaker.PlayCalls == 4,
                            "A fourth distinct caption adds only a visible, content-free count and leaves all three chips and audio.");
                        revision = schedule.CaptionRevision;
                        Play(schedule, "source", "first", ready, 49_999);
                        Check(Caption(schedule, "first").Repetitions == 1 && schedule.CaptionRevision == revision,
                            "A coalesced audio duplicate does not invent another played repetition.");
                        Play(schedule, "source", "first", ready, 50_000);
                        var first = Caption(schedule, "first");
                        Check(first.Repetitions == 2 && first.ExpiresAtMicros == 2_050_000 && CaptionCount(schedule) == 3,
                            "A played repeat coalesces even at cap and refreshes its two-second reading time.");
                        schedule.Tick(1_999_999);
                        Check(CaptionCount(schedule) == 3, "The initial captions remain for their full reading time.");
                        schedule.Tick(2_000_000);
                        Check(CaptionCount(schedule) == 1 && Caption(schedule, "first").Repetitions == 2 && schedule.CaptionOverflow == 1,
                            "Only individually expired captions leave at the two-second boundary.");
                        Play(schedule, "source", "new", ready, 2_000_000);
                        Check(CaptionCount(schedule) == 2 && schedule.CaptionOverflow == 1,
                            "The next distinct cue uses a freed slot without replaying an overflowed caption.");
                        schedule.Tick(2_050_000);
                        Check(CaptionCount(schedule) == 1 && Caption(schedule, "new").Repetitions == 1 && schedule.CaptionOverflow == 0,
                            "The count clears when the original chips all retire, even if a new cue is visible.");

                        Play(schedule, "source", "later", ready, 2_050_000);
                        var updated = schedule.CaptionRevision;
                        schedule.SetPreferences(UiSoundPreferences.Default);
                        Check(CaptionCount(schedule) == 0 && schedule.CaptionRevision > updated,
                            "Disabling sound captions immediately clears only this chip pool.");
                    }

                    private static void RetiresOnlyTheNamedPackage()
                    {
                        var speaker = new Output();
                        var schedule = new UiSoundScheduler(speaker);
                        schedule.SetPreferences(new UiSoundPreferences(1, 1, 1, 1, captions: true));
                        var owned = new Clip();
                        var unrelated = new Clip();
                        var loading = new Clip { Status = UiSoundClipState.Loading };
                        var otherLoad = new Clip { Status = UiSoundClipState.Loading };
                        Play(schedule, "leaving", "played", owned, 0);
                        Play(schedule, "other", "played", unrelated, 0);
                        Play(schedule, "leaving", "delayed", loading, 0);
                        Play(schedule, "other", "keep-waiting", otherLoad, 0);
                        schedule.RemoveOwner("leaving");
                        schedule.RemoveOwner("leaving");
                        loading.Status = UiSoundClipState.Ready;
                        otherLoad.Status = UiSoundClipState.Ready;
                        schedule.Tick(10_000);
                        Check(!speaker.Has(owned) && !speaker.Has(loading) && speaker.Has(unrelated) &&
                            speaker.Has(otherLoad) && speaker.Stops == 1 && speaker.PlayCalls == 3 &&
                            schedule.ActiveVoiceCount == 2 && schedule.PendingCount == 0 && CaptionCount(schedule) == 2,
                            "Owner removal discards its pending cue, voice and caption exactly once and retains another package.");
                        Play(schedule, "leaving", "played", owned, 10_000);
                        Check(speaker.Has(owned) && CaptionCount(schedule) == 3,
                            "A newly installed owner has fresh cue identity and budget.");
                        schedule.Clear();
                        schedule.Clear();
                        Check(schedule.ActiveVoiceCount == 0 && schedule.PendingCount == 0 && CaptionCount(schedule) == 0 &&
                            speaker.Stops == 4, "Reset releases every remaining view exactly once.");
                    }

                    private static void RunsWithoutFrameAllocations()
                    {
                        var speaker = new Output();
                        var schedule = new UiSoundScheduler(speaker);
                        var preferences = new UiSoundPreferences(1, 1, 1, 1, captions: true);
                        schedule.SetPreferences(preferences);
                        var ready = new Clip();
                        var live = new UiSoundRef("fixture", "voice");
                        schedule.Play("source", live, UiSoundCategory.Feedback, 1, "voice", ready, 0);
                        Play(schedule, "source", "waiting", new Clip { Status = UiSoundClipState.Loading }, 0);
                        for (var tick = 1; tick <= 10_000; tick++) Exercise(tick);
                        var before = GC.GetAllocatedBytesForCurrentThread();
                        for (var tick = 10_001; tick <= 20_000; tick++) Exercise(tick);
                        Check(GC.GetAllocatedBytesForCurrentThread() == before && schedule.PendingCount == 1 &&
                            schedule.ActiveVoiceCount == 1 && speaker.PlayCalls == 1,
                            "Active playback, caption reads, queued loading and coalesced ingress allocate zero bytes.");
                        schedule.Clear();
                        before = GC.GetAllocatedBytesForCurrentThread();
                        for (var tick = 20_001; tick <= 30_000; tick++) schedule.Tick(tick);
                        Check(GC.GetAllocatedBytesForCurrentThread() == before, "The idle viewer allocates zero bytes per frame.");

                        void Exercise(long at)
                        {
                            schedule.Tick(at);
                            schedule.SetPreferences(preferences);
                            schedule.TryGetCaption(0, out _);
                            schedule.Play("source", live, UiSoundCategory.Feedback, 1, "voice", ready, at);
                        }
                    }

                    private static int CaptionCount(UiSoundScheduler schedule)
                    {
                        var count = 0;
                        for (var slot = 0; slot < 3; slot++)
                            if (schedule.TryGetCaption(slot, out _)) count++;
                        return count;
                    }

                    private static UiSoundCaption Caption(UiSoundScheduler schedule, string label)
                    {
                        for (var slot = 0; slot < 3; slot++)
                            if (schedule.TryGetCaption(slot, out var value) && value.Label == label) return value;
                        throw new InvalidOperationException("Missing expected synthetic caption.");
                    }

                    private static bool Near(float actual, float expected) => MathF.Abs(actual - expected) < .00001f;
                }
            }
            """;
    }
}
