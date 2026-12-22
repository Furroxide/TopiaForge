import 'cancellation.dart';
import 'dependency_planner.dart';
import 'join_host_packages.dart';
import 'launch_resolution.dart';
import 'models.dart';
import 'multiplayer.dart';

/// Optional local capability; clearing maps requires an idle game installation.
abstract interface class DownloadedMapRepository {
  Future<int> clearDownloadedMaps(GameInstall install);
}

abstract interface class LauncherRepository {
  String get dataRoot;

  /// Releases repository-owned processes, subscriptions, and stream
  /// controllers. Implementations must make repeated calls safe.
  Future<void> dispose();

  Future<LauncherSnapshot> loadSnapshot();

  /// Compatibility shim returning the highest-precedence discovered install.
  Future<GameInstall?> detectKnownInstall();

  Future<GameInstall> selectGameDirectory(String path);

  Future<RepairReport> installOrRepairRuntime(GameInstall install);

  /// Re-runs the game-compatibility check (via the bundled GameCompat.Extractor) and returns an informational
  /// status with per-mod findings. WARN-ONLY: the result never blocks launching. Degrades to an `unknown` status
  /// if the extractor tool is unavailable.
  Future<GameCompatStatus> checkGameCompat(GameInstall install);

  Future<PackageInstallPlan> previewPackage(
    String packagePath,
    GameInstall install, {
    String expectedSha256 = '',
    String sourceId = '',
    String sourceName = '',
  });

  Future<List<InstalledMod>> installPackage(
    String packagePath,
    GameInstall install, {
    String expectedSha256 = '',
    String sourceId = '',
  });

  Future<List<PackageSource>> savePackageSources(List<PackageSource> sources);

  /// Safely preflights, selects, installs, and consumes package-inbox files.
  /// Expected candidate failures are returned as structured issues and the
  /// rejected bytes remain available for inspection.
  Future<PackageInboxInstallOutcome> installInboxPackages(GameInstall install);

  /// Atomically reinstalls a damaged installed version from a matching
  /// integrity-pinned registry entry or verified package cache entry.
  Future<List<InstalledMod>> repairInstalledMod(
    GameInstall install,
    InstalledMod mod,
  );

  Future<List<InstalledMod>> setModEnabled(
    GameInstall install,
    String modId,
    bool enabled,
  );

  Future<List<InstalledMod>> disableAllMods(GameInstall install);

  Future<List<InstalledMod>> uninstallMod(GameInstall install, String modId);

  Future<List<LauncherProfile>> saveProfiles(
    List<LauncherProfile> profiles,
    String selectedProfileId,
  );

  /// Writes one portable profile document to a user-selected path.
  Future<void> exportProfile(LauncherProfile profile, String path);

  /// Reads one portable profile document from a user-selected path.
  Future<LauncherProfile> importProfile(String path);

  /// Starts [install] with [profile] as a process-scoped snapshot. Profile mod
  /// enablement, version pins, safe mode, arguments, and environment must not
  /// be persisted into the manager's global state when launch fails or exits.
  Stream<LaunchActivity> get launchActivities;

  Future<LaunchPreview> previewLaunch(
    GameInstall install,
    LauncherProfile profile, {
    LaunchSelection? selectionOverride,
  });

  Future<LaunchResult> launch(
    GameInstall install,
    LauncherProfile profile, {
    LaunchSelection? selectionOverride,
  });

  /// Preflights before stopping the owned process and resolves again before
  /// creating its replacement. The optional command never changes saved intent.
  Future<LaunchResult> restart(
    GameInstall install,
    LauncherProfile profile, {
    LaunchSelection? selectionOverride,
  });

  Future<DiagnosticBundle> createDiagnosticBundle(
    GameInstall install,
    DependencyResolutionResult resolution,
  );

  Future<String> readRecentLog(GameInstall install, {int maxLines = 200});

  Future<void> openPath(String path);

  /// Opens the directory containing a filesystem item. Path interpretation
  /// belongs to the repository so Bloc and widgets remain IO-independent.
  Future<void> openContainingFolder(String path);

  Future<void> ensureDirectory(String path);

  /// Persists the opt-in developer mode flag (off by default; reveals the launcher's Developer tab).
  Future<void> setDeveloperMode(bool enabled);

