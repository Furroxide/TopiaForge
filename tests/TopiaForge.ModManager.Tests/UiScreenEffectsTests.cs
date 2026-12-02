using System;
using TopiaForge.Mods;

namespace TopiaForge.ModManager.Tests
{
    internal static partial class UiScreenEffectsTests
    {
        internal static void Run()
        {
            ChecksSafeFactoriesAndCanonicalFields();
            ResolvesFixedHudPalette();
            ChoosesAndRampsLiveLayers();
            SamplesPulseAndViewerStrength();
            HoldsHighestFadeAndItsReleaseDuration();
            LimitsAndSamplesEachFlash();
            MaintainsLogicalLifetimeAcrossSettings();
            CancelsAndRetiresWithinItsViewer();
            BoundsLiveRecordsAndDoesNoIdleWork();
            Console.WriteLine("UiScreenEffectsTests passed: factories, fixed HUD ink, viewer composition, flash limits and lifetimes, privacy and 0 bytes across 10,000 active and idle frames.");
        }

        private static void ChecksSafeFactoriesAndCanonicalFields()
        {
            var vignette = UiScreenEffect.Vignette();
            var tint = UiScreenEffect.Tint(UiTone.Muted);
            var flash = UiScreenEffect.Flash();
            var fade = UiScreenEffect.Fade();
            Check(vignette.Kind == UiScreenEffectKind.Vignette && vignette.Tone == UiTone.Danger && vignette.Strength == .5f &&
                !vignette.Pulse && vignette.DurationMs == 0 && tint.Kind == UiScreenEffectKind.Tint && tint.Tone == UiTone.Muted &&
                tint.Strength == .2f && tint.Desaturation == 0f && flash.Tone == UiTone.Neutral && flash.Strength == .3f &&
                fade.Kind == UiScreenEffectKind.Fade && fade.Strength == 1f && fade.DurationMs == 240,
                "Factory defaults and canonical kinds match the approved signatures.");
            foreach (var effect in new[] { vignette, tint, flash, fade,
                UiScreenEffect.Vignette(UiTone.Accent, 1f, true), UiScreenEffect.Fade(0f, 2_000) })
                Check(UiScreenEffect.TryCreate(effect.Kind, effect.Tone, effect.Strength, effect.Desaturation,
                    effect.Pulse, effect.DurationMs, out var canonical) && canonical.DurationMs == effect.DurationMs,
                    "Canonical record fields round-trip the safe immutable requests.");
            Reject(() => UiScreenEffect.Vignette(strength: 1.001f));
            Reject(() => UiScreenEffect.Vignette((UiTone)(-1)));
            Reject(() => UiScreenEffect.Tint(UiTone.Success, .5001f));
            Reject(() => UiScreenEffect.Tint(UiTone.Success, desaturation: 1.01f));
            Reject(() => UiScreenEffect.Tint(UiTone.Success, desaturation: float.NaN));
            Reject(() => UiScreenEffect.Flash(strength: .51f));
            Reject(() => UiScreenEffect.Flash(strength: float.PositiveInfinity));
            Reject(() => UiScreenEffect.Fade(-.001f));
            Reject(() => UiScreenEffect.Fade(durationMs: 2_001));
            Reject(() => UiScreenEffect.Fade(durationMs: -1));
            Check(!UiScreenEffect.TryCreate((UiScreenEffectKind)4, UiTone.Neutral, 0f, 0f, false, 0, out _) &&
                !UiScreenEffect.TryCreate(UiScreenEffectKind.Flash, UiTone.Neutral, .3f, 0f, false, 1, out _) &&
                !UiScreenEffect.TryCreate(UiScreenEffectKind.Tint, UiTone.Neutral, .3f, 0f, true, 0, out _) &&
                !UiScreenEffect.TryCreate(UiScreenEffectKind.Fade, UiTone.Danger, .3f, 0f, false, 0, out _),
                "Undefined and noncanonical fields are refused before constructing a view record.");
            IViewControls existingProvider = new ExistingView();
            Check(existingProvider.Effect(flash).ErrorCode == ModErrorCode.Unavailable,
                "An existing third-party provider inherits the unavailable default effect method.");
        }

