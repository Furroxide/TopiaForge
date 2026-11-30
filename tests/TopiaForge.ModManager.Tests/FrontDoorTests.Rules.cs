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
