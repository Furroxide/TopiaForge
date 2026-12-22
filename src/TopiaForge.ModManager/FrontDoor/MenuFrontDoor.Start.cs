using System;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;

namespace TopiaForge.ModManager
{
    /// <summary>
    /// The coordinator's half for games the menu starts: the curtain while a start is on its way, Cancel, the way back to
    /// the menu when a covered start ends short of running outside it, and the failure a start leaves on its game's card.
    /// Every decision is a <see cref="FrontDoorRules"/> rule; this half gathers the facts and acts.
    /// </summary>
    internal sealed partial class MenuFrontDoor
    {
        private bool curtainActive;
        private bool cancelledByPlayer;
        private bool curtainNamed;
        private string curtainTargetId = string.Empty;
        private string? curtainWorldId;
        private bool curtainDiscovered;
        private string curtainTitle = string.Empty;
        private string curtainWorld = string.Empty;
        private bool startEnded;
        private bool returnRequested;
        private double waitStarted = -1d;
        private string endedTitle = string.Empty;

        /// <summary>
        /// Whether a game started from the menu is on its way, and what to call it. A start that began in a world, or a
        /// follow of someone else's session, has its own presentation and never shows the curtain. The name is looked up only
        /// when the target, its world or discovery changes, so a frame under the curtain does no lookup. A start that stops
        /// being on its way short of running is remembered, so the game can find its way back to the menu.
        /// </summary>
        private bool TrackStart(out string title, out string world, out WorldSessionPhase phase)
        {
            title = string.Empty;
            world = string.Empty;
            var snapshot = plugin.GetSessionService()?.Current;
            phase = snapshot?.Phase ?? WorldSessionPhase.Idle;
            if (phase == WorldSessionPhase.Running && snapshot?.Session != null) lastPlayedTargetId = snapshot.Session.TargetId;
            var shownBefore = curtainActive;
            curtainActive = FrontDoorRules.CurtainShows(shownBefore: shownBefore, waiting: overlay.WaitingInSomeoneElsesGame,
                starting: FrontDoorRules.IsStarting(phase), atMenu: AtMenu(), startupPending: plugin.StartupGamePending);
            if (FrontDoorRules.EndedShortOfRunning(shownBefore: shownBefore, showsNow: curtainActive, phase: phase))
            {
                startEnded = true;
                endedTitle = curtainTitle;
            }

            // A new start supersedes the story of the last one, its way back included. Only the start itself does: a Cancel
            // that asked for the menu while the curtain was up keeps that request.
            if (!shownBefore && curtainActive) EndStartStory();
            if (!curtainActive)
            {
                curtainNamed = false;
                return false;
            }

            var targetId = snapshot?.Session?.TargetId ?? plugin.PreferredTargetId ?? string.Empty;
            var sessionWorld = snapshot?.Session?.WorldId;
            var discovered = plugin.WorldDiscoveryDone;
            if (!curtainNamed || !string.Equals(targetId, curtainTargetId, StringComparison.Ordinal)
                || !string.Equals(sessionWorld, curtainWorldId, StringComparison.Ordinal) || discovered != curtainDiscovered)
            {
                curtainNamed = true;
                curtainTargetId = targetId;
                curtainWorldId = sessionWorld;
                curtainDiscovered = discovered;
                NameCurtain(targetId, sessionWorld);
            }

            title = curtainTitle;
            world = curtainWorld;
            return true;
        }

        private void NameCurtain(string targetId, string? sessionWorld)
        {
            LaunchTargetPreview? preview = null;
            foreach (var item in plugin.GetLaunchPreviews())
            {
                if (!string.Equals(item.Id, targetId, StringComparison.OrdinalIgnoreCase)) continue;
                preview = item;
                break;
            }

            curtainTitle = preview?.Title ?? "your game";
            var worldId = sessionWorld ?? preview?.Declared.Plan?.WorldId ?? string.Empty;
            curtainWorld = worldId.Length != 0 && plugin.GetWorldNames().TryGetValue(worldId, out var name) ? name : string.Empty;
        }

