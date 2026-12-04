using System;
using System.Collections.Generic;
using System.Linq;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods;
using TopiaForge.Mods.UnityUi;
using UnityEngine.SceneManagement;

namespace TopiaForge.ModManager
{
    /// <summary>
    /// What the main menu shows over Robotopia's own menu, and the one rule for Robotopia's own modes. It replaces the three
    /// buttons the manager used to put in the menu's corner.
    /// <list type="bullet">
    /// <item>A profile with games of its own opens on the front door, in the place of Robotopia's button column.</item>
    /// <item>A profile whose mods run in Robotopia's own modes keeps Robotopia's menu, with one corner card.</item>
    /// <item>Safe Mode, or no mods, leaves Robotopia's menu as it is, with a small tag.</item>
    /// <item>A game waiting in someone else's session shows the waiting card.</item>
    /// <item>A game starting from the menu shows the launch curtain until it runs.</item>
    /// </list>
    /// The rules live in <see cref="FrontDoorModel"/> and <see cref="NativeModesGate"/>; this class only gathers facts,
    /// calls, and draws. A frame with nothing new compares a handful of values and allocates nothing.
    /// </summary>
    internal sealed partial class MenuFrontDoor : IDisposable
    {
        private readonly TopiaForgeModManagerPlugin plugin;
        private readonly ManagerOverlay overlay;
        private readonly ManagerFileLogger logger;
        private readonly UiHost host;
        private readonly FrontDoorView frontDoor;
        private readonly PackageIconTextures packageIcons;
        private readonly CornerCardView cornerCard;
        private readonly LaunchCurtainView curtain;
        private readonly NativeModesNotice notice;
        private readonly NativeStartMenu? nativeMenu;
        private readonly NativeModesConsentStore consent;
        private readonly NativeModesDecision decision;
        private readonly IReadOnlyDictionary<string, string> descriptions;
        private readonly bool declaresGames;
        private string sceneName = string.Empty;
        private bool dirty = true;
        private FrontDoorSurface surface = FrontDoorSurface.Tag;
        private bool frontDoorOffersModes;
        private bool censusLogged;
        private int seenSequence = -1;
        private bool seenAvailable;
        private bool seenHasMultiplayer;
        private bool seenWaiting;
        private string? seenWaitingLine;
        private bool seenDiscovered;
        private bool seenStartupPending;
        private StartupLaunchFailure? seenStartupFailure;
        private string? lastPlayedTargetId;
        private string? failedTargetId;
        private string failureText = string.Empty;

        internal MenuFrontDoor(TopiaForgeModManagerPlugin plugin, ManagerOverlay overlay, ManagerFileLogger logger)
        {
            this.plugin = plugin;
            this.overlay = overlay;
            this.logger = logger;
            var loaded = plugin.LoadedManifests;
            decision = plugin.StartedInSafeMode ? NativeModesDecision.None : NativeModesPolicy.Resolve(loaded);
            descriptions = loaded.ToDictionary(manifest => manifest.Id, manifest => FrontDoorText.FirstSentence(manifest.Description),
                StringComparer.OrdinalIgnoreCase);
            declaresGames = loaded.Any(manifest => (manifest.Contributions?.LaunchTargets?.Count ?? 0) > 0);
            consent = new NativeModesConsentStore(plugin.Paths.Data);
            host = TopiaForgeUi.Create(new TopiaForgeUiOptions
            {
                OwnerId = "io.github.furroxide.topiaforge.modmanager.front-door",
                DataDirectory = plugin.Paths.Data,
                LogInfo = logger.Info,
                LogWarn = logger.Warn,
                LogError = message => logger.Error(message),
            });
            packageIcons = new PackageIconTextures(id => plugin.TryGetPackageRoot(id, out var root)
                ? (root, plugin.IconPathOf(id)) : ((string, string?)?)null, logger.Warn);
            frontDoor = new FrontDoorView(host, Actions(), lost => new MenuLayers(host, lost, packageIcons.Get));
            cornerCard = new CornerCardView(host, overlay.Show, overlay.ShowMultiplayer);
            curtain = new LaunchCurtainView(host, CancelStart);
            notice = new NativeModesNotice(host);
            // A failure inside the gate refuses a start whenever packages are loaded: an unchecked start could load the real
            // save with them.
            nativeMenu = NativeStartMenu.TryInstall(OnNativeAttempt, logger.Warn, OnNativeScreenClosed,
                allowOnFailure: decision.Packages.Count == 0);
            logger.Info("Main menu: " + DescribeDecision() + (NativeModesGuarded
                ? " Robotopia's own buttons are guarded." : " Robotopia's own buttons are not guarded on this build."));
        }

