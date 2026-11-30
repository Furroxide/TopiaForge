using TopiaForge.ModManager.Core;
using TopiaForge.Mods;

namespace TopiaForge.ModManager
{
    /// <summary>What Cancel on the launch curtain does.</summary>
    internal enum CurtainCancelAction
    {
        /// <summary>There is nothing to cancel; the curtain goes when the start ends.</summary>
        Nothing = 0,

        /// <summary>The startup game has not left Idle yet, so clearing it is enough.</summary>
        ClearStartup = 1,

        /// <summary>A session is starting, so it is stopped through its own handle.</summary>
        StopSession = 2,
    }

    /// <summary>
    /// The front door's frame-by-frame rules, kept free of Unity so they are tested as behaviour. The coordinator only
    /// gathers the facts each one reads and acts on the answer.
    /// </summary>
    internal static class FrontDoorRules
    {
        /// <summary>A session is starting: it has left Idle and is not running yet.</summary>
        internal static bool IsStarting(WorldSessionPhase phase) =>
            phase == WorldSessionPhase.Preparing || phase == WorldSessionPhase.LoadingWorld || phase == WorldSessionPhase.StartingMode;

        /// <summary>
        /// A startup game is pending while the startup command is armed or its dispatch runs, and only when that command starts
        /// a game at all.
        /// </summary>
        internal static bool StartupPending(bool armed, bool dispatching, bool startsAGame) => (armed || dispatching) && startsAGame;

        /// <summary>
        /// Whether the curtain covers the menu this frame. It never shows while the game follows someone else's session; a
        /// startup game shows it from the first frame; a start from the menu shows it until the start ends, even once the
        /// world's scene has replaced the menu.
        /// </summary>
        internal static bool CurtainShows(bool shownBefore, bool waiting, bool starting, bool atMenu, bool startupPending) =>
            !waiting && (starting || startupPending) && (shownBefore || atMenu || startupPending);

        /// <summary>
        /// What Cancel does. A starting session refuses the main menu's admission while it is Busy, so it is stopped through
        /// its own handle, which cancels a start without admission. A startup game that has not left Idle is cleared.
        /// Anything else has nothing to cancel.
        /// </summary>
        internal static CurtainCancelAction Cancel(WorldSessionPhase phase, bool hasSession, bool startupPending)
        {
            if (IsStarting(phase)) return hasSession ? CurtainCancelAction.StopSession : CurtainCancelAction.Nothing;
            return phase == WorldSessionPhase.Idle && startupPending ? CurtainCancelAction.ClearStartup : CurtainCancelAction.Nothing;
        }

        /// <summary>
        /// The one-time notice's question no longer stands once a game starts under it, the menu is left, or the player now
        /// waits in someone else's game.
        /// </summary>
        internal static bool NoticeMustClose(bool curtainShows, bool atMenu, FrontDoorSurface surface) =>
            curtainShows || !atMenu || surface == FrontDoorSurface.Waiting;
    }
}
