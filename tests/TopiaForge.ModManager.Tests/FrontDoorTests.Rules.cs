using System;
using System.Linq;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods;

namespace TopiaForge.ModManager.Tests
{
    /// <summary>
    /// The coordinator's frame-by-frame rules, as behaviour: when Cancel stops a session or clears the startup game, when a
    /// startup game is pending, when the curtain shows, and when the one-time notice must close.
    /// </summary>
    internal static partial class FrontDoorTests
    {
        private static readonly WorldSessionPhase[] StartingPhases =
            { WorldSessionPhase.Preparing, WorldSessionPhase.LoadingWorld, WorldSessionPhase.StartingMode };

        private static void CancelStopsAStartingSessionThroughItsHandle()
        {
            foreach (var phase in StartingPhases)
            {
                foreach (var pending in new[] { false, true })
                {
                    That(FrontDoorRules.Cancel(phase, hasSession: true, startupPending: pending) == CurtainCancelAction.StopSession,
                        "Cancel while " + phase + " stops the session through its own handle, which a start cannot refuse");
                }

                That(FrontDoorRules.Cancel(phase, hasSession: false, startupPending: true) == CurtainCancelAction.Nothing,
                    "a start without a session handle has nothing to stop yet");
            }

            That(FrontDoorRules.Cancel(WorldSessionPhase.Idle, hasSession: false, startupPending: true) == CurtainCancelAction.ClearStartup,
                "a startup game that has not left Idle is cleared");
            foreach (var phase in new[] { WorldSessionPhase.Idle, WorldSessionPhase.Running, WorldSessionPhase.Stopping })
            {
                That(FrontDoorRules.Cancel(phase, hasSession: phase != WorldSessionPhase.Idle, startupPending: false) == CurtainCancelAction.Nothing,
                    "with nothing starting while " + phase + ", Cancel has nothing to do");
            }

            That(FrontDoorRules.Cancel(WorldSessionPhase.Running, hasSession: true, startupPending: true) == CurtainCancelAction.Nothing,
                "a running game is not cancelled from the curtain");
        }

        private static void StartupPendingNeedsAGameAndAnArmedOrRunningDispatch()
        {
            foreach (var armed in new[] { false, true })
                foreach (var dispatching in new[] { false, true })
                    foreach (var startsAGame in new[] { false, true })
                    {
                        That(FrontDoorRules.StartupPending(armed, dispatching, startsAGame) == ((armed || dispatching) && startsAGame),
                            "pending with armed " + armed + ", dispatching " + dispatching + ", a game " + startsAGame);
                    }

            That(FrontDoorRules.StartupPending(armed: false, dispatching: true, startsAGame: true),
                "a game stays pending after its first menu frame, while its dispatch runs");
            That(!FrontDoorRules.StartupPending(armed: true, dispatching: true, startsAGame: false),
                "a main-menu command is never a pending game");
        }

        private static void CurtainShowsForStartsAndNeverWhileWaiting()
        {
            That(FrontDoorRules.CurtainShows(shownBefore: false, waiting: false, starting: false, atMenu: true, startupPending: true),
                "a startup game shows the curtain from the first frame");
            That(FrontDoorRules.CurtainShows(shownBefore: false, waiting: false, starting: true, atMenu: true, startupPending: false),
                "a start from the menu shows it");
            That(!FrontDoorRules.CurtainShows(shownBefore: false, waiting: false, starting: true, atMenu: false, startupPending: false),
                "a start that began in a world has its own presentation");
            That(FrontDoorRules.CurtainShows(shownBefore: true, waiting: false, starting: true, atMenu: false, startupPending: false),
                "a curtain already up stays up once the world's scene replaces the menu");
            That(!FrontDoorRules.CurtainShows(shownBefore: true, waiting: false, starting: false, atMenu: true, startupPending: false),
                "it goes when the start ends");
            That(!FrontDoorRules.CurtainShows(shownBefore: true, waiting: true, starting: true, atMenu: true, startupPending: true),
                "it never shows while following someone else's session");
        }

