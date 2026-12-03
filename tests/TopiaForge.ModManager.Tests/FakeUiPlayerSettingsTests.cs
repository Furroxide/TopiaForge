using System;
using TopiaForge.Mods.Testing;

namespace TopiaForge.ModManager.Tests
{
    internal static class FakeUiPlayerSettingsTests
    {
        internal static void Run()
        {
            using var firstScope = new FakeModLifetime();
            using var secondScope = new FakeModLifetime();
            var first = new FakeUiService(firstScope);
            var second = new FakeUiService(secondScope);
            var defaults = first.PlayerSettings;
            Check(defaults is
            {
                UiVolume: 1f, Feedback: 1f, Notification: 1f, Alert: 1f, SoundCaptions: false,
                ScreenEffects: FakeScreenEffectsMode.Full, Flashing: true, EffectStrength: 1f, ReducedMotion: false
            },
                "Fake UI settings defaults differ from the viewer's default profile.");
            var configured = new FakeUiPlayerSettings(.8f, .7f, .6f, .5f, true, FakeScreenEffectsMode.Reduced, false, .25f, true);
            first.PlayerSettings = configured;
            Check(ReferenceEquals(configured, first.PlayerSettings) && ReferenceEquals(defaults, second.PlayerSettings) &&
                configured is
                {
                    UiVolume: .8f, Feedback: .7f, Notification: .6f, Alert: .5f, SoundCaptions: true,
                    ScreenEffects: FakeScreenEffectsMode.Reduced, Flashing: false, EffectStrength: .25f, ReducedMotion: true
                },
                "Changing one simulated viewer must preserve every setting and leave other viewers untouched.");
            Range(() => new FakeUiPlayerSettings(uiVolume: -1));
            Range(() => new FakeUiPlayerSettings(feedback: float.NaN));
            Range(() => new FakeUiPlayerSettings(notification: float.PositiveInfinity));
            Range(() => new FakeUiPlayerSettings(alert: 1.01f));
            Range(() => new FakeUiPlayerSettings(effectStrength: 1.01f));
            Range(() => new FakeUiPlayerSettings(screenEffects: (FakeScreenEffectsMode)99));
            try { first.PlayerSettings = null!; }
            catch (ArgumentNullException)
            {
                Check(ReferenceEquals(configured, first.PlayerSettings), "An invalid setting replacement changes nothing.");
                return;
            }
            throw new InvalidOperationException("A null fake settings snapshot must be refused.");
        }

        private static void Range(Action create)
        {
            try { create(); }
            catch (ArgumentOutOfRangeException) { return; }
            throw new InvalidOperationException("An invalid fake setting must be refused.");
        }

        private static void Check(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
