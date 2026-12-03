using System;

namespace TopiaForge.Mods.Testing
{
    /// <summary>
    /// Complete runner-neutral SDK context with deterministic services and no filesystem or game dependency.
    /// </summary>
    public sealed class FakeModContext : IModContext, IDisposable
    {
        private bool disposed;

        /// <summary>Creates a context with stable V1 test defaults.</summary>
        /// <param name="identity">Optional manifest identity for the mod under test.</param>
        /// <param name="runtime">Optional mutable runtime metadata.</param>
        public FakeModContext(ModIdentity? identity = null, FakeRuntimeInfo? runtime = null)
            : this(identity, runtime, default) { }

        /// <summary>Creates a context that checks entity and UI service calls against the creating thread.</summary>
        /// <param name="identity">Optional manifest identity for the mod under test.</param>
        /// <param name="runtime">Optional mutable runtime metadata.</param>
        /// <remarks>
        /// Live engine-facing entity and UI service entry points throw TFSDK100 on another thread. Fixture helpers,
        /// returned handles and other services retain their usual behavior; this is not full runtime lifetime parity.
        /// Drive frames and callbacks on the creating thread. No synchronization context or automatic pump is installed.
        /// The async GamemodeSessionRunner does not dispatch continuations back to this thread; use its default
        /// contexts for asynchronous runner tests, and drive thread-checking tests explicitly.
        /// </remarks>
        [RequiresTopiaForge("0.2.0")]
        public static FakeModContext CreateWithThreadChecks(ModIdentity? identity = null, FakeRuntimeInfo? runtime = null) =>
            new FakeModContext(identity, runtime, FakeGameThread.Capture());

        private FakeModContext(ModIdentity? identity, FakeRuntimeInfo? runtime, FakeGameThread gameThread)
        {
            Identity = identity ?? new ModIdentity(
                "example.test-mod",
                "Test Mod",
                SemanticVersion.Parse("1.0.0"));
            Runtime = runtime ?? new FakeRuntimeInfo();
            Logger = new CapturedModLogger();
            Lifetime = new FakeModLifetime();
            Events = new FakeModEvents(Lifetime, Logger);
            FileSystem = new InMemoryModFileSystem();
            Files = new InMemoryModFiles(FileSystem, Lifetime);
            Config = new InMemoryModConfigService();
            LocalStorage = new InMemoryLocalModStorageService();
            Input = new FakeInputService(Lifetime);
            Time = new DeterministicGameTime();
            Scheduler = new DeterministicModScheduler(Lifetime, Logger);
            LocalPlayer = new FakeLocalPlayerService(Lifetime);
            Entities = new FakeEntityService(Lifetime, gameThread);
            Physics = new FakePhysicsService(Lifetime, Entities);
            Interactions = new FakeInteractionService(Lifetime);
            Items = new FakeItemService(Entities);
            Assets = new FakeAssetService(Lifetime);
            Audio = new FakeAudioService(Lifetime);
            Ui = new FakeUiService(Lifetime, gameThread, hudPackageDisplayName: Identity.Name);
            Ui.FollowCaptionPlayer(LocalPlayer);
            Lifetime.CaptionViewer = Ui;
            Localization = new FakeLocalizationService(Lifetime);
            Commands = new FakeCommandService(Identity, Lifetime);
            Diagnostics = new FakeDiagnosticsService();
            Extensions = new FakeExtensionService(Lifetime);
            Ui.FollowVoiceCaptionCapability(Extensions);
            Scenes = new FakeSceneService(Events, Lifetime);
            Ui.FollowInput(Input, Identity.Id);
            Ui.FollowScenes(Scenes);
            Ui.FollowWidgets(Time, Events);
        }

        /// <inheritdoc/>
        public ModIdentity Identity { get; }

        /// <summary>Gets mutable host-runtime metadata.</summary>
        public FakeRuntimeInfo Runtime { get; }

        /// <summary>Gets the deterministic resource lifetime.</summary>
        public FakeModLifetime Lifetime { get; }

        /// <summary>Gets the deterministic event source.</summary>
        public FakeModEvents Events { get; }

        /// <summary>Gets the shared in-memory byte store.</summary>
        public InMemoryModFileSystem FileSystem { get; }

        /// <summary>Gets in-memory package and persistent data content operations.</summary>
        public InMemoryModFiles Files { get; }

        /// <summary>Gets typed in-memory configuration.</summary>
        public InMemoryModConfigService Config { get; }

        /// <summary>Gets installation-local in-memory mod storage.</summary>
        public InMemoryLocalModStorageService LocalStorage { get; }

        /// <summary>Gets deterministic named input.</summary>
        public FakeInputService Input { get; }