        private static void AStartThatEndsShortOfRunningFindsItsWayBack()
        {
            var phases = Enum.GetValues(typeof(WorldSessionPhase)).Cast<WorldSessionPhase>().ToArray();
            foreach (var phase in phases)
                foreach (var shownBefore in new[] { false, true })
                    foreach (var showsNow in new[] { false, true })
                    {
                        That(FrontDoorRules.EndedShortOfRunning(shownBefore, showsNow, phase)
                                == (shownBefore && !showsNow && phase != WorldSessionPhase.Running),
                            "ended short of running: before " + shownBefore + ", now " + showsNow + ", " + phase);
                    }

            foreach (var phase in phases)
                foreach (var ended in new[] { false, true })
                    foreach (var waiting in new[] { false, true })
                        foreach (var atMenu in new[] { false, true })
                            foreach (var requested in new[] { false, true })
                            {
                                var expected = !ended || waiting || phase == WorldSessionPhase.Running ? EndedStartAction.Nothing
                                    : phase != WorldSessionPhase.Idle ? EndedStartAction.Wait
                                    : atMenu ? EndedStartAction.Nothing
                                    : requested ? EndedStartAction.Wait
                                    : EndedStartAction.ReturnToMenu;
                                That(FrontDoorRules.AfterCoveredStart(ended, waiting, phase, atMenu, requested) == expected,
                                    "after a covered start: ended " + ended + ", waiting " + waiting + ", " + phase + ", at the menu " + atMenu
                                    + ", return asked " + requested);
                            }

            That(FrontDoorRules.AfterCoveredStart(ended: true, waiting: false, WorldSessionPhase.Idle, atMenu: false, returnRequested: false)
                    == EndedStartAction.ReturnToMenu,
                "a start cancelled or failed after the world's scene replaced the menu goes back to the menu");
            That(FrontDoorRules.AfterCoveredStart(ended: true, waiting: false, WorldSessionPhase.Stopping, atMenu: false, returnRequested: false)
                    == EndedStartAction.Wait,
                "while its session still cleans up, the curtain waits");
            That(FrontDoorRules.AfterCoveredStart(ended: true, waiting: false, WorldSessionPhase.Idle, atMenu: false, returnRequested: true)
                    == EndedStartAction.Wait,
                "the way back is asked for once, then waited for");
            That(FrontDoorRules.AfterCoveredStart(ended: true, waiting: false, WorldSessionPhase.Idle, atMenu: true, returnRequested: true)
                    == EndedStartAction.Nothing,
                "once the menu is back, the story ends");
            foreach (var cleaning in new[] { WorldSessionPhase.Stopping, WorldSessionPhase.Preparing, WorldSessionPhase.LoadingWorld })
            {
                That(FrontDoorRules.AfterCoveredStart(ended: true, waiting: false, cleaning, atMenu: true, returnRequested: false)
                        == EndedStartAction.Wait,
                    "while the session is " + cleaning + ", the menu being up proves nothing: a world load under way can still activate");
            }
        }

        private static void TheReturningCurtainSaysWhereThePlayerIs()
        {
            foreach (var cancelled in new[] { false, true })
            {
                var stopping = FrontDoorText.ReturningLine(cancelled, atMenu: true);
                That(!stopping.Contains("main menu", StringComparison.Ordinal) && stopping.EndsWith("Stopping it…", StringComparison.Ordinal),
                    "at the menu the line says the game stops, never that it returns to where the player already is: " + stopping);
                That(FrontDoorText.ReturningLine(cancelled, atMenu: false).Contains("Returning to the main menu", StringComparison.Ordinal),
                    "outside the menu it says the way back");
            }

            That(FrontDoorText.ReturningLine(cancelled: true, atMenu: true) == "Cancelled. Stopping it…"
                    && FrontDoorText.ReturningLine(cancelled: false, atMenu: true) == "It didn't start. Stopping it…",
                "plain words, in keeping with the curtain's other lines");
            That(FrontDoorText.ReturningEyebrow(atMenu: true) == "STOPPING" && FrontDoorText.ReturningEyebrow(atMenu: false) == "BACK TO THE MAIN MENU",
                "the eyebrow follows where the player is");
        }

        private static void TheCurtainNeverWaitsForever()
        {
            That(FrontDoorRules.WaitLimitSeconds == 30d, "the curtain waits about thirty seconds of real time");
            That(!FrontDoorRules.WaitedTooLong(since: 100d, now: 100d), "a wait that has just begun has not run out");
            That(!FrontDoorRules.WaitedTooLong(since: 100d, now: 129.9d), "nor has one just short of the limit");
            That(FrontDoorRules.WaitedTooLong(since: 100d, now: 130d), "at the limit, the curtain gives up");
            That(FrontDoorRules.WaitedTooLong(since: 0d, now: 3600d), "and long after it");
        }

        private static void OnlyAFailureThePlayerDidNotCauseShowsOnItsCard()
        {
            foreach (var failed in new[] { false, true })
                foreach (var cancelled in new[] { false, true })
                {
                    That(FrontDoorRules.CardShowsFailure(failed, cancelled) == (failed && !cancelled),
                        "card shows a failure: failed " + failed + ", cancelled by the player " + cancelled);
                }
        }

        private static void ALeakedPressIsNeverSentToModesTheFrontDoorLacks()
        {
            var modded = Decision(("a.gun", "Gravity Gun", "modified"));
            var lacking = new NativeModeAttempt(modded) { FrontDoorShowing = true, FrontDoorOffersModes = false };
            Expect(NativeModesGate.Decide(lacking), NativeModeVerdictKind.Refuse, FrontDoorText.NativeModesUnavailable(true),
                "a press that leaked to a still-guarded button says the modes are unavailable, not to pick them from the front door");
            var offering = new NativeModeAttempt(modded) { FrontDoorShowing = true, FrontDoorOffersModes = true };
            Expect(NativeModesGate.Decide(offering), NativeModeVerdictKind.Refuse, FrontDoorText.UseTheFrontDoor,
                "a front door that offers the modes is where to pick them");
        }

        private static void NoticeClosesWhenItsQuestionGoes()
        {
            foreach (var surface in Enum.GetValues(typeof(FrontDoorSurface)).Cast<FrontDoorSurface>())
            {
                That(FrontDoorRules.NoticeMustClose(curtainShows: true, atMenu: true, surface),
                    "a game starting under the notice closes it, over the " + surface);
                That(FrontDoorRules.NoticeMustClose(curtainShows: false, atMenu: false, surface),
                    "leaving the menu closes it, over the " + surface);
                That(FrontDoorRules.NoticeMustClose(curtainShows: false, atMenu: true, surface) == (surface == FrontDoorSurface.Waiting),
                    "at the menu, only waiting in someone else's game closes it, not the " + surface);
            }
        }
    }
}
