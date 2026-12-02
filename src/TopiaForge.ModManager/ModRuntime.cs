using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Reflection;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods;

namespace TopiaForge.ModManager
{
    public sealed partial class ModRuntime
    {
        private const float CapabilityRefreshIntervalSeconds = 1f;
        private readonly ManagerPaths paths;
        private readonly IModRuntimeLogger logger;
        private readonly ModServiceRegistry serviceRegistry;
        private readonly SceneCoordinator sceneCoordinator;
        private readonly NativeTransitionHost? nativeHost;
        private readonly HostDispatcher nativeDispatcher;
        private readonly string runtimeOwnershipId = "runtime:" + Guid.NewGuid().ToString("N");
        private readonly IRuntimeGameplayHost coreGameplayServices;
        private readonly RuntimeInfo runtimeInfo;
        private readonly ManifestValidationContext validationContext;
        private readonly IModLoadObserver? loadObserver;
        private readonly MultiplayerRuntime multiplayer;
        private readonly NetworkWorld networkWorld;
        private readonly MultiplayerSceneTransitionAuthorityPolicy sceneAuthority;
        private readonly List<LoadedMod> loadedMods = new List<LoadedMod>();
        private readonly List<string> loadedModIds = new List<string>();
        private readonly ReadOnlyCollection<string> loadedModIdsView;
        private readonly Dictionary<Assembly, string> assemblyOwners = new Dictionary<Assembly, string>();
        private readonly string pluginAssemblyPath;
        private readonly HashSet<string> updateFailureLogged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> sceneFailureLogged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> failedMods = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private ModAssemblyResolutionCatalog? assemblyCatalog;
        private string? loadingOwnerId;
        private bool initialSceneDeliveryAttempted;
        private readonly HashSet<int> scenesDeliveredBeforeInitialReplay = new HashSet<int>();
        private readonly HashSet<int> replayedInitialScenesAwaitingNativeCallback = new HashSet<int>();
        private float capabilityRefreshRemaining;

        public ModRuntime(
            ManagerPaths paths,
            ManagerFileLogger logger,
            ManifestValidationContext? validationContext = null)
            : this(paths, logger, validationContext, null)
        {
        }

        internal ModRuntime(
            ManagerPaths paths,
            ManagerFileLogger logger,
            ManifestValidationContext? validationContext,
            IModLoadObserver? loadObserver)
            : this(paths, logger, validationContext, loadObserver, null)
        {
        }

