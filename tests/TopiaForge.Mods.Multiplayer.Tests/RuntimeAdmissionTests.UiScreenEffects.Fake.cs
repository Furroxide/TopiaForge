using System.Reflection;
using TopiaForge.Mods.Testing;
using TopiaForge.TestSupport;
using static TopiaForge.Mods.Multiplayer.Tests.TransportAssert;

namespace TopiaForge.Mods.Multiplayer.Tests;

internal static partial class RuntimeAdmissionTests
{
    private static void FakeScreenEffectsUseTheSameViewerRules()
    {
        using var players = new FakePlayerDirectory();
        var view = players.WorldView;
        var here = players.Local!;
        var there = players.Add(new ParticipantId("guest"), "Guest");
        var other = players.Add(new ParticipantId("other"), "Other");
        var guestUi = players.State(there.Id).Ui;
        var heroUi = players.State(here.Id).Ui;
        var otherUi = players.State(other.Id).Ui;
        guestUi.PlayerSettings = new FakeUiPlayerSettings(screenEffects: FakeScreenEffectsMode.Off,
            flashing: false, effectStrength: 0, reducedMotion: true);
        heroUi.PlayerSettings = otherUi.PlayerSettings = new FakeUiPlayerSettings(reducedMotion: true);
        var fade = UiScreenEffect.Fade(.75f, 240);
        var tint = UiScreenEffect.Tint(UiTone.Primary, .4f, .6f);
        var flash = UiScreenEffect.Flash(UiTone.Danger);
        using var heldFade = NeedEffectLease(there.View.Effect(fade));
        using var heldTint = NeedEffectLease(there.View.Effect(tint));
        using var shared = NeedEffectLease(view.Effect(UiScreenEffect.Vignette(UiTone.Warning, .8f, true)));
        That(view.GetEffects(there.Id).FadeOpacity == .75f && view.GetEffects(there.Id).TintStrength == 0f &&
            view.GetEffects(here.Id).VignetteStrength == .8f && view.GetEffects(here.Id).FadeOpacity == 0f &&
            view.GetEffects(other.Id).TintStrength == 0f, "Viewer-owned Off keeps the addressed fade and hides only the addressed viewer's tone layers.");
        guestUi.PlayerSettings = new FakeUiPlayerSettings(screenEffects: FakeScreenEffectsMode.Reduced,
            effectStrength: .5f, reducedMotion: true);
        That(heldTint.IsActive && view.GetEffects(there.Id) is
            { FadeOpacity: .75f, TintStrength: .1f, VignetteStrength: .2f, VignettePulse: false },
            "The fake resamples its private preferences while the authoritative leases stay identical.");

        using var cancelled = NeedEffectLease(there.View.Effect(flash));
        cancelled.Dispose();
        guestUi.AdvanceMotion(0);
        That(view.GetEffects(there.Id).FlashesShown == 0, "Cancelling a fake flash before the first tick prevents its start.");
        using var first = NeedEffectLease(there.View.Effect(flash));
        using var refusedByViewerCap = NeedEffectLease(there.View.Effect(flash));
        guestUi.AdvanceMotion(1);
        That(first.IsActive && refusedByViewerCap.IsActive &&
            view.GetEffects(there.Id) is { FlashesShown: 1, FlashesDropped: 1 } && view.GetEffects(other.Id).FlashesShown == 0,
            "The shared viewer limiter counts one Danger start and keeps authority result settings-independent.");
        guestUi.AdvanceMotion(299);
        That(!first.IsActive && !refusedByViewerCap.IsActive, "Fake motion time retires every logical flash lease at 300 ms.");

        var fakeVersion = typeof(FakePlayerState).GetProperty("UiContractVersion", BindingFlags.Instance | BindingFlags.NonPublic)!;
        fakeVersion.SetValue(players.State(other.Id), UiWireCodec.IdentityContractVersion);
        var mixed = new[] { here, there, other }.View().Effect(UiScreenEffect.Fade(1, 0));
        That(mixed.ErrorCode == ModErrorCode.Unavailable && view.GetEffects(here.Id).FadeOpacity == 0f &&
            view.GetEffects(there.Id).FadeOpacity == .75f, "The fake enforces the same mixed v4/v5 preflight.");
        That(AllocationProbe.Measure("settled fake screen effect lease reads", () => _ = heldTint.IsActive,
            frames: 4096, warmups: 128) == 0, "Steady lease reads allocate zero bytes independently of capture snapshots.");
        That(AllocationProbe.Measure("settled fake screen effect frame", () => guestUi.AdvanceMotion(0),
            frames: 4096, warmups: 128) == 0, "The fake's settled frame also allocates zero bytes.");

        var stale = there.View;
        players.ReplaceGeneration();
        That(!heldFade.IsActive && !heldTint.IsActive && stale.Effect(tint).ErrorCode == ModErrorCode.NotFound &&
            view.GetEffects(there.Id).FlashesShown == 1 && view.GetEffects(there.Id).VignetteStrength == .2f,
            "Replacement retires targeted leases and stale handles while preserving the existing viewer's flash history.");
        That(players.Remove(there.Id), "The original guest leaves.");
        var replacement = players.Add(there.Id, "Replacement");
        That(view.GetEffects(replacement.Id) is { FadeOpacity: 0f, FlashesShown: 0, FlashesDropped: 0 } &&
            view.GetEffects(replacement.Id).VignetteTone == UiTone.Warning && stale.Effect(flash).ErrorCode == ModErrorCode.NotFound,
            "A newly joined viewer gets persistent shared state and fresh diagnostics, without old private effects.");
        using var newViewerFlash = NeedEffectLease(replacement.View.Effect(flash));
        var replacementUi = players.State(replacement.Id).Ui;
        replacementUi.AdvanceMotion(300);
        That(!newViewerFlash.IsActive && view.GetEffects(replacement.Id).FlashesShown == 1,
            "A newly joined viewer's local clock starts and retires its first lease on time.");
        players.IsAuthoritative = false;
        That(replacement.View.Effect(flash).ErrorCode == ModErrorCode.NotAuthoritative,
            "The fake's player-view route rejects consumer participant authority.");
    }
}
