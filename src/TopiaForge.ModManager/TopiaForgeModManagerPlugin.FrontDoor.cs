using System;
using System.Collections.Generic;
using System.Linq;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods.UnityUi;

namespace TopiaForge.ModManager
{
    /// <summary>The facts the main menu's front door reads, and the two things it asks of the process: start again, or quit.</summary>
    public sealed partial class TopiaForgeModManagerPlugin
    {
        private MenuFrontDoor menuFrontDoor = null!;
        private SaveCopyRecord? saveCopy;
        private IReadOnlyList<ModManifest>? loadedManifests;

        /// <summary>The process started in Safe Mode: no packages, Robotopia's menu as it is.</summary>
        internal bool StartedInSafeMode => startupSelection?.SafeMode == true;

        /// <summary>The manifests of the packages that loaded, fixed for the life of the process.</summary>
        internal IReadOnlyList<ModManifest> LoadedManifests => loadedManifests ??= runtime == null
            ? Array.Empty<ModManifest>()
            : packages.Where(package => package.Manifest != null && runtime.IsLoaded(package.Manifest.Id))
                .Select(package => package.Manifest!).ToList();

        /// <summary>The profile the player's "Don't ask again" belongs to.</summary>
        internal string ProfileKey => launchProfile?.ProfileId ?? NativeModesConsentStore.DirectStartProfile;

        /// <summary>A launcher started this process and watches it, so it can start the game again.</summary>
        internal bool StartedByLauncher => launchProfile != null && !rejectedLauncherCommand;

        /// <summary>What the launcher did with Robotopia's save before this launch, or null when it said nothing.</summary>
        internal SaveCopyRecord? SaveCopy => saveCopy;

        /// <summary>The game the launcher or the player chose to start in, offered first on the front door.</summary>
        internal string? PreferredTargetId => launchProfile?.Command == "launch-target" || launchProfile?.Command == "host-session"
            ? launchProfile.Plan?.TargetId
            : state?.LaunchSelection?.Request?.TargetId;

        /// <summary>A game the launcher or the remembered selection starts has not begun loading yet.</summary>
        internal bool StartupGamePending => pendingStartupLaunch && !rejectedLauncherCommand && !StartedInSafeMode
            && (launchProfile != null
                ? launchProfile.Command == "launch-target" || launchProfile.Command == "host-session"
                : pendingRememberedSelection != null && pendingRememberedSelection.Kind != "main-menu");

        /// <summary>World discovery at the menu finished, so the list of games is final.</summary>
        internal bool WorldDiscoveryDone => launchDiscovery?.Discovered == true;

        /// <summary>
        /// Restart without mods: asks the launcher that started this game to start it again in Safe Mode, then quits as the
        /// game's own Quit button would. Without a launcher watching, it says how to do it by hand instead.
        /// </summary>
        internal void RestartWithoutMods()
        {
            if (!StartedByLauncher)
            {
                TopiaForgeToasts.ShowPlain(FrontDoorText.RestartElsewhere, TopiaForgeTone.Neutral, 6f);
                return;
            }

            try
            {
                launchStaging.WriteRelaunchRequest(new RelaunchRequest(launchProfile!.RequestId, Guid.NewGuid().ToString("N")));
            }
            catch (Exception error)
            {
                managerLogger.Error(error, "Restart without mods could not be requested.");
                TopiaForgeToasts.ShowPlain(FrontDoorText.RestartElsewhere, TopiaForgeTone.Warning, 6f);
                return;
            }

            managerLogger.Info("Restart without mods requested; quitting so the launcher can start Robotopia in Safe Mode.");
            TopiaForgeToasts.ShowPlain(FrontDoorText.RestartingWithoutMods, TopiaForgeTone.Neutral, 4f);
            UnityEngine.Application.Quit();
        }

        /// <summary>Takes the launcher's save-copy record once, before anything can start Robotopia's own modes.</summary>
        private void TakeSaveCopyRecord()
        {
            if (launchProfile == null || rejectedLauncherCommand) return;
            saveCopy = launchStaging.TakeSaveCopy(launchProfile.RequestId);
            if (saveCopy != null) managerLogger.Info("The launcher reported the Robotopia save as " + saveCopy.Status + ".");
        }
    }
}