        /// <summary>All three of Robotopia's own modes are guarded, so the front door can start them and their buttons ask first.</summary>
        private bool NativeModesGuarded => nativeMenu?.GuardsEveryMode == true;

        public void ResetForScene(string newSceneName)
        {
            sceneName = newSceneName;
            nativeScreenOpen = false;
            censusLogged = false;
            dirty = true;
            if (!AtMenu())
            {
                frontDoor.Hide();
                cornerCard.Hide();
                notice.Close();
            }
        }

        public void Update()
        {
            var starting = TrackStart(out var title, out var world, out var phase);
            var atMenu = AtMenu();
            var afterStart = starting ? EndedStartAction.Nothing : AfterStart(phase, atMenu);
            var covering = starting || afterStart != EndedStartAction.Nothing;
            if (covering)
            {
                frontDoor.Hide();
                cornerCard.Hide();
                if (starting) curtain.Show(title, world, plugin.LoadedManifests.Count, phase);
                else curtain.ShowReturning(endedTitle, cancelledByPlayer, atMenu);
            }
            else
            {
                curtain.Hide();
                if (!atMenu)
                {
                    frontDoor.Hide();
                    cornerCard.Hide();
                }
                else
                {
                    if (Changed())
                    {
                        dirty = false;
                        Render();
                    }

                    // The front door folds or unfolds its lists when the UI scale or the screen changed.
                    frontDoor.Tick();
                }
            }

            // One rule says when the notice's question no longer stands. Closing a notice that is not open costs nothing.
            if (FrontDoorRules.NoticeMustClose(covering, atMenu, surface)) notice.Close();
        }

        public void Dispose()
        {
            try
            {
                notice.Close();
                frontDoor.Dispose();
                cornerCard.Dispose();
                curtain.Dispose();
            }
            finally
            {
                // The guard's patches come off whatever the views did.
                packageIcons.Dispose();
                nativeMenu?.Dispose();
                host.Dispose();
            }
        }

        private FrontDoorActions Actions() => new FrontDoorActions
        {
            Play = game => _ = PlayAsync(game),
            Host = _ => overlay.ShowHost(),
            StartNative = entry => StartNative(entry, fromFrontDoor: true),
            OpenMods = overlay.Show,
            Join = overlay.ShowMultiplayer,
            Settings = () => OpenGameScreen(nativeMenu?.CanOpenSettings == true, () => nativeMenu!.OpenSettings()),
            Audio = () => OpenGameScreen(nativeMenu?.CanOpenAudioSetup == true, () => nativeMenu!.OpenAudioSetup()),
            Quit = ConfirmQuit,
            RestartWithoutMods = plugin.RestartWithoutMods,
            OpenSession = overlay.ShowSession,
        };

