using System;
using TopiaForge.Mods;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiScreenEffectsTests
    {
        private static void LimitsAndSamplesEachFlash()
        {
            var view = new UiScreenEffects();
            view.TryAdd(1, UiScreenEffect.Flash(UiTone.Danger, .5f), 0);
            view.TryAdd(2, UiScreenEffect.Flash(UiTone.Danger, .5f), 0);
            view.TryAdd(3, UiScreenEffect.Flash(UiTone.Neutral, .5f), 0);
            view.TryAdd(4, UiScreenEffect.Flash(UiTone.Muted, .4f), 0);
            view.TryAdd(5, UiScreenEffect.Flash(UiTone.Warning, .5f), 0);
            Span<UiScreenFlashSample> samples = stackalloc UiScreenFlashSample[4];
            Check(view.LeaseCount == 5 && view.ReadFlashes(samples) == 0 && view.Current.FlashesShown == 0,
                "Every accepted flash queues once before its first presentation step.");
            view.Advance(0);
            Check(view.ReadFlashes(samples) == 3 && view.Current.FlashesShown == 3 && view.Current.FlashesDropped == 2 &&
                view.IsActive(1) && !view.IsActive(2) && view.IsActive(3) && view.IsActive(4) && !view.IsActive(5),
                "Only three flashes can start together, with at most one Danger in the rolling second.");
            Check(samples[0].LeaseId == 1 && samples[1].LeaseId == 3 && samples[2].LeaseId == 4 &&
                samples[0].Strength == 0f && samples[1].Strength == 0f, "Flashes start at zero in their individual envelopes.");
            view.Advance(30_000);
            view.ReadFlashes(samples);
            Check(Near(samples[0].Strength, .125f) && Near(samples[1].Strength, .25f) && Near(samples[2].Strength, .2f),
                "The 60 ms rise applies separately and bounds Danger to a 0.25 peak.");
            view.Advance(60_000);
            view.ReadFlashes(samples);
            Check(Near(samples[0].Strength, .25f) && Near(samples[1].Strength, .5f) && Near(samples[2].Strength, .4f) &&
                samples[1].Color.SameAs(new UiScreenEffectColor(1, 1, 1)), "At the peak each cue retains its own fixed colour and alpha.");
            view.Advance(60_001);
            view.ReadFlashes(samples);
            Check(samples[1].Strength < .5f, "The fall begins immediately after the peak with no hold.");
            view.Advance(180_000);
            view.ReadFlashes(samples);
            Check(Near(samples[0].Strength, .125f) && Near(samples[1].Strength, .25f), "The fall lasts exactly 240 ms.");
            view.Advance(299_999);
            Check(view.IsActive(1) && view.ReadFlashes(samples) == 3 && samples[1].Strength > 0f,
                "The last visible sample is present before the 300 ms lifetime endpoint.");
            view.Advance(300_000);
            Check(!view.IsActive(1) && view.LeaseCount == 0 && view.ReadFlashes(samples) == 0 && !view.NeedsTick,
                "At 300 ms all completed flash leases and their paint retire.");

            view.TryAdd(6, UiScreenEffect.Flash(UiTone.Success), 999_999);
            view.Advance(999_999);
            Check(!view.IsActive(6) && view.Current.FlashesDropped == 3,
                "An over-limit flash drops immediately before the rolling boundary.");
            view.Advance(1_000_000);
            Check(view.ReadFlashes(samples) == 0 && view.Current.FlashesShown == 3,
                "A dropped flash never reappears after its original rolling window.");
            view.TryAdd(7, UiScreenEffect.Flash(UiTone.Danger), 1_000_000);
            view.Advance(1_000_000);
            Check(view.IsActive(7) && view.Current.FlashesShown == 4,
                "At exactly one second the expired start admits a fresh Danger cue.");
        }

        private static void MaintainsLogicalLifetimeAcrossSettings()
        {
            var full = new UiScreenEffects();
            var reduced = new UiScreenEffects();
            var needsLessMotion = new UiScreenEffects();
            var off = new UiScreenEffects();
            reduced.SetSettings(new UiScreenEffectSettings(UiScreenEffectsMode.Reduced, true, .8f, false), 0);
            needsLessMotion.SetSettings(new UiScreenEffectSettings(UiScreenEffectsMode.Full, true, .8f, true), 0);
            off.SetSettings(new UiScreenEffectSettings(UiScreenEffectsMode.Off, false, 0f, false), 0);
            var views = new[] { full, reduced, needsLessMotion, off };
            var flash = UiScreenEffect.Flash(UiTone.Neutral, .5f);
            foreach (var view in views)
            {
                Check(view.TryAdd(1, flash, 0), "Every viewer setting accepts the same logical cue.");
                view.Advance(0);
                Check(view.IsActive(1), "Off, Reduced and Full expose the same logical flash lease lifetime.");
            }

            Span<UiScreenFlashSample> samples = stackalloc UiScreenFlashSample[3];
            Check(reduced.ReadFlashes(samples) == 1 && Near(samples[0].Strength, .2f) &&
                needsLessMotion.ReadFlashes(samples) == 1 && Near(samples[0].Strength, .2f) &&
                off.ReadFlashes(samples) == 0 && off.Current.FlashesShown == 0,
                "Reduced mode or reduced motion offers a half-strength steady wash and Off paints nothing.");
            foreach (var view in views) view.Advance(199_999);
            Check(reduced.ReadFlashes(samples) == 1 && Near(samples[0].Strength, .2f),
                "The wash remains steady through its 200 ms visual window.");
            foreach (var view in views)
            {
                view.Advance(200_000);
                Check(view.IsActive(1), "Wash removal at 200 ms cannot reveal viewer settings through IsActive.");
            }
            Check(reduced.ReadFlashes(samples) == 0 && needsLessMotion.ReadFlashes(samples) == 0 && full.ReadFlashes(samples) == 1,
                "The wash retires at 200 ms while the full-motion envelope keeps its 300 ms length.");
            foreach (var view in views)
            {
                view.Advance(300_000);
                Check(!view.IsActive(1), "All settings expose the same 300 ms retirement boundary.");
                for (ulong id = 2; id <= 4; id++) view.TryAdd(id, flash, 310_000);
                view.Advance(310_000);
                Check(view.IsActive(2) && view.IsActive(3) && !view.IsActive(4),
                    "The rolling start allowance is independent of the viewer's effects and flashing settings.");
            }

            var restrictions = new UiScreenEffects();
            restrictions.TryAdd(1, UiScreenEffect.Vignette(strength: .5f, pulse: true), 0);
            restrictions.TryAdd(2, UiScreenEffect.Tint(UiTone.Accent, .4f, .8f), 0);
            restrictions.TryAdd(3, UiScreenEffect.Fade(.6f, 0), 0);
            restrictions.TryAdd(4, flash, 0);
            restrictions.Advance(180_000);
            restrictions.SetSettings(new UiScreenEffectSettings(UiScreenEffectsMode.Full, flashing: false, 1f, false), 200_000);
            Check(restrictions.ReadFlashes(samples) == 0 && restrictions.IsActive(4) && restrictions.Current.Tint.Strength > 0f,
                "Flashing Off suppresses active flash paint immediately without retiring its logical lease.");
            restrictions.SetSettings(new UiScreenEffectSettings(UiScreenEffectsMode.Off, true, 1f, false), 210_000);
            Check(restrictions.Current.Vignette.Tone == null && restrictions.Current.Tint.Tone == null &&
                restrictions.Current.Desaturation == 0f && Near(restrictions.Current.FadeOpacity, .6f),
                "Effects Off drops both colour layers and desaturation while retaining the fade.");
            restrictions.SetSettings(UiScreenEffectSettings.Default, 220_000);
            Check(restrictions.ReadFlashes(samples) == 0 && restrictions.IsActive(4),
                "Enabling effects cannot replay a previously suppressed flash.");
        }

        private static void CancelsAndRetiresWithinItsViewer()
        {
            var view = new UiScreenEffects();
            var other = new UiScreenEffects();
            var flash = UiScreenEffect.Flash(UiTone.Danger);
            view.TryAdd(1, flash, 0);
            Check(view.Remove(1, 0) && !view.IsActive(1), "An offered flash can be canceled before it starts.");
            view.Advance(0);
            Check(view.Current.FlashesShown == 0 && view.Current.FlashesDropped == 0,
                "A pending cancellation consumes neither a start nor a drop.");
            view.TryAdd(2, flash, 0);
            view.Advance(0);
            Span<UiScreenFlashSample> samples = stackalloc UiScreenFlashSample[3];
            view.Remove(2, 30_000);
            Check(!view.IsActive(2) && view.ReadFlashes(samples) == 1 && Near(samples[0].Strength, .125f),
                "Releasing a started flash ends the lease and preserves its fixed envelope.");
            view.Reset(40_000);
            Check(view.ReadFlashes(samples) == 0 && !view.NeedsTick && view.LeaseCount == 0,
                "A view reset clears held paint and pending state immediately.");
            view.TryAdd(3, flash, 50_000);
            other.TryAdd(3, flash, 50_000);
            view.Advance(50_000);
            other.Advance(50_000);
            Check(!view.IsActive(3) && view.Current.FlashesDropped == 1 && other.IsActive(3) && other.Current.FlashesDropped == 0,
                "Reset preserves a viewer's rolling danger budget while another viewer has an independent budget.");
        }

        private static void BoundsLiveRecordsAndDoesNoIdleWork()
        {
            var bounded = new UiScreenEffects(maximumLeases: 2);
            Check(!bounded.TryAdd(0, UiScreenEffect.Fade(), 0) && bounded.TryAdd(1, UiScreenEffect.Fade(.5f), 0) &&
                bounded.TryAdd(2, UiScreenEffect.Vignette(), 0) &&
                !bounded.TryAdd(3, UiScreenEffect.Tint(UiTone.Neutral), 0) && bounded.LeaseCount == 2,
                "The exact bounded view table rejects invalid IDs and exhausted admission.");
            Check(bounded.TryAdd(1, UiScreenEffect.Fade(.5f), 0) && !bounded.TryAdd(1, UiScreenEffect.Fade(.6f), 0) &&
                bounded.LeaseCount == 2, "An identical live record is idempotent and a conflicting ID is refused.");

            var view = new UiScreenEffects();
            view.TryAdd(1, UiScreenEffect.Vignette(pulse: true), 0);
            view.TryAdd(2, UiScreenEffect.Tint(UiTone.Primary), 0);
            view.TryAdd(3, UiScreenEffect.Fade(.4f, 240), 0);
            view.TryAdd(4, UiScreenEffect.Flash(UiTone.Warning), 0);
            view.TryAdd(5, UiScreenEffect.Flash(UiTone.Danger), 0);
            view.TryAdd(6, UiScreenEffect.Flash(UiTone.Primary), 0);
            view.Advance(0);
            Span<UiScreenFlashSample> samples = stackalloc UiScreenFlashSample[3];
            for (var index = 1; index <= 10_000; index++)
            {
                view.Advance(index);
                view.ReadFlashes(samples);
            }
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var index = 10_001; index <= 20_000; index++)
            {
                view.Advance(index);
                view.ReadFlashes(samples);
            }
            Check(GC.GetAllocatedBytesForCurrentThread() == before && view.NeedsTick && view.ReadFlashes(samples) == 3 &&
                view.Current.FadeOpacity > 0f, "Three animated flashes, pulse, tint and fade allocate zero bytes across 10,000 frames.");
            view.Reset(510_000);
            view.TryAdd(7, UiScreenEffect.Fade(.4f, 0), 510_000);
            Check(!view.NeedsTick && Near(view.Current.FadeOpacity, .4f), "A settled live fade does not wake the viewer update loop.");
            before = GC.GetAllocatedBytesForCurrentThread();
            var changed = false;
            for (var index = 510_001; index <= 520_000; index++) changed |= view.Advance(index);
            Check(GC.GetAllocatedBytesForCurrentThread() == before && !changed && !view.NeedsTick,
                "A settled viewer schedules no frame changes and allocates zero bytes.");
        }
    }
}