        private static void ResolvesFixedHudPalette()
        {
            var hud = UiThemePackParser.Default.SelectScheme(hud: true, highContrast: false);
            Check(UiScreenEffectPalette.FadeColor.SameAs(UiScreenEffectColor.From(new UiThemeColor(0x10, 0x14, 0x1b))) &&
                UiScreenEffectPalette.For(UiTone.Neutral, flash: false).SameAs(UiScreenEffectPalette.FadeColor) &&
                UiScreenEffectPalette.For(UiTone.Neutral, flash: true).SameAs(new UiScreenEffectColor(1f, 1f, 1f)),
                "Neutral uses the fixed HUD surface for layers and white for flashes.");
            Check(UiScreenEffectPalette.For(UiTone.Muted, flash: false).SameAs(UiScreenEffectColor.From(hud.GetPair(UiPaintRole.Raised).Fill)) &&
                UiScreenEffectPalette.For(UiTone.Muted, flash: true).SameAs(UiScreenEffectColor.From(hud.Muted)),
                "Muted uses HUD raised fill for layers and the HUD muted text colour for flashes.");
            foreach (var pair in new[]
            {
                (UiTone.Primary, UiPaintRole.Primary), (UiTone.Accent, UiPaintRole.Accent), (UiTone.Success, UiPaintRole.Success),
                (UiTone.Warning, UiPaintRole.Warning), (UiTone.Danger, UiPaintRole.Danger),
            })
            {
                var color = UiScreenEffectColor.From(hud.GetPair(pair.Item2).Fill);
                Check(UiScreenEffectPalette.For(pair.Item1, flash: false).SameAs(color) &&
                    UiScreenEffectPalette.For(pair.Item1, flash: true).SameAs(color),
                    "The five semantic colours come from their fixed HUD fills.");
            }
        }

        private static void ChoosesAndRampsLiveLayers()
        {
            var view = new UiScreenEffects();
            view.TryAdd(1, UiScreenEffect.Vignette(UiTone.Danger, .7f), 0);
            view.TryAdd(2, UiScreenEffect.Vignette(UiTone.Success, .3f), 0);
            view.TryAdd(3, UiScreenEffect.Tint(UiTone.Success, .4f, .9f), 0);
            view.TryAdd(4, UiScreenEffect.Tint(UiTone.Warning, .2f, .2f), 0);
            Check(view.Current.Vignette.Strength == 0f && view.Current.Tint.Strength == 0f &&
                view.Current.Desaturation == 0f && view.NeedsTick, "A first effect starts from the existing transparent layer.");
            view.Advance(80_000);
            Check(Near(view.Current.Vignette.Strength, .35f) && view.Current.Vignette.Tone == UiTone.Danger &&
                Near(view.Current.Tint.Strength, .1f) && view.Current.Tint.Tone == UiTone.Warning &&
                Near(view.Current.Desaturation, .45f), "Layers ramp over 160 ms with strongest vignette, latest tint and maximum desaturation.");
            view.Advance(160_000);
            var former = view.Current.Vignette.Color;
            view.TryAdd(5, UiScreenEffect.Vignette(UiTone.Accent, .7f), 160_000);
            Check(view.Current.Vignette.Tone == UiTone.Accent && view.Current.Vignette.Color.SameAs(former),
                "The newest equal vignette wins without an instant colour jump.");
            view.Advance(240_000);
            var next = UiScreenEffectPalette.For(UiTone.Accent, flash: false);
            Check(view.Current.Vignette.Color.SameAs(UiScreenEffectColor.Blend(former, next, .5f)),
                "Vignette colour transitions sample the actual previous paint.");
            view.Advance(320_000);
            Check(view.Current.Vignette.Color.SameAs(next) && !view.NeedsTick, "Settled static layers stop requesting frames.");
            view.Remove(5, 320_000);
            view.Remove(4, 320_000);
            view.Advance(480_000);
            Check(view.Current.Vignette.Tone == UiTone.Danger && view.Current.Tint.Tone == UiTone.Success &&
                Near(view.Current.Tint.Strength, .4f) && Near(view.Current.Desaturation, .9f),
                "Releasing winners recomputes the remaining strongest vignette and latest tint.");
        }

