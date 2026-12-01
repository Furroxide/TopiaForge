using System;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods.UnityUi;

namespace TopiaForge.ModManager
{
    /// <summary>
    /// The coordinator's half for Robotopia's own modes and screens: every start, from the front door or the game's own
    /// buttons, asks <see cref="NativeModesGate"/>, and the one-time notice asks again before it starts anything.
    /// </summary>
    internal sealed partial class MenuFrontDoor
    {
        private bool sessionConsent;
        private bool nativeScreenOpen;

        /// <summary>The guard on Robotopia's own buttons asks here. True lets the game's own method run.</summary>
        private bool OnNativeAttempt(NativeModeEntry entry) => StartNative(entry, fromFrontDoor: false);

        private bool StartNative(NativeModeEntry entry, bool fromFrontDoor)
        {
            var verdict = Ask(entry, fromFrontDoor);
            switch (verdict.Kind)
            {
                case NativeModeVerdictKind.Refuse:
                    TopiaForgeToasts.ShowPlain(verdict.Message, TopiaForgeTone.Warning, 5f);
                    return false;
                case NativeModeVerdictKind.AskFirst:
                    notice.Show(entry, decision, descriptions, FrontDoorText.SaveLine(plugin.SaveCopy, plugin.StartedByLauncher,
                            DateTime.Now, utc => utc.ToLocalTime()), FrontDoorText.SaveAtRisk(plugin.SaveCopy),
                        plugin.StartedByLauncher, remember => StartAfterNotice(entry, remember), plugin.RestartWithoutMods);
                    return false;
                default:
                    if (!fromFrontDoor) return true;
                    RunNative(entry);
                    return false;
            }
        }

        /// <summary>
        /// The player agreed on the notice. The game may have changed while it was open, with a join accepted or a launch
        /// begun, so the gate is asked again before anything starts.
        /// </summary>
        private void StartAfterNotice(NativeModeEntry entry, bool remember)
        {
            sessionConsent = true;
            if (remember)
            {
                var failure = consent.Remember(plugin.ProfileKey, decision);
                if (failure != null) logger.Warn(failure);
            }

            var verdict = Ask(entry, fromFrontDoor: true);
            if (verdict.Kind == NativeModeVerdictKind.Refuse)
            {
                TopiaForgeToasts.ShowPlain(verdict.Message, TopiaForgeTone.Warning, 5f);
                return;
            }

            RunNative(entry);
        }

        private NativeModeVerdict Ask(NativeModeEntry entry, bool fromFrontDoor) =>
            NativeModesGate.Decide(new NativeModeAttempt(decision)
            {
                FromFrontDoor = fromFrontDoor,
                FrontDoorShowing = frontDoor.IsShown,
                FrontDoorOffersModes = frontDoorOffersModes,
                // An ended start still cleaning up, or on its way back to the menu, is a start in progress for the gate.
                GameStarting = curtainActive || startEnded || plugin.StartupGamePending,
                WaitingInSomeoneElsesGame = overlay.WaitingInSomeoneElsesGame,
                Consented = sessionConsent || consent.HasConsented(plugin.ProfileKey, decision),
            });

        private void RunNative(NativeModeEntry entry)
        {
            if (nativeMenu == null || !nativeMenu.Guards(entry)) return;
            // Level select opens Robotopia's own screen; the front door steps aside until the game returns to its menu.
            if (entry == NativeModeEntry.LevelSelect)
            {
                OpenNativeScreen(() => nativeMenu.Start(entry));
                return;
            }

            nativeMenu.Start(entry);
        }

        private void OpenNativeScreen(Func<bool> open)
        {
            nativeScreenOpen = true;
            frontDoor.Hide();
            if (!open())
            {
                nativeScreenOpen = false;
                dirty = true;
            }
        }

        private void OpenGameScreen(bool available, Func<bool> open)
        {
            if (!available)
            {
                TopiaForgeToasts.ShowPlain(FrontDoorText.GameScreenUnavailable, TopiaForgeTone.Warning, 5f);
                return;
            }

            OpenNativeScreen(open);
        }

        private void OnNativeScreenClosed()
        {
            if (!nativeScreenOpen) return;
            nativeScreenOpen = false;
            dirty = true;
        }
    }
}