        internal ModRuntime(
            ManagerPaths paths,
            IModRuntimeLogger logger,
            ManifestValidationContext? validationContext,
            IModLoadObserver? loadObserver,
            IRuntimeGameplayHost? coreGameplayServices)
        {
            // The runtime itself owns lifecycle dispatch, so establish the thread invariant here even when a
            // non-Unity gameplay host is supplied (for example by integration tests or a future host adapter).
            // CoreGameplayServices captures the same thread as a defensive check for its direct construction.
            UnityMainThreadGuard.CaptureCurrentThread();
            this.paths = paths ?? throw new ArgumentNullException(nameof(paths));
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
            this.loadObserver = loadObserver;
            CaptionSettings = new UiCaptionPlayerSettings(coreGameplayServices == null ? this.paths.Data : null, logger.Warn);
            SoundSettings = new UiSoundPlayerSettings(coreGameplayServices == null ? this.paths.Data : null, logger.Warn);
            ScreenEffectSettings = new UiScreenEffectPlayerSettings(coreGameplayServices == null ? this.paths.Data : null, logger.Warn);
            this.validationContext = validationContext == null
                ? ManifestValidationContext.ForCurrentRuntime()
                : validationContext.EnforceRuntimeCompatibility
                    ? validationContext
                    : new ManifestValidationContext(
                        gameVersion: validationContext.GameVersion,
                        loaderVersion: validationContext.LoaderVersion,
                        sdkVersion: validationContext.SdkVersion,
                        requireKnownGameVersion: validationContext.RequireKnownGameVersion,
                        enforceRuntimeCompatibility: true);
            runtimeInfo = new RuntimeInfo(this.validationContext.GameVersion);
            serviceRegistry = new ModServiceRegistry();
            runtimeInfo.SetCapabilityRefresher(RefreshRuntimeCapabilities);
            // Manager-owned framework service: scene-transition arbitration is available to every mod from
            // the first OnLoad and cannot be shadowed or removed through the public mod registry.
            var authority = new MultiplayerSceneTransitionAuthorityPolicy(serviceRegistry);
            sceneAuthority = authority;
            var participantReadouts = new UiParticipantReadoutSource();
            if (coreGameplayServices == null)
            {
                nativeHost = NativeTransitionHost.GetOrCreate(logger.Info, authority);
                nativeDispatcher = nativeHost.Dispatcher;
                nativeHost.AttachRuntime(runtimeOwnershipId, authority, logger.Info);
                sceneCoordinator = nativeHost.Coordinator;
                try
                {
                    this.coreGameplayServices = new CoreGameplayServices(nativeHost, runtimeOwnershipId,
                        participantReadouts, CaptionSettings, logger.Warn, SoundSettings);
                }
                catch
                {
                    nativeHost.DetachRuntime(runtimeOwnershipId);
                    throw;
                }
            }
            else
            {
                nativeDispatcher = new HostDispatcher(error =>
                {
                    try { logger.Error(error, "Runtime host callback failed."); }
                    catch { /* Host cleanup remains available after diagnostic sinks stop. */ }
                });
                sceneCoordinator = new SceneCoordinator(logger.Info, authority, nativeDispatcher);
                this.coreGameplayServices = coreGameplayServices;
            }
            sceneCoordinator.SetRuntimeCleanupAdmissionGate(() => pendingFailedLoadCleanups != 0);

            // The multiplayer composition root: it attaches to the provider's internal control once packages have loaded
            // and drives the multiplayer frame around the mods (see DispatchUpdate and DispatchLateUpdate).
            var multiplayerLog = new MultiplayerManagerLog(logger);
            multiplayer = new MultiplayerRuntime(
                () => serviceRegistry.Get<Mods.Internal.IInternalMultiplayerControl>(),
                new MultiplayerRuntimeHost(
                    MultiplayerRuntimeHost.GameBuildOf(runtimeInfo),
                    TopiaForgeVersions.LoaderVersion,
                    multiplayerLog,
                    this.coreGameplayServices as IMultiplayerPlatform),
                multiplayerLog,
                participantReadouts)
            {
                SessionPhaseSource = CurrentSessionPhase,
                CanHostWorld = () => activeSessions?.CanHostCurrentWorld ?? true
            };
            networkWorld = InstallNetworkWorld();
            if (this.coreGameplayServices is CoreGameplayServices gameplay)
                gameplay.BindScreenEffects(Replication.Views, ScreenEffectSettings, logger.Warn);
            presence = InstallPresence();
            InstallSessionTime();
            this.coreGameplayServices.FixedUpdate += DispatchFixedUpdate;
            this.coreGameplayServices.LateUpdate += DispatchLateUpdate;
            pluginAssemblyPath = Path.GetDirectoryName(typeof(ModRuntime).Assembly.Location) ?? string.Empty;
            loadedModIdsView = loadedModIds.AsReadOnly();
            InstallIntentKitHook();
            AppDomain.CurrentDomain.AssemblyResolve += ResolveAssembly;
        }

        public IReadOnlyCollection<string> LoadedModIds => loadedModIdsView;
        internal string RuntimeOwnershipId => runtimeOwnershipId;
        internal SceneCoordinator NativeTransitions => sceneCoordinator;
        internal HostDispatcher NativeDispatcher => nativeDispatcher;
        internal MultiplayerRuntime Multiplayer => multiplayer;