  /// Persists launcher self-update settings such as automatic checks and release channel.
  Future<void> saveLauncherUpdateSettings(LauncherUpdateSettings settings);
}

/// Optional launcher-repository capability: the game a launcher started can
/// ask, as Restart without mods does, to be started again once it has quit.
/// Callers test for it with `is`.
abstract interface class RelaunchRequestRepository {
  /// Takes the request the game started as [requestId] left in [install]
  /// before it quit: returns it and removes it, once. A malformed request,
  /// or one for another launch, is never returned. Call it only once that
  /// game's process has exited.
  Future<RelaunchRequest?> takeRelaunchRequest(
    GameInstall install,
    String requestId,
  );
}

abstract interface class LauncherUpdateRepository {
  Stream<LauncherUpdateStatus> get statuses;

  Future<LauncherUpdateStatus> checkForUpdate({
    required String currentVersion,
    required LauncherUpdateChannel channel,
    bool force = false,
  });

  Future<LauncherUpdateStatus> stageUpdate(LauncherUpdateCandidate candidate);

  Future<void> applyStagedUpdate(LauncherUpdateStatus staged);

  Future<void> recoverPendingUpdate();

  Future<void> dispose();
}

/// Optional launcher-repository capability for enumerating multiple installs.
///
/// Consumers must continue to support a plain [LauncherRepository] by falling
/// back to [LauncherRepository.detectKnownInstall].
abstract interface class GameInstallDiscoveryRepository
    implements LauncherRepository {
  Future<List<GameInstallCandidate>> discoverGameInstalls();
}

/// Optional launcher-repository capability for the join stages that need the
/// game's files once a plan exists, and for cleaning up what joins installed.
///
/// Callers test for it with `is`: a repository without it cannot download,
/// install or prepare a join, and holds no server content. Each join method
/// answers its stage with the event [JoinSession.reduce] takes, and null for
/// any other stage or once its [CancellationToken] stopped the work. Each
/// failure detail says, in plain words, what happened and what to do next,
/// and names no address.
///
/// The player matches nothing by hand: a join installs exactly the archives
/// the server runs, and what joins install never changes what the player's
/// own profiles load. The manager record of a mod the player already has is
/// never touched, a mod new to the player is recorded disabled, and a version
/// installed for a mod the player already had is seen only by server profiles
/// ([ServerProfiles]). Versions no profile pins any more are removed after
/// each join on their own, so the player cleans up only whole servers.
abstract interface class MultiplayerContentHost {
  /// Answers a join in [JoinStage.downloading]: fetches each package the
  /// plan downloads from the source the plan names, bounded by
  /// [ModRegistryFormat.maxPackageBytes] and the size the source states,
  /// checks its SHA-256 as it streams and its manifest against the trusted
  /// one, and keeps it in the package cache. Reports progress to
  /// [onProgress], in bytes across every package.
  ///
  /// Packages only the host serves come last, from [hostPackages], checked
  /// the same way, with a manifest that must name the mod and version the
  /// descriptor claims. They need developer mode, which this checks itself,
  /// and the player's acknowledgement
  /// ([JoinSessionState.hostServedAcknowledged]); without either, or without
  /// [hostPackages], the join ends as
  /// [JoinFailureCode.hostDownloadUnsupported] before anything is fetched.
  ///
  /// When the repository closes during the downloads, it stops them at once,
  /// as a cancel does, and answers [JoinCancelRequested], so the join ends as
  /// cancelled; the close does not wait for a transfer.
  Future<JoinEvent?> downloadJoinContent(
    GameInstall install,
    JoinSessionState state, {
    void Function(JoinDownloadProgressed progress)? onProgress,
    CancellationToken? cancellation,
    JoinHostPackageSource? hostPackages,
  });

