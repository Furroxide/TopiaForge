part of 'front_door_test.dart';

/// A launcher repository for the front-door screens: installed mods, the
/// player's profiles, and previews built by the real preview builder, so
/// every decision on screen comes from the packages the launch would load.
/// It keeps copies of Robotopia's save as [saves] says, starts launch
/// `request-<n>` for the n-th launch, and holds [relaunch] for the game.
class _FrontDoorRepository
    implements
        LauncherRepository,
        GameSaveRepository,
        RelaunchRequestRepository {
  _FrontDoorRepository({
    List<InstalledMod> mods = const [],
    List<LauncherProfile>? profiles,
    String selectedProfileId = 'default',
  }) : snapshot = LauncherSnapshot(
         gameInstall: const GameInstall(
           path: r'C:\Games\Robotopia',
           executablePath: r'C:\Games\Robotopia\Robotopia.exe',
           bepInExStatus: ComponentState.ready,
           loaderStatus: ComponentState.ready,
         ),
         profiles: profiles ?? [LauncherProfile.defaultProfile()],
         selectedProfileId: selectedProfileId,
         installedMods: mods,
         registryMods: const [],
         packageSources: const [],
         recentLog: '',
         launcherUpdates: const LauncherUpdateSettings(enabled: false),
       );

  LauncherSnapshot snapshot;
  final activities = StreamController<LaunchActivity>.broadcast(sync: true);
  final launched = <LauncherProfile>[];
  final _receipts = <String, LaunchActivity>{};

  /// Holds the next launch until completed.
  Completer<void>? launchGate;

  /// Refuses the next launch, as a running game makes the launcher do; a
  /// refused launch starts nothing, so it is not in [launched].
  var refuseNext = false;
  var refused = 0;

  /// What Restart without mods left for the launcher, until it is taken.
  RelaunchRequest? relaunch;
  final taken = <String>[];

  @override
  String get dataRoot => 'front-door-data';

  @override
  Stream<LaunchActivity> get launchActivities => activities.stream;

  @override
  Future<LauncherSnapshot> loadSnapshot() async => snapshot;

  @override
  Future<LaunchPreview> previewLaunch(
    GameInstall install,
    LauncherProfile profile, {
    LaunchSelection? selectionOverride,
  }) async {
    final safe = profile.launchSettings.safeMode;
    final loads = [
      for (final mod in snapshot.installedMods)
        if (!safe &&
            (profile.inheritManagerModState
                ? mod.enabled
                : profile.enabledMods.contains(mod.id)))
          mod,
    ];
    ResolvedPackage package(InstalledMod mod) => ResolvedPackage(
      id: mod.id,
      version: mod.version,
      manifest: mod.manifest!,
    );
    return LaunchPreviewBuilder.build(
      profile: EffectiveProfile(
        profileId: profile.id,
        revision: profile.revision,
        packages: loads.map(package),
        disabledPackages: snapshot.installedMods
            .where((mod) => !loads.contains(mod))
            .map(package),
      ),
      installIdentity: install.path,
      requestedSelection: selectionOverride ?? profile.launchSelection,
      safeMode: safe,
    );
  }

  @override
  Future<List<LauncherProfile>> saveProfiles(
    List<LauncherProfile> profiles,
    String selectedProfileId,
  ) async {
    final saved = [
      for (final profile in profiles)
        snapshot.profiles.any(
              (old) =>
                  old.id == profile.id &&
                  jsonEncode(old.toJson()) == jsonEncode(profile.toJson()),
            )
            ? profile
            : profile.copyWith(revision: profile.revision + 1),
    ];
    snapshot = LauncherSnapshot(
      gameInstall: snapshot.gameInstall,
      profiles: saved,
      selectedProfileId: selectedProfileId,
      installedMods: snapshot.installedMods,
      registryMods: snapshot.registryMods,
      packageSources: snapshot.packageSources,
      recentLog: snapshot.recentLog,
      launcherUpdates: snapshot.launcherUpdates,
    );
    return saved;
  }

  @override
  Future<LaunchResult> launch(
    GameInstall install,
    LauncherProfile profile, {
    LaunchSelection? selectionOverride,
  }) async {
    if (refuseNext) {
      refuseNext = false;
      refused++;
      return const LaunchResult(
        started: false,
        message: 'TopiaForge is Busy: this install has a running process.',
      );
    }
    launched.add(profile);
    await launchGate?.future;
    final receipt = LaunchActivity(
      requestId: 'request-${launched.length}',
      profileId: profile.id,
      profileRevision: profile.revision,
      installIdentity: install.path,
      packageDigest: 'fixture-digest',
      command: 'main-menu',
      unconfirmed: true,
    );
    _receipts[receipt.requestId] = receipt;
    return LaunchResult(
      started: true,
      message: 'Launched TopiaForge.',
      requestId: receipt.requestId,
      latestActivity: receipt,
    );
  }

  /// The game [requestId] started reaches the main menu it was launched to,
  /// as it reports long before the player can quit.
  void acknowledge(String requestId) => activities.add(
    _receipts[requestId] = _receipts[requestId]!.applyOutcome(
      LaunchOutcome(
        kind: 'launch',
        requestId: requestId,
        command: 'main-menu',
        sequence: 1,
        phase: 'idle',
        status: 'succeeded',
      ),
    ),
  );

  /// The game [requestId] started quits.
  void exit(String requestId) =>
      activities.add(_receipts[requestId]!.copyWith(processExited: true));

  @override
  Future<RelaunchRequest?> takeRelaunchRequest(
    GameInstall install,
    String requestId,
  ) async {
    taken.add(requestId);
    final request = relaunch;
    if (request?.requestId != requestId) return null;
    relaunch = null;
    return request;
  }

  GameSaves saves = GameSaves();
  final restored = <String>[];
  var dismissed = 0;
  GameSaveRestore? restoreAnswer;

  /// Thrown by the next restore or dismiss, as an unreadable record would.
  Object? failure;

  @override
  Future<GameSaves> loadGameSaves(GameInstall install) async => saves;

  @override
  Future<GameSaveRestore> restoreGameSave(
    GameInstall install,
    String copyId,
  ) async {
    restored.add(copyId);
    if (failure case final error?) throw error;
    return restoreAnswer ??
        GameSaveRestore(
          GameSaveRestoreOutcome.restored,
          'Your Robotopia save is back as it was in the copy you chose.',
          saves: GameSaves(copies: saves.copies),
        );
  }

  @override
  Future<GameSaves> dismissGameSaveChange() async {
    dismissed++;
    if (failure case final error?) throw error;
    return saves = GameSaves(copies: saves.copies);
  }

  @override
  Future<void> dispose() => activities.close();

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

/// Home stacks the hero, the rows under it and the profile cards; a tall
/// window keeps every one of them on screen.
Future<void> _pumpLauncher(
  WidgetTester tester,
  LauncherRepository repository,
) async {
  tester.view.physicalSize = const Size(1280, 2200);
  tester.view.devicePixelRatio = 1.0;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(TopiaForgeLauncherApp(repository: repository));
  await tester.pumpAndSettle();
}

Future<void> _openSection(WidgetTester tester, String label) async {
  await tester.tap(
    find.descendant(
      of: find.byType(NavigationRail),
      matching: find.text(label),
    ),
  );
  await tester.pumpAndSettle();
}

InstalledMod _mod(
  String id,
  String name, {
  String nativeModes = '',
  ModContributions? contributions,
  bool enabled = true,
}) {
  final manifest = ModManifest(
    schemaVersion: 6,
    id: id,
    name: name,
    version: '1.0.0',
    author: const ModAuthor(name: 'Sam'),
    entryAssembly: 'Fixture.dll',
    entryType: 'Fixture.Entry',
    nativeModes: nativeModes,
    // Games, worlds and gamemodes are world content the package owns.
    capabilities: contributions == null ? const [] : const ['world-service'],
    contributions: contributions,
  );
  return InstalledMod(
    id: id,
    name: name,
    version: manifest.version,
    enabled: enabled,
    restartRequired: false,
    uninstallPending: false,
    packagePath: r'C:\Games\Robotopia\BepInEx\TopiaForge',
    manifest: manifest,
  );
}

InstalledMod _gravityGun() =>
    _mod('example.gravitygun', 'Gravity Gun', nativeModes: 'modified');

InstalledMod _oppositeDay() =>
    _mod('example.oppositeday', 'Opposite Day', nativeModes: 'modified');

InstalledMod _strict() =>
    _mod('example.strict', 'Strict Mod', nativeModes: 'unsupported');

// Unaffected by declaration: only games in their own sessions are inferred
// unaffected; every other undeclared package counts as changing the modes.
InstalledMod _performance() =>
    _mod('example.performance', 'Performance', nativeModes: 'unaffected');

const _gamesPackage = 'example.games';
const _zombiesTarget = '$_gamesPackage.zombies';

/// One package with its own games: Zombies and, with [freePlay], Free Play.
InstalledMod _games({bool freePlay = false}) {
  ModLaunchTargetDeclaration target(String id, String title) =>
      ModLaunchTargetDeclaration(
        id: id,
        title: title,
        gamemode: '$_gamesPackage.survival',
        world: const ModWorldPolicy(
          policy: 'fixed',
          defaultWorldId: '$_gamesPackage.arena',
        ),
        transition: 'auto',
      );
  return _mod(
    _gamesPackage,
    'Zombies',
    contributions: ModContributions(
      worlds: const [
        ModWorldDeclaration(
          id: '$_gamesPackage.arena',
          name: 'Arena',
          content: ModWorldContent(
            kind: 'game-scene',
            sceneName: 'FixtureScene',
          ),
          transitions: [
            ModTransitions.additiveArena,
            ModTransitions.sceneReplacement,
          ],
          spawn: ModSpawnPolicy(kind: 'provider-default'),
        ),
      ],
      gamemodes: const [
        ModGamemodeDeclaration(
          id: '$_gamesPackage.survival',
          name: 'Survival',
          implementation: ModImplementationBinding(type: 'Fixture.Gamemode'),
          sceneChangePolicy: 'end-session',
        ),
      ],
      launchTargets: [
        target(_zombiesTarget, 'Zombies'),
        if (freePlay) target('$_gamesPackage.freeplay', 'Free Play'),
      ],
    ),
  );
}

LauncherProfile _profile(
  String id,
  String name, {
  Set<String> mods = const {},
  bool safeMode = false,
  LaunchSelection? selection,
}) => LauncherProfile(
  id: id,
  name: name,
  enabledMods: mods,
  launchSettings: LaunchSettings(safeMode: safeMode),
  launchSelection: selection,
);