        internal IDisposable? StartGalleryInteractionPreview()
        {
            if (coreGameplayServices is not CoreGameplayServices gameplay) return null;
            try
            {
                return OwnerUiService.StartGalleryInteractionPreview(Path.Combine(paths.Root, "ui-gallery-preview"),
                    logger.ForMod(OwnerUiService.GalleryInteractionOwner), gameplay.UiGameplay, gameplay.HudPlacement,
                    gameplay.UiThemePackages, () => multiplayer.Realm);
            }
            catch (Exception error)
            {
                logger.Warn("The Gallery interaction preview could not start (" + error.GetType().Name + ").");
                return null;
            }
        }

        /// <summary>Why a mod in the load order did not come up (skip reason or exception), or null.</summary>
        public string? GetLoadFailure(string id)
        {
            return failedMods.TryGetValue(id, out var reason) ? reason : null;
        }

        public void Load(IEnumerable<ModPackage> orderedPackages)
        {
            UnityMainThreadGuard.AssertCurrent();
            if (orderedPackages == null)
            {
                throw new ArgumentNullException(nameof(orderedPackages));
            }

            if (shutdownCompletion != null) throw new ObjectDisposedException(nameof(ModRuntime));
            var packages = orderedPackages.ToList();
            if (sessionBindings != null) packages = sessionBindings.VerifyAndFreezeSelection(packages).ToList();
            loadingStarted = true;
            var availableManifests = packages
                .Where(package => package.Manifest != null)
                .Select(package => package.Manifest!)
                .ToArray();
            runtimeInfo.ConfigureProviders(packages);
            assemblyCatalog = new ModAssemblyResolutionCatalog(
                sessionBindings == null ? packages : sessionBindings.UnambiguousSelections(packages), pluginAssemblyPath);
            if (sessionBindings != null)
            {
                verifiedDeclarationLoader = new VerifiedPackageAssemblyLoader(assemblyCatalog, RegisterAssemblyOwner);
                declarationBinder = new RuntimeDeclarationBinder(verifiedDeclarationLoader);
            }
            foreach (var entry in assemblyCatalog.ValidateScopes())
            {
                var reason = string.Join("; ", entry.Value);
                failedMods[entry.Key] = reason;
                logger.Warn("Skipping " + entry.Key + ": assembly preflight failed: " + reason);
            }

            foreach (var package in packages)
            {
                LoadWithBindings(package, availableManifests);
                if (package.Manifest != null
                    && failedMods.TryGetValue(package.Manifest.Id, out var providerFailure))
                {
                    runtimeInfo.MarkProviderFailed(package.Manifest, providerFailure);
                }
            }

            // The multiplayer provider published its control during its own OnLoad; attach once everything is up.
            multiplayer.Connect();
        }

        public bool IsLoaded(string id)
        {
            return loadedMods.Any(m => string.Equals(m.Manifest.Id, id, StringComparison.OrdinalIgnoreCase));
        }

        internal IRuntimeGameplayHost GameplayHost => coreGameplayServices;

        public T? GetService<T>() where T : class
        {
            return serviceRegistry.Get<T>();
        }

        public void DispatchUpdate(float deltaTime)
        {
            UnityMainThreadGuard.AssertCurrent();
            // Native sceneLoaded echoes can only race the startup replay before the first game-loop turn. After
            // that boundary, a callback for a reused handle is a real later load and must not be suppressed.
            replayedInitialScenesAwaitingNativeCallback.Clear();
            coreGameplayServices.BeginFrame(deltaTime);
            if (shutdownCompletion != null) { NativeRobotSpeechHost.Tick(); return; }
            capabilityRefreshRemaining -= Math.Max(0f, deltaTime);
            if (capabilityRefreshRemaining <= 0f)
            {
                RefreshRuntimeCapabilities();
                capabilityRefreshRemaining = CapabilityRefreshIntervalSeconds;
            }

            // Frame order: 1. the multiplayer provider's pump (main-thread receive) and 2. world events and the follower,
            // then 3. the mods' Update, then 4. pose, voice and host snapshots, and the provider's flush.
            multiplayer.BeforeModsUpdate(deltaTime);
            NativeRobotSpeechHost.Tick();
            var count = loadedMods.Count;
            for (var index = 0; index < count; index++)
            {
                var loaded = loadedMods[index];
                try
                {
                    loaded.Context.RaiseUpdate(deltaTime);
                    updateFailureLogged.Remove(loaded.Manifest.Id);
                }
                catch (Exception ex)
                {
                    if (updateFailureLogged.Add(loaded.Manifest.Id))
                    {
                        logger.Error(ex, "Mod failed during Update: " + loaded.Manifest.Id);
                    }
                }
            }

            multiplayer.AfterModsUpdate(deltaTime);
        }