  /// Answers a join in [JoinStage.installing]: installs every downloaded
  /// package into [install] as one change. A failure part way rolls back
  /// everything this join installed and says whether the rollback completed;
  /// a cancel before anything the game reads changed undoes it all
  /// ([JoinInstallUndone]). Reports to [onProgress] how many of the packages
  /// it installs are prepared: none once it has counted them, then one more
  /// as each is staged. A listener that throws never stops the install.
  /// Packages the host served install as registry ones do, from the
  /// manifest their archive holds, once it names the mod and version the
  /// descriptor claims, and only while developer mode is on and the player's
  /// acknowledgement stands.
  ///
  /// Nothing installs beside a running game: it writes its manager state
  /// when it quits, over what an install changed. A game this launcher
  /// started is closed only when [JoinSessionState.closeOwnedGameAcknowledged]
  /// says the consent covered it, and only once every package is staged and
  /// the install can no longer be cancelled, so a join that is refused or
  /// cancelled leaves it running. The launcher asks it to quit, as its Quit
  /// button would, and stops it only if it does not. The join goes on only
  /// when the game's next start loads its mods, read from the startup
  /// journal the game left: a game that recorded no clean exit, because it
  /// was stopped, or quit before its mods finished unloading, or had
  /// crashed, opens in safe mode, where a session is refused, so the install
  /// ends as [JoinFailureCode.installFailed] with nothing installed and says
  /// what to do. Otherwise a running game, or one this launcher did not
  /// start, ends the join as [JoinFailureCode.gameRunning].
  Future<JoinEvent?> installJoinContent(
    GameInstall install,
    JoinSessionState state, {
    void Function(JoinInstallProgressed progress)? onProgress,
    CancellationToken? cancellation,
  });

  /// Answers a join in [JoinStage.preparingProfile]: saves the plan's server
  /// profile, merged with the one an earlier join of the same server saved
  /// ([ServerProfiles.merge]). A failed save leaves the earlier one as it was.
  /// Once it is saved, the versions of server content no profile pins any
  /// more are removed from [install], unless the game runs or a launch or
  /// install holds the game's files just then; that tidying never fails the
  /// join.
  Future<JoinEvent?> prepareJoinProfile(
    GameInstall install,
    JoinSessionState state,
  );

  /// What a cleanup of [install]'s server content would remove: every server
  /// profile and the content only they need, or only the server profiles
  /// [serverProfileIds] names and the versions only they pin. Versions no
  /// server profile pins go in every plan. Throws [StateError] while the
  /// record of server content or the profiles cannot be read.
  Future<ServerContentCleanupPlan> planServerContentCleanup(
    GameInstall install, {
    Set<String>? serverProfileIds,
  });

  /// Applies exactly [plan] to [install], or refuses it: while the game runs,
  /// while a launch or install is using the game's files, and once anything
  /// the plan was made from has changed.
  Future<ServerContentCleanupResult> applyServerContentCleanup(
    GameInstall install,
    ServerContentCleanupPlan plan,
  );
}

abstract interface class DeveloperRepository {
  String get developerDataRoot;

  Future<DeveloperWorkspace> loadDeveloperWorkspace({String? projectPath});

  Future<DeveloperWorkspace> createModProject({
    required String parentDirectory,
    required String id,
    required String name,
    bool includeUnityCompanion = false,
    ModScaffoldOptions options = const ModScaffoldOptions(),
  });

  /// Lists the scaffoldable mod templates (`templates/mod/<id>/template.json` in the repo). Always includes at
  /// least the built-in `minimal` template, so scaffolding works in synthetic environments without a repo.
  Future<List<ModTemplateInfo>> listModTemplates();

  /// Reads the project's `topiaforge.mod.json`. Throws when the project or manifest is missing.
  Future<ModManifest> readModManifest(String projectPath);

  /// Overwrites the project's `topiaforge.mod.json` with [manifest] and returns its validation issues.
  Future<List<LauncherIssue>> updateModManifest(
    String projectPath,
    ModManifest manifest,
  );

  Future<DeveloperWorkspace> resolveDeveloperProject(
    String projectPath, {
    bool restore = true,
    bool includePrerelease = false,
  });

  Future<DeveloperDoctorReport> runDoctor({String? projectPath});

  /// Audits the developer toolchain (.NET, Node, Unity, Git) with versions, severities, and remediation.
  /// Independent of any project, so it works for a fresh machine. Consuming mods requires none of these.
  Future<EnvironmentReport> checkEnvironment();

  /// Performs safe auto-fixes (ensures data folders) and returns
  /// the post-fix environment plus an action log. Never installs SDKs. Shared by the CLI `setup` command and the
  /// launcher's Developer tab so both behave identically.
  Future<DeveloperSetupResult> runSetup();

  Future<ModManifest> checkPackage(String packagePath);

  Future<DeveloperProject> addProjectPackageSource(
    String projectPath,
    PackageSource source,
  );

