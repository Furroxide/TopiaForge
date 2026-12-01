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

    /// <summary>What the coordinator does about a start the curtain covered, once that start is no longer on its way.</summary>
    internal enum EndedStartAction
    {
        /// <summary>Nothing more: no covered start ended short of running, the menu is up, or the game follows someone else.</summary>
        Nothing = 0,

        /// <summary>Keep the curtain up: the session is still cleaning up, or the way back to the menu is under way.</summary>
        Wait = 1,

        /// <summary>Ask for the main menu, once, and keep the curtain up until it is back.</summary>
        ReturnToMenu = 2,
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
        /// A start the curtain covered ended short of running: the curtain was up, it no longer is, and nothing runs. A
        /// cancel or a failure after the world's scene replaced the menu leaves the player there with nothing on screen
        /// unless the game goes back to the menu.
        /// </summary>
        internal static bool EndedShortOfRunning(bool shownBefore, bool showsNow, WorldSessionPhase phase) =>
            shownBefore && !showsNow && phase != WorldSessionPhase.Running;

        /// <summary>How long the curtain waits, in real seconds, for a session to clean up or for the menu to come back.</summary>
        internal const double WaitLimitSeconds = 30d;

        /// <summary>
        /// After a covered start ended short of running: wait while its session cleans up, wherever the scene is, since a world
        /// load already under way can still activate during cleanup. Once the session is Idle, the start's story is over at the
        /// menu; outside it, ask for the main menu once and wait for it. Following someone else's session, or with a game
        /// running, there is nothing more to do.
        /// </summary>
        internal static EndedStartAction AfterCoveredStart(bool ended, bool waiting, WorldSessionPhase phase, bool atMenu,
            bool returnRequested)
        {
            if (!ended || waiting || phase == WorldSessionPhase.Running) return EndedStartAction.Nothing;
            if (phase != WorldSessionPhase.Idle) return EndedStartAction.Wait;
            if (atMenu) return EndedStartAction.Nothing;
            return returnRequested ? EndedStartAction.Wait : EndedStartAction.ReturnToMenu;
        }

        /// <summary>
        /// A wait that began at <paramref name="since"/> has run out by <paramref name="now"/>, both in unscaled seconds: the
        /// curtain then stops covering the game rather than trap the player behind it.
        /// </summary>
        internal static bool WaitedTooLong(double since, double now) => now - since >= WaitLimitSeconds;

        /// <summary>A start that ended shows its failure on its game's card, unless the player cancelled it.</summary>
        internal static bool CardShowsFailure(bool failed, bool cancelledByPlayer) => failed && !cancelledByPlayer;

        /// <summary>
        /// The one-time notice's question no longer stands once a game starts under it, the menu is left, or the player now
        /// waits in someone else's game.
        /// </summary>
        internal static bool NoticeMustClose(bool curtainShows, bool atMenu, FrontDoorSurface surface) =>
            curtainShows || !atMenu || surface == FrontDoorSurface.Waiting;

        /// <summary>The UI scale from which the front door always folds its lists, as the design asks of scale 1.5.</summary>
        internal const float FoldScale = 1.5f;

        /// <summary>
        /// The least room, in reference units, the lists may have under the hero before they fold: the gap above them, a
        /// list's heading and its first full row. At the kit's sizes that is 12 + 22 + 12 + 77, about 123, rounded up.
        /// </summary>
        internal const float ListsMinimumHeight = 128f;

        /// <summary>
        /// Whether the front door folds its two lists into one row each. It does at a UI scale of <see cref="FoldScale"/> or
        /// more, and wherever the column, <paramref name="column"/> high between the build label and the copyright line, leaves
        /// the lists less than <see cref="ListsMinimumHeight"/> under its fixed parts (header, footer, gaps and padding,
        /// <paramref name="fixedParts"/> high) and the hero, <paramref name="hero"/> high. A column with no height yet, before
        /// Unity has sized its canvas or where it can't be measured, folds by the scale alone. Heights are in reference units.
        /// </summary>
        internal static bool FoldsLists(float uiScale, float column, float fixedParts, float hero) =>
            uiScale >= FoldScale || (column > 0f && column - fixedParts - hero < ListsMinimumHeight);
    }
}