        public void DispatchSceneLoaded(string sceneName)
        {
            UnityMainThreadGuard.AssertCurrent();
            DispatchSceneLoadedCore(
                new SceneLoadEvent(sceneName, SceneLoadMode.Single, true),
                sceneInstanceId: 0,
                isInitial: false);
        }

        internal bool DispatchInitialScene(int sceneHandle, string sceneName, bool isValid)
        {
            return DispatchInitialScenes(new[]
            {
                new InitialSceneReplay(
                    sceneHandle,
                    sceneName,
                    isValid,
                    SceneLoadMode.Single,
                    isActive: true)
            });
        }

        internal bool DispatchInitialScenes(IEnumerable<InitialSceneReplay> scenes)
        {
            UnityMainThreadGuard.AssertCurrent();
            if (scenes == null)
            {
                throw new ArgumentNullException(nameof(scenes));
            }

            if (initialSceneDeliveryAttempted)
            {
                return false;
            }

            initialSceneDeliveryAttempted = true;
            var activeDelivered = false;
            foreach (var scene in scenes)
            {
                if (!scene.IsValid || string.IsNullOrWhiteSpace(scene.SceneName))
                {
                    continue;
                }

                if (scenesDeliveredBeforeInitialReplay.Remove(scene.SceneHandle))
                {
                    // A native callback won the subscribe-to-snapshot race for this exact scene instance.
                    continue;
                }

                if (!replayedInitialScenesAwaitingNativeCallback.Add(scene.SceneHandle))
                {
                    continue;
                }
                if (scene.IsActive)
                {
                    DispatchSceneLoadedCore(
                        new SceneLoadEvent(scene.SceneName, scene.Mode, isActive: true),
                        scene.SceneHandle,
                        isInitial: true);
                    activeDelivered = true;
                }
                else
                {
                    DispatchInitialBackgroundSceneCore(new SceneLifecycleEvent(
                        scene.SceneHandle,
                        scene.SceneName,
                        SceneLifecyclePhase.Loaded,
                        scene.Mode,
                        isActive: false,
                        isInitial: true));
                }
            }

            scenesDeliveredBeforeInitialReplay.Clear();
            return activeDelivered;
        }

        internal bool DispatchSceneLoaded(int sceneHandle, string sceneName, bool isValid)
        {
            return DispatchSceneLoaded(
                sceneHandle,
                sceneName,
                isValid,
                SceneLoadMode.Single,
                isActive: true);
        }

        internal bool DispatchSceneLoaded(
            int sceneHandle,
            string sceneName,
            bool isValid,
            SceneLoadMode mode,
            bool isActive)
        {
            UnityMainThreadGuard.AssertCurrent();
            if (!isValid || string.IsNullOrWhiteSpace(sceneName))
            {
                return false;
            }

            if (!initialSceneDeliveryAttempted)
            {
                scenesDeliveredBeforeInitialReplay.Add(sceneHandle);
            }
            else if (replayedInitialScenesAwaitingNativeCallback.Remove(sceneHandle))
            {
                return false;
            }

            DispatchSceneLoadedCore(
                new SceneLoadEvent(sceneName, mode, isActive),
                sceneHandle,
                isInitial: false);
            return true;
        }