  Future<DeveloperProject> addProjectDependency(
    String projectPath,
    ModDependency dependency,
  );

  Future<DeveloperProject> removeProjectDependency(
    String projectPath,
    String dependencyId,
  );

  Future<String> packProject(
    String projectPath, {
    String outputDir = '',
    String configuration = 'Release',
  });

  /// Lists the tracked developer projects (VCC-style registry, persisted to `developer_projects.json`).
  Future<List<RegisteredProject>> listProjects();

  /// Adds an existing project directory to the registry, sniffing its kind (mod / unity-world / unity-package).
  /// Throws if the directory is not a recognized project. Returns the updated project list.
  Future<List<RegisteredProject>> addExistingProject(String path);

  /// Removes a project from the registry (untrack only; never deletes files). Returns the updated list.
  Future<List<RegisteredProject>> removeProject(String path);

  /// Creates a new Unity authoring project from the bundled template (copies it and registers it).
  /// The VCC-style "new project from template" flow. Returns the updated project list.
  Future<List<RegisteredProject>> createUnityProject({
    required String parentDirectory,
    required String name,
    String template = 'world',
  });

  /// Records that a project was just opened (updates its lastOpened timestamp). Returns the updated list.
  Future<List<RegisteredProject>> touchProjectOpened(String path);

  /// Detects installed Unity editors via Unity Hub (detect-only; never installs Unity).
  Future<List<UnityEditor>> listUnityEditors();

  /// Opens [projectPath] in the exact TopiaForge Unity authoring editor. Throws
  /// when the project pin or installed editor does not match.
  Future<String> openProjectInUnity(String projectPath);

  /// Resolves a Unity project's `Packages/vpm-manifest.json` against the subscribed VPM listings; when [restore]
  /// is true, downloads + installs the resolved packages into `Packages/` and writes the locked versions back.
  /// Throws on blocking resolution issues (missing/unsatisfiable packages). Returns the resolved packages.
  Future<List<VpmResolvedPackage>> resolveUnityProject(
    String projectPath, {
    bool restore = true,
  });

  /// Adds (or updates) a VPM dependency in the project's manifest, then resolves + restores. Returns the result.
  Future<List<VpmResolvedPackage>> addUnityPackage(
    String projectPath,
    String id,
    String versionRange,
  );

  /// Removes a VPM dependency (manifest + lock + installed folder). Returns the re-resolved packages.
  Future<List<VpmResolvedPackage>> removeUnityPackage(
    String projectPath,
    String id,
  );

  /// The latest version of every package available across the subscribed VPM listings.
  Future<List<VpmPackageInfo>> listAvailableUnityPackages();

  /// The subscribed VPM repositories (the launcher's package listings).
  Future<List<PackageSource>> listUnityRepos();

  /// Subscribes to a VPM repository (a listing `index.json` location). Returns the updated repo list.
  Future<List<PackageSource>> addUnityRepo(String url, {String name});

  /// Unsubscribes from a VPM repository by id (built-in repos cannot be removed). Returns the updated list.
  Future<List<PackageSource>> removeUnityRepo(String id);

  /// Scaffolds a new VPM Unity package from the bundled package template (the package-maker). Returns its path.
  Future<String> createUnityPackage({
    required String parentDirectory,
    required String id,
    String name,
  });

  /// Reads the world-authoring pairing config (`topiaforge.world.json`) from a Unity project root, or null
  /// when the project has none.
  Future<WorldAuthoringConfig?> readWorldAuthoringConfig(
    String unityProjectPath,
  );

  /// Writes the world-authoring pairing config into a Unity project root. Returns what was written.
  Future<WorldAuthoringConfig> writeWorldAuthoringConfig(
    String unityProjectPath,
    WorldAuthoringConfig config,
  );

  /// Builds the paired world prefab into an AssetBundle by running the Unity editor headlessly
  /// (`-batchmode -executeMethod` against the world-companion package's builder) and verifies the bundle
  /// landed in the paired mod's `AssetBundles/` folder. [modPath]/[bundleName]/[unityExePath] override the
  /// config/auto-detected values. Never throws for build failures; inspect the result.
  Future<WorldBundleBuildResult> buildWorldBundle({
    required String unityProjectPath,
    String modPath = '',
    String bundleName = '',
    String unityExePath = '',
  });
}