        /// <summary>Gets mutable process-local player state.</summary>
        public FakeLocalPlayerService LocalPlayer { get; }

        /// <summary>Gets deterministic entities and motion leases.</summary>
        public FakeEntityService Entities { get; }

        /// <summary>Gets explicitly configured physics queries.</summary>
        public FakePhysicsService Physics { get; }

        /// <summary>Gets deterministic interactable registration and focus state.</summary>
        public FakeInteractionService Interactions { get; }

        /// <summary>Gets in-memory held-item and grant state.</summary>
        public FakeItemService Items { get; }

        /// <summary>Gets in-memory asset handles and prefab spawning.</summary>
        public FakeAssetService Assets { get; }

        /// <summary>Gets captured audio playbacks.</summary>
        public FakeAudioService Audio { get; }

        /// <summary>Gets captured TopiaForgeUi surfaces, modals, and toasts.</summary>
        public FakeUiService Ui { get; }

        /// <summary>Gets in-memory localization catalogs.</summary>
        public FakeLocalizationService Localization { get; }

        /// <summary>Gets the deterministic owner-scoped command registry.</summary>
        public FakeCommandService Commands { get; }

        /// <summary>Gets bounded structured diagnostics.</summary>
        public FakeDiagnosticsService Diagnostics { get; }

        /// <summary>Gets typed extension-provider registrations.</summary>
        public FakeExtensionService Extensions { get; }

        /// <summary>Gets explicitly advanced game-loop samples.</summary>
        public DeterministicGameTime Time { get; }

        /// <summary>Gets the virtual-time scheduler.</summary>
        public DeterministicModScheduler Scheduler { get; }

        /// <summary>Gets deterministic scene state.</summary>
        public FakeSceneService Scenes { get; }

        /// <summary>Gets captured mod log messages.</summary>
        public CapturedModLogger Logger { get; }

        IRuntimeInfo IModContext.Runtime => Runtime;
        IModLifetime IModContext.Lifetime => Lifetime;
        IModEvents IModContext.Events => Events;
        IModFiles IModContext.Files => Files;
        IModConfigService IModContext.Config => Config;
        ILocalModStorageService IModContext.LocalStorage => LocalStorage;
        IInputService IModContext.Input => Input;
        ILocalPlayerService IModContext.LocalPlayer => LocalPlayer;
        ISceneService IModContext.Scenes => Scenes;
        IEntityService IModContext.Entities => Entities;
        IPhysicsService IModContext.Physics => Physics;
        IInteractionService IModContext.Interactions => Interactions;
        IItemService IModContext.Items => Items;
        IAssetService IModContext.Assets => Assets;
        IAudioService IModContext.Audio => Audio;
        IUiService IModContext.Ui => Ui;
        ILocalizationService IModContext.Localization => Localization;
        ICommandService IModContext.Commands => Commands;
        IDiagnosticsService IModContext.Diagnostics => Diagnostics;
        IExtensionService IModContext.Extensions => Extensions;
        IGameTime IModContext.Time => Time;
        IModScheduler IModContext.Scheduler => Scheduler;
        IModLogger IModContext.Logger => Logger;

        /// <summary>
        /// Advances a complete rendered frame: time and scheduler first, then frame and late events, then clears
        /// transient input edges.
        /// </summary>
        public void AdvanceFrame(TimeSpan duration)
        {
            ThrowIfDisposed();
            var seconds = ToFiniteSeconds(duration, allowZero: true);
            var frame = Time.AdvanceFrame(seconds);
            Scheduler.AdvanceFrame(duration);
            Events.RaiseUpdate(frame.DeltaTime);
            Events.RaiseLateUpdate(Time.StepLate());
            Input.FinishFrame();
        }

        /// <summary>Raises one fixed-physics callback at the current rendered-frame time.</summary>
        public void StepFixed(TimeSpan duration)
        {
            ThrowIfDisposed();
            var seconds = ToFiniteSeconds(duration, allowZero: false);
            Events.RaiseFixedUpdate(Time.StepFixed(seconds));
        }

        /// <summary>Asserts that shutdown released every service resource owned by this context.</summary>
        public void AssertNoLeaks() => ModLeakAssertions.AssertNoLeaks(this);

        /// <inheritdoc/>
        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            Lifetime.Dispose();
        }

        private void ThrowIfDisposed()
        {
            if (disposed)
            {
                throw new ObjectDisposedException(nameof(FakeModContext));
            }
        }

        private static float ToFiniteSeconds(TimeSpan duration, bool allowZero)
        {
            var seconds = duration.TotalSeconds;
            if (seconds < 0d || (!allowZero && seconds == 0d) || seconds > float.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(duration));
            }

            return (float)seconds;
        }
    }
}