        private void Render()
        {
            var facts = new FrontDoorFacts(decision)
            {
                SafeMode = plugin.StartedInSafeMode,
                LoadedModCount = plugin.LoadedManifests.Count,
                Games = FrontDoorGames.From(plugin.GetLaunchPreviews(), plugin.GetWorldNames()),
                FindingGames = !plugin.WorldDiscoveryDone,
                DeclaresGames = declaresGames,
                GuardedModes = nativeMenu?.GuardedCount ?? 0,
                StartedByLauncher = plugin.StartedByLauncher,
                PreferredGameId = lastPlayedTargetId ?? plugin.PreferredTargetId,
                PreferredIsReplay = lastPlayedTargetId != null,
                FailedGameId = failedTargetId,
                FailureText = failureText,
                SaveCopy = plugin.SaveCopy,
                NowLocal = DateTime.Now,
                MultiplayerAvailable = overlay.MultiplayerAvailable,
                WaitingInSomeoneElsesGame = overlay.WaitingInSomeoneElsesGame,
                WaitingLine = overlay.WaitingLine,
                CanRestartWithoutMods = plugin.StartedByLauncher,
            };
            var model = FrontDoorModel.Build(facts);
            surface = model.Surface;
            frontDoorOffersModes = model.NativeGroup.ShowModes;
            var showFrontDoor = (model.Surface == FrontDoorSurface.FrontDoor || model.Surface == FrontDoorSurface.Waiting) && !nativeScreenOpen;
            if (showFrontDoor) frontDoor.Show(model);
            else frontDoor.Hide();
            if (model.Surface == FrontDoorSurface.CornerCard || model.Surface == FrontDoorSurface.Tag)
                cornerCard.Show(model, overlay.HasMultiplayer);
            else cornerCard.Hide();
            LogCensusOnce(model.Surface);
        }

        private bool Changed()
        {
            var sequence = plugin.GetSessionService()?.Current.Sequence ?? -1;
            var available = overlay.MultiplayerAvailable;
            var hasMultiplayer = overlay.HasMultiplayer;
            var waiting = overlay.WaitingInSomeoneElsesGame;
            var line = overlay.WaitingLine;
            var discovered = plugin.WorldDiscoveryDone;
            var pending = plugin.StartupGamePending;
            var startupFailure = plugin.StartupFailure;
            // A startup game that failed shows its reason on its card, as a failed PLAY does, until the next PLAY.
            if (!ReferenceEquals(startupFailure, seenStartupFailure)
                && FrontDoorRules.CardShowsFailure(failed: startupFailure != null, cancelledByPlayer: cancelledByPlayer))
            {
                failedTargetId = startupFailure!.TargetId;
                failureText = startupFailure.Message;
            }

            // A multiplayer provider that attaches after the menu went up changes what the corner card offers.
            if (dirty || sequence != seenSequence || available != seenAvailable || hasMultiplayer != seenHasMultiplayer
                || waiting != seenWaiting || !ReferenceEquals(line, seenWaitingLine) || discovered != seenDiscovered
                || pending != seenStartupPending || !ReferenceEquals(startupFailure, seenStartupFailure))
            {
                seenSequence = sequence;
                seenAvailable = available;
                seenHasMultiplayer = hasMultiplayer;
                seenWaiting = waiting;
                seenWaitingLine = line;
                seenDiscovered = discovered;
                seenStartupPending = pending;
                seenStartupFailure = startupFailure;
                return true;
            }

            return false;
        }

        private void ConfirmQuit() =>
            host.Modal.Confirm(FrontDoorText.QuitTitle, FrontDoorText.QuitBody, FrontDoorText.Quit, () =>
            {
                if (nativeMenu?.Quit() != true) UnityEngine.Application.Quit();
            }, FrontDoorText.Cancel);

        private bool AtMenu() => GameScenes.IsMainMenuScene(sceneName) || GameScenes.IsMainMenuScene(SceneManager.GetActiveScene().name);

        private string DescribeDecision()
        {
            if (decision.Effect == NativeModesEffect.Unaffected) return "Robotopia's own modes play as normal.";
            var names = FrontDoorText.Names(decision.Reasons);
            return decision.Effect == NativeModesEffect.Modified
                ? "Robotopia's own modes are changed by " + names + "."
                : "Robotopia's own modes are off: " + names + " can't run in them.";
        }

        private void LogCensusOnce(FrontDoorSurface surface)
        {
            if (censusLogged) return;
            censusLogged = true;
            logger.Info("Main menu shows the " + surface switch
            {
                FrontDoorSurface.FrontDoor => "front door",
                FrontDoorSurface.CornerCard => "corner card",
                FrontDoorSurface.Waiting => "waiting card",
                _ => "tag",
            } + " in scene '" + sceneName + "'. " + MenuSurfaceProbe.Describe(sceneName));
        }
    }
}