        /// <summary>
        /// What follows a covered start that ended short of running: the rule decides, a return to the main menu begins
        /// once, and once the menu is back the start's story ends and the menu is drawn afresh.
        /// </summary>
        private EndedStartAction AfterStart(WorldSessionPhase phase, bool atMenu)
        {
            var action = FrontDoorRules.AfterCoveredStart(ended: startEnded, waiting: overlay.WaitingInSomeoneElsesGame,
                phase: phase, atMenu: atMenu, returnRequested: returnRequested);
            var now = (double)UnityEngine.Time.unscaledTime;
            if (action == EndedStartAction.ReturnToMenu)
            {
                returnRequested = true;
                waitStarted = now;
                _ = ReturnAfterStartAsync();
            }
            else if (action == EndedStartAction.Wait)
            {
                if (waitStarted < 0d) waitStarted = now;
                // Never trap the player: a session that will not clean up, or a menu that will not come back, uncovers the game.
                else if (FrontDoorRules.WaitedTooLong(since: waitStarted, now: now))
                {
                    logger.Warn("The way back to the main menu after a start took too long; the game is uncovered.");
                    TopiaForgeToasts.ShowPlain(FrontDoorText.ReturnFailed, TopiaForgeTone.Warning, 6f);
                    EndStartStory();
                    return EndedStartAction.Nothing;
                }
            }
            else if (startEnded)
            {
                EndStartStory();
                dirty = true;
            }

            return action;
        }

        /// <summary>Ends the story of a covered start: nothing more to wait for and no way back to ask for.</summary>
        private void EndStartStory()
        {
            startEnded = false;
            returnRequested = false;
            waitStarted = -1d;
        }

        /// <summary>Goes back to the main menu after a covered start ended in the world. A refusal says so and uncovers the game.</summary>
        private async System.Threading.Tasks.Task ReturnAfterStartAsync()
        {
            string? refusal;
            try
            {
                var (ok, message) = await plugin.ReturnToMainMenu();
                refusal = ok ? null : message;
            }
            catch (Exception error)
            {
                refusal = error.Message;
            }

            if (refusal == null) return;
            logger.Warn("The way back to the main menu after a start did not take effect: " + refusal);
            TopiaForgeToasts.ShowPlain(FrontDoorText.ReturnFailed, TopiaForgeTone.Warning, 6f);
            // Never keep the player behind the curtain: stop covering the game.
            EndStartStory();
        }

        private async System.Threading.Tasks.Task PlayAsync(FrontDoorGame game)
        {
            failedTargetId = null;
            failureText = string.Empty;
            cancelledByPlayer = false;
            var (ok, message) = await plugin.LaunchTarget(game.Id);
            dirty = true;
            if (!FrontDoorRules.CardShowsFailure(failed: !ok, cancelledByPlayer: cancelledByPlayer)) return;
            failedTargetId = game.Id;
            failureText = message;
        }

        private void CancelStart() => _ = CancelStartAsync();

        /// <summary>
        /// Cancel on the curtain. A starting session is stopped through its own handle; a startup game that has not left Idle
        /// is cleared through the main menu. A refusal or failure says so and lets Cancel be pressed again.
        /// </summary>
        private async System.Threading.Tasks.Task CancelStartAsync()
        {
            var snapshot = plugin.GetSessionService()?.Current;
            var session = snapshot?.Session;
            var action = FrontDoorRules.Cancel(snapshot?.Phase ?? WorldSessionPhase.Idle, session != null, plugin.StartupGamePending);
            string? refusal;
            try
            {
                switch (action)
                {
                    case CurtainCancelAction.StopSession:
                        cancelledByPlayer = true;
                        var stopped = await session!.StopAsync();
                        refusal = stopped.Succeeded ? null : stopped.ErrorMessage;
                        break;
                    case CurtainCancelAction.ClearStartup:
                        cancelledByPlayer = true;
                        // This Cancel asks for the menu itself, so the ended start waits for this return, never a second.
                        returnRequested = true;
                        var (ok, message) = await plugin.ReturnToMainMenu();
                        refusal = ok ? null : message;
                        break;
                    default:
                        // Nothing is starting any more; the curtain goes on its own, and Cancel stays available meanwhile.
                        curtain.AllowCancel();
                        return;
                }
            }
            catch (Exception error)
            {
                refusal = error.Message;
            }

            if (refusal == null) return;
            cancelledByPlayer = false;
            returnRequested = false;
            logger.Warn("Cancel on the launch curtain did not take effect: " + refusal);
            TopiaForgeToasts.ShowPlain(FrontDoorText.CancelFailed, TopiaForgeTone.Warning, 5f);
            curtain.AllowCancel();
        }
    }
}
