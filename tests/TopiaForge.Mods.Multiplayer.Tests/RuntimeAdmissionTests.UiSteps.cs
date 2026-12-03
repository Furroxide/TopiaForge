using TopiaForge.ModManager;
using TopiaForge.Mods.Internal;
using TopiaForge.TestSupport;
using static TopiaForge.Mods.Multiplayer.Tests.TransportAssert;

namespace TopiaForge.Mods.Multiplayer.Tests;

internal static partial class RuntimeAdmissionTests
{
    internal static void RunStepsWire()
    {
        UnityMainThreadGuard.CaptureCurrentThread();
        using var rig = new ControlRig(231, Sandbox);
        using var host = new UiDeliveryEndpoint(rig.Host, () => rig.Network.Now, author: true);
        var controlsPeer = rig.AddPeer("Controls receiver", Sandbox);
        using var controls = new UiDeliveryEndpoint(controlsPeer, () => rig.Network.Now, author: false);
        OfferUiContract(controlsPeer, InternalUiPresentationContract.ControlsVersion);
        var stepsPeer = rig.AddPeer("Steps receiver", Sandbox);
        using var guest = new UiDeliveryEndpoint(stepsPeer, () => rig.Network.Now, author: false);
        guest.Ui.RecordControlsAtBoundary = true;
        rig.StartHosting(new InternalHostSettings("Retained steps", 5));
        rig.JoinAndWait(controlsPeer);
        rig.JoinAndWait(stepsPeer);
        var old = OverlayTarget(rig, host, controlsPeer);
        var target = OverlayTarget(rig, host, stepsPeer);

        var initial = new UiText("Initial progress", UiTextStyle.Label);
        using var oldWindow = (RemoteUiSurface)old.Ui.CreateSurface(new UiSurfaceRequest("old", "Old window", "", content: initial)).Value!;
        using var shared = (MirroredHudPresenter)host.Shared(new UiSurfaceRequest("shared", "Shared steps", "", UiSurfaceKind.Hud,
            660, 420, initial)).Value!;
        That(rig.Run(() => controls.Ui.Surfaces.ContainsKey("Old window") && guest.Ui.Surfaces.ContainsKey("Shared steps")),
            "Both guests admit the existing composition on their authenticated routes. " +
            $"v3 boundary refused {controls.Ui.LastCreateFailure}, v4 boundary refused {guest.Ui.LastCreateFailure}.");

        var timer = UiCountdown.WithFormat(host.Ui.ClockTime + 125d, "Signal", UiCountdownFormat.MinutesSeconds,
            new UiThresholds(10, 5), UiTone.Primary, "signal");
        var steps = new UiSteps(new[] { new UiStep("Ready", UiStepStatus.Done),
            new UiStep("Contact", UiStepStatus.Active, "Wait for relay", timer) }, id: "uplink");
        var plain = UiCountdown.WithFormat(host.Ui.ClockTime + 180d, "Ordinary", UiCountdownFormat.MinutesSeconds,
            new UiThresholds(10, 5), id: "ordinary");
        var composition = new UiColumn(new UiCard(steps), plain);
        var request = new UiSurfaceRequest("target", "Targeted steps", "", content: composition);
        var revision = oldWindow.Revision;
        var oldPublication = shared.Encoded;
        var denied = old.Ui.CreateSurface(request);
        var deniedUpdate = oldWindow.SetContent(composition);
        var deniedShared = shared.SetContent(composition);
        That(IsIdentityRefusal(denied.ErrorCode, denied.ErrorMessage) &&
            IsIdentityRefusal(deniedUpdate.ErrorCode, deniedUpdate.ErrorMessage) &&
            IsIdentityRefusal(deniedShared.ErrorCode, deniedShared.ErrorMessage) &&
            ReferenceEquals(oldWindow.Content, initial) && oldWindow.Revision == revision &&
            ReferenceEquals(shared.Content, initial) && ReferenceEquals(oldPublication?.Bytes, shared.Encoded?.Bytes) &&
            timer.ClockEpoch == null && plain.ClockEpoch == null,
            "A v3 addressed guest or mixed shared cohort refuses the upgrade atomically and leaves authored clocks untouched.");

        var opened = target.Ui.CreateSurface(request);
        That(opened.Succeeded, "The v4 author can send steps to the admitted recipient. " + opened.ErrorMessage);
        using var window = (RemoteUiSurface)opened.Value!;
        That(window.Token == oldWindow.Token + 1 && rig.Run(() => guest.Ui.Surfaces.ContainsKey("Targeted steps")) &&
            !controls.Ui.Surfaces.ContainsKey("Targeted steps"),
            "Only the intended v4 guest receives the steps and earlier refusals spend no surface token.");
        var current = guest.Ui.Surfaces["Targeted steps"];
        That(current.Theme.Envelope?.OwnerPackageId == Sandbox.Id &&
            current.Theme.Package?.Sha256 == stepsPeer.Control.UiPresentationPackageDigest(Sandbox.Id) &&
            current.ReceivedContent is UiColumn { Children.Count: 2 } delivered &&
            LiveSteps(delivered, timer, guest.Players.UiClockEpoch) && delivered.Children[1] is UiCountdown ordinary &&
            ordinary.EndsAt == plain.EndsAt && !ordinary.IsPermanentlyExpired &&
            timer.ClockEpoch == host.Players.UiClockEpoch, "The attested guest initially receives all live deadlines with their original fields.");

        var settled = AllocationProbe.Measure("settled addressed steps", () =>
        {
            if (!window.SetContent(composition).Succeeded) throw new InvalidOperationException("Repeated Steps update failed.");
        }, frames: 4096, warmups: 128);
        That(settled == 0 && window.Revision == 1, "An unchanged addressed Steps update allocates 0 B and keeps its revision.");

        controlsPeer.Control.Leave();
        That(rig.Run(() => (host.Players.Channel?.GetGeneration(old.Id) ?? 0) == 0),
            "The previous-version recipient leaves its authenticated route.");
        That(shared.SetContent(composition).Succeeded &&
            rig.Run(() => guest.Ui.Surfaces["Shared steps"].ReceivedContent is UiColumn sharedLive &&
                LiveSteps(sharedLive, timer, guest.Players.UiClockEpoch)),
            "The shared surface upgrades to the same live typed Steps when every receiving guest supports it.");

        var firstEpoch = timer.ClockEpoch;
        var identity = timer.ClockIdentity;
        ReplaceAndCheck(firstEpoch);
        ReplaceAndCheck(guest.Players.UiClockEpoch);
        That(ReferenceEquals(timer.ClockIdentity, identity) && timer.ClockEpoch == firstEpoch && timer.EndsAt > 100d &&
            window.SetContent(composition).Succeeded && shared.SetContent(composition).Succeeded,
            "Both retained reapplications keep the original old-epoch author identity.");
        var targetedRevision = window.Revision;
        var retainedBytes = shared.Encoded?.Bytes;
        var freshTimer = new UiCountdown(host.Ui.ClockTime + 15d, "Fresh");
        var invalid = new UiColumn(new UiSteps(new[] { new UiStep("Earlier", countdown: freshTimer),
            new UiStep("Ended", countdown: timer) }));
        That(window.SetContent(invalid).ErrorCode == ModErrorCode.InvalidArgument &&
            shared.SetContent(invalid).ErrorCode == ModErrorCode.InvalidArgument &&
            freshTimer.ClockEpoch == null && window.Revision == targetedRevision &&
            ReferenceEquals(shared.Encoded?.Bytes, retainedBytes) && ReferenceEquals(window.Content, composition),
            "Fresh replacement with one ended deadline fails atomically before another timer binds or any publication changes.");
        Console.WriteLine("K3 Steps provider passed v3 refusal, attested v4 targeted/shared delivery, two real epoch replacements and 4,096 settled updates at 0 B.");

        void ReplaceAndCheck(string? previousEpoch)
        {
            That(rig.Host.Control.ReplaceSession().Succeeded, "The live provider replaces the session and opens a new epoch.");
            That(rig.Run(() => guest.Players.UiClockEpoch != previousEpoch &&
                ExpiredOnRoute("Targeted steps") && ExpiredOnRoute("Shared steps")),
                "Both authenticated routes receive permanently expired typed Steps with the zero cue at the new epoch.");
            That(shared.Encoded?.ClockEpoch == guest.Players.UiClockEpoch,
                "The refreshed shared payload keeps its epoch for the next replacement.");
        }

        bool ExpiredOnRoute(string title)
        {
            if (!guest.Ui.Surfaces.TryGetValue(title, out var surface) || surface.Theme.Envelope?.OwnerPackageId != Sandbox.Id ||
                surface.ReceivedContent is not UiColumn { Children.Count: 2 } received ||
                received.Children[0] is not UiCard { Child: UiSteps { Steps.Count: 2 } retained } ||
                received.Children[1] is not UiText { Text: "Ordinary 0:00", Tone: UiTone.Neutral }) return false;
            return retained.Steps[1] is
            {
                Label: "Contact", Status: UiStepStatus.Active, Detail: "Wait for relay",
                Countdown:
                {
                    IsPermanentlyExpired: true, EndsAt: 0d, Label: "Signal", Format: UiCountdownFormat.MinutesSeconds,
                    Tone: UiTone.Primary, Thresholds: { Warning: 10, Critical: 5 }
                } countdown
            } &&
                countdown.ClockEpoch == guest.Players.UiClockEpoch &&
                UiCountdownFormatting.Digits(countdown.RemainingSeconds(0d), countdown.Format) == "0:00" &&
                UiStatusPresentation.For(countdown, UiStepPresentation.Remaining(countdown, 0d, guest.Players.UiClockEpoch))
                    is { Tone: UiTone.Danger, Glyph: UiGlyph.Cross };
        }
    }

    private static bool LiveSteps(UiColumn root, UiCountdown authored, string epoch) =>
        root.Children[0] is UiCard { Child: UiSteps { Id: "uplink", Steps.Count: 2 } steps } &&
        steps.Steps[0] is { Label: "Ready", Status: UiStepStatus.Done, Countdown: null } &&
        steps.Steps[1] is
        {
            Label: "Contact", Status: UiStepStatus.Active, Detail: "Wait for relay",
            Countdown:
            {
                Id: "signal", Label: "Signal", Tone: UiTone.Primary, Format: UiCountdownFormat.MinutesSeconds,
                Thresholds: { Warning: 10, Critical: 5 }, IsPermanentlyExpired: false
            } deadline
        } &&
        deadline.EndsAt == authored.EndsAt && deadline.ClockEpoch == epoch;
}