        private static void SamplesPulseAndViewerStrength()
        {
            var view = new UiScreenEffects();
            view.TryAdd(1, UiScreenEffect.Vignette(UiTone.Danger, .5f, pulse: true), 0);
            view.Advance(500_000);
            Check(view.Current.Vignette.Pulse && Near(view.Current.Vignette.Strength, .65f), "A 0.5 Hz pulse peaks at +0.15 strength.");
            view.Advance(1_500_000);
            Check(Near(view.Current.Vignette.Strength, .35f), "The same pulse trough is -0.15 strength after 1.5 seconds.");
            view.Advance(2_500_000);
            Check(Near(view.Current.Vignette.Strength, .65f), "The vignette pulse period is two seconds.");
            view.TryAdd(2, UiScreenEffect.Tint(UiTone.Accent, .4f, .8f), 2_500_000);
            view.SetSettings(new UiScreenEffectSettings(UiScreenEffectsMode.Reduced, true, .5f, false), 2_500_000);
            view.Advance(2_660_000);
            Check(!view.Current.Vignette.Pulse && Near(view.Current.Vignette.Strength, .125f) &&
                Near(view.Current.Tint.Strength, .1f) && Near(view.Current.Desaturation, .2f),
                "Reduced mode stops pulses and halves all layer gains before viewer strength.");
            view.SetSettings(new UiScreenEffectSettings(UiScreenEffectsMode.Full, true, .8f, true), 2_660_000);
            Check(!view.Current.Vignette.Pulse && Near(view.Current.Vignette.Strength, .4f) &&
                Near(view.Current.Tint.Strength, .32f) && !view.NeedsTick,
                "Reduced motion settles the tint and vignette immediately and steadily.");
        }

        private static void HoldsHighestFadeAndItsReleaseDuration()
        {
            var view = new UiScreenEffects();
            view.TryAdd(1, UiScreenEffect.Fade(.4f, 100), 0);
            view.Advance(50_000);
            Check(Near(view.Current.FadeOpacity, .2f), "A fade uses its own authored entrance duration.");
            view.TryAdd(2, UiScreenEffect.Fade(.8f, 400), 100_000);
            view.Advance(300_000);
            Check(Near(view.Current.FadeOpacity, .6f), "The higher opacity takes over from the actual painted fade.");
            view.TryAdd(3, UiScreenEffect.Fade(.65f, 0), 350_000);
            view.Remove(3, 360_000);
            Check(Near(view.Current.FadeOpacity, .66f), "A non-winning fade does not restart a running winner.");
            view.Advance(500_000);
            view.Remove(2, 500_000);
            view.Advance(700_000);
            Check(Near(view.Current.FadeOpacity, .6f), "A removed winning fade returns over its own 400 ms duration.");
            view.Advance(900_000);
            view.SetSettings(new UiScreenEffectSettings(UiScreenEffectsMode.Off, false, 0f, false), 900_000);
            Check(Near(view.Current.FadeOpacity, .4f), "Effects Off and zero strength preserve a held gameplay fade.");
            view.Remove(1, 900_000);
            view.Advance(950_000);
            Check(Near(view.Current.FadeOpacity, .2f), "The last fade releases over its own duration.");
            view.SetSettings(new UiScreenEffectSettings(UiScreenEffectsMode.Off, false, 0f, true), 950_000);
            Check(view.Current.FadeOpacity == 0f && !view.NeedsTick, "Reduced motion resolves an already-running fade immediately.");
        }

        private static void Reject(Action factory)
        {
            try { factory(); }
            catch (ArgumentOutOfRangeException) { return; }
            throw new InvalidOperationException("An out-of-range effect factory argument must throw.");
        }

        private static bool Near(float left, float right) => MathF.Abs(left - right) < .00001f;

        private static void Check(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }

        private sealed class ExistingView : IViewControls
        {
            public OperationResult<IViewLease> Environment(string preset) => throw new NotSupportedException();
            public OperationResult<IViewLease> Fog(VisionFog fog) => throw new NotSupportedException();
            public OperationResult<IViewLease> Hide(IEntity entity) => throw new NotSupportedException();
        }
    }
}