        internal readonly struct InitialSceneReplay
        {
            public InitialSceneReplay(
                int sceneHandle,
                string sceneName,
                bool isValid,
                SceneLoadMode mode,
                bool isActive)
            {
                SceneHandle = sceneHandle;
                SceneName = sceneName;
                IsValid = isValid;
                Mode = mode;
                IsActive = isActive;
            }

            public int SceneHandle { get; }
            public string SceneName { get; }
            public bool IsValid { get; }
            public SceneLoadMode Mode { get; }
            public bool IsActive { get; }
        }

        internal bool DispatchSceneActivated(int sceneHandle, string sceneName, bool isValid, SceneLoadMode mode)
        {
            return DispatchSceneActivated(
                sceneHandle,
                sceneName,
                isValid,
                mode,
                publishDetailedLoadEvent: true);
        }

        internal bool DispatchSceneLifecycleActivated(
            int sceneHandle,
            string sceneName,
            bool isValid,
            SceneLoadMode mode)
        {
            return DispatchSceneActivated(
                sceneHandle,
                sceneName,
                isValid,
                mode,
                publishDetailedLoadEvent: false);
        }

        private bool DispatchSceneActivated(
            int sceneHandle,
            string sceneName,
            bool isValid,
            SceneLoadMode mode,
            bool publishDetailedLoadEvent)
        {
            UnityMainThreadGuard.AssertCurrent();
            if (!isValid || string.IsNullOrWhiteSpace(sceneName))
            {
                return false;
            }

            DispatchSceneActivatedCore(
                new SceneLoadEvent(sceneName, mode, true),
                sceneHandle,
                publishDetailedLoadEvent);
            return true;
        }

        internal bool DispatchSceneUnloaded(
            int sceneHandle,
            string sceneName,
            bool isValid,
            SceneLoadMode mode)
        {
            UnityMainThreadGuard.AssertCurrent();
            if (!isValid || string.IsNullOrWhiteSpace(sceneName))
            {
                return false;
            }

            DispatchSceneUnloadedCore(new SceneLifecycleEvent(
                sceneHandle,
                sceneName,
                SceneLifecyclePhase.Unloaded,
                mode,
                isActive: false));
            return true;
        }

        private void DispatchSceneLoadedCore(SceneLoadEvent scene, int sceneInstanceId, bool isInitial)
        {
            RefreshRuntimeCapabilities();
            var loadedLifecycle = new SceneLifecycleEvent(
                sceneInstanceId,
                scene.SceneName,
                SceneLifecyclePhase.Loaded,
                scene.Mode,
                scene.IsActive,
                isInitial);
            var activatedLifecycle = scene.IsActive
                ? new SceneLifecycleEvent(
                    sceneInstanceId,
                    scene.SceneName,
                    SceneLifecyclePhase.Activated,
                    scene.Mode,
                    isActive: true,
                    isInitial: isInitial)
                : null;
            PublishSessionSceneLifecycle(loadedLifecycle);
            if (activatedLifecycle != null) PublishSessionSceneLifecycle(activatedLifecycle);
            NetworkSceneLoaded(sceneInstanceId);
            var count = loadedMods.Count;
            for (var index = 0; index < count; index++)
            {
                var loaded = loadedMods[index];
                try
                {
                    loaded.Context.RaiseSceneLoaded(scene);
                    loaded.Context.RaiseSceneLifecycle(loadedLifecycle);
                    if (activatedLifecycle != null)
                    {
                        // Normalize Unity's callback-order differences: when Unity reports a scene as active at load,
                        // always publish Loaded before Activated. The plugin suppresses any immediately following
                        // native activeSceneChanged echo.
                        loaded.Context.RaiseSceneLifecycle(activatedLifecycle);
                    }
                    sceneFailureLogged.Remove(loaded.Manifest.Id);
                }
                catch (Exception ex)
                {
                    if (sceneFailureLogged.Add(loaded.Manifest.Id))
                    {
                        logger.Error(ex, "Mod failed during SceneLoaded '" + scene.SceneName + "': " + loaded.Manifest.Id);
                    }
                }
            }

            RefreshRuntimeCapabilities();
        }

    }
}
