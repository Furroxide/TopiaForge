part of 'launcher_data_test.dart';

/// The save-copy record the launch staged for the game, if any.
SaveCopyRecord? _stagedSaveCopy(Directory gameRoot) {
  final staging = Directory(
    p.join(gameRoot.path, 'BepInEx', 'TopiaForge', 'staging'),
  );
  final records = [
    for (final entry in staging.listSync())
      if (entry is File && p.basename(entry.path).startsWith('save-copy-'))
        entry,
  ];
  return records.isEmpty
      ? null
      : SaveCopyRecord.fromJson(jsonDecode(records.single.readAsStringSync()));
}

/// What the game writes once it reaches the main menu it was launched to.
void _acknowledgeMainMenu(Directory gameRoot, String requestId) =>
    File(
      p.join(
        gameRoot.path,
        'BepInEx',
        'TopiaForge',
        'staging',
        'launch-outcome-${LaunchStorageKeys.request(requestId)}.json',
      ),
    ).writeAsStringSync(
      jsonEncode(
        LaunchOutcome(
          kind: 'launch',
          requestId: requestId,
          command: 'main-menu',
          sequence: 1,
          phase: 'idle',
          status: 'succeeded',
        ).toJson(),
      ),
    );

bool _launchRequestStaged(Directory gameRoot) {
  final staging = Directory(
    p.join(gameRoot.path, 'BepInEx', 'TopiaForge', 'staging'),
  );
  return staging.existsSync() &&
      staging.listSync().any(
        (entry) => p.basename(entry.path).startsWith('launch-profile-'),
      );
}

Future<void> _eventually(Future<bool> Function() done) async {
  final deadline = DateTime.now().add(const Duration(seconds: 10));
  while (!await done()) {
    expect(DateTime.now().isBefore(deadline), isTrue, reason: 'timed out');
    await Future<void>.delayed(const Duration(milliseconds: 50));
  }
}

/// Observes the exit writer's receipt without settling exits or recovering
/// backups. Both callers keep their existing deadlines while a Windows writer
/// holds the index, or the index is absent between its rename steps.
bool _saveChangePersisted(File index) {
  try {
    return index.readAsStringSync().contains('"lastChange"');
  } on FileSystemException catch (error) {
    if (Platform.isWindows && error.osError?.errorCode == 32) return false;
    if (error is PathNotFoundException &&
        error.osError?.errorCode == 2 &&
        index.parent.existsSync()) {
      return false;
    }
    rethrow;
  }
}

/// The save is per user: a game from another install the launcher knows
/// writes it too, so nothing is checked or restored while it runs.
Future<void> _otherInstallWaits({
  required _PrepareSaveRepository prepare,
  required Directory gameRoot,
  required File save,
  required LauncherProfile modded,
}) async {
  final otherPath = _otherInstall(gameRoot);
  var runningHere = false;
  var runningThere = false;
  final (repo, install) = await prepare(
    creator: (request) async {
      runningHere = true;
      final identity = LaunchProcessIdentity(
        pid: 701,
        startTimeUtc: DateTime.utc(2026, 11, 30),
        executablePath: GameLayout.resolve(gameRoot.path)!.executablePath,
        nativeStartToken: 'here',
      );
      return LaunchProcessReceipt(pid: identity.pid, identity: identity);
    },
    probe: (known) async =>
        p.equals(known.path, otherPath) ? runningThere : runningHere,
    liveness: (_) async => runningHere,
    discovery: GameInstallDiscoveryService(
      adapters: [
        FixedGameInstallDiscoveryAdapter(
          path: otherPath,
          source: GameInstallDiscoverySources.steam,
        ),
      ],
    ),
  );
  // The launcher found the other install when it looked for installs.
  await repo.discoverGameInstalls();
  final exited = repo.launchActivities.firstWhere(
    (activity) => activity.processExited,
  );
  await repo.launch(install, modded);
  save.writeAsStringSync('after');
  runningThere = true;
  runningHere = false;
  await exited.timeout(const Duration(seconds: 10));
  final waiting = await repo.loadGameSaves(install);
  expect(waiting.lastChange, isNull, reason: 'the other game may write it');
  final refused = await repo.restoreGameSave(install, waiting.copies.single.id);
  expect(refused.outcome, GameSaveRestoreOutcome.gameRunning);
  expect(save.readAsStringSync(), 'after');

  runningThere = false;
  final settled = await repo.loadGameSaves(install);
  expect(settled.lastChange?.mods, ['gravity.gun']);
  final restored = await repo.restoreGameSave(install, settled.copies.last.id);
  expect(restored.restored, isTrue, reason: restored.message);
  expect(save.readAsStringSync(), 'before');
}

void _registerGameSaveLaunchTests({
  required Directory Function() dataRoot,
  required Directory Function() repositoryRoot,
  required Directory Function() gameRoot,
}) {
  group("Robotopia's save before a modded launch", () {
    late Directory gameData;
    late File save;
    late bool running;
    SaveCopyRecord? stagedAtStart;

    setUp(() {
      gameData = Directory(p.join(gameRoot().parent.path, 'game-data'))
        ..createSync();
      save = File(p.join(gameData.path, GameSaveLocation.fileName))
        ..writeAsStringSync('before');
      running = false;
      stagedAtStart = null;
    });

    Future<(LocalLauncherRepository, GameInstall)> prepare({
      GameProcessCreator? creator,
      GameRunningProbe? probe,
      GameProcessLiveness? liveness,
      GameInstallDiscoveryService? discovery,
    }) async {
      final (repo, install) = await _prepareProfileLaunchRepository(
        dataRoot: dataRoot(),
        repositoryRoot: repositoryRoot(),
        gameRoot: gameRoot(),
        gameSave: GameSaveLocation(gameData.path),
        creator:
            creator ??
            (request) async {
              stagedAtStart = _stagedSaveCopy(gameRoot());
              running = true;
              final identity = LaunchProcessIdentity(
                pid: 700,
                startTimeUtc: DateTime.utc(2026, 11, 30),
                executablePath: GameLayout.resolve(
                  gameRoot().path,
                )!.executablePath,
                nativeStartToken: 'save-run',
              );
              return LaunchProcessReceipt(
                pid: identity.pid,
                identity: identity,
              );
            },
        probe: probe ?? (_) async => running,
        liveness: liveness ?? (_) async => running,
        discovery: discovery,
      );
      // An undeclared package changes Robotopia's own modes until its author
      // says otherwise.
      await repo.installPackage(
        _createPackage(
          gameRoot().parent,
          id: 'gravity.gun',
          version: '1.0.0',
        ).path,
        install,
      );
      return (repo, install);
    }

    const modded = LauncherProfile(
      id: 'party',
      name: 'Party night',
      enabledMods: {'gravity.gun'},
    );

    test(
      'copies the save and tells the game before its process starts',
      () async {
        final (repo, install) = await prepare();
        final result = await repo.launch(install, modded);
        expect(result.processStarted, isTrue, reason: result.message);
        expect(stagedAtStart?.status, SaveCopyStatus.copied);
        expect(stagedAtStart?.requestId, result.requestId);
        final saves = await repo.loadGameSaves(install);
        final copy = saves.copies.single;
        expect(stagedAtStart?.copiedAt, copy.copiedAt);
        expect(copy.profileId, 'party');
        expect(copy.mods, ['gravity.gun']);
        expect(save.readAsStringSync(), 'before');
      },
    );

    test(
      'a run that changed the save is recorded when its process exits',
      () async {
        final (repo, install) = await prepare();
        final acknowledged = repo.launchActivities.firstWhere(
          (activity) => activity.launchOutcome != null,
        );
        final exited = repo.launchActivities.firstWhere(
          (activity) => activity.processExited,
        );
        final result = await repo.launch(install, modded);
        expect(result.processStarted, isTrue, reason: result.message);
        // The game reached the main menu, so its launch outcome is in long
        // before the player quits.
        _acknowledgeMainMenu(gameRoot(), result.requestId!);
        await acknowledged.timeout(const Duration(seconds: 10));
        save.writeAsStringSync('after');
        running = false;
        final exit = await exited.timeout(const Duration(seconds: 10));
        expect(exit.launchOutcome?.status, 'succeeded');
        final index = File(
          p.join(dataRoot().path, 'save-copies', 'index.json'),
        );
        final deadline = DateTime.now().add(const Duration(seconds: 10));
        while (!_saveChangePersisted(index)) {
          expect(DateTime.now().isBefore(deadline), isTrue);
          await Future<void>.delayed(const Duration(milliseconds: 50));
        }
        final change = (await repo.loadGameSaves(install)).lastChange!;
        expect(change.mods, ['gravity.gun']);
        expect(change.profileId, 'party');
      },
    );

    test('a launch whose process cannot start takes its record back', () async {
      final (repo, install) = await prepare(
        creator: (request) async {
          stagedAtStart = _stagedSaveCopy(gameRoot());
          throw StateError('the process was refused');
        },
      );
      final result = await repo.launch(install, modded);
      expect(result.started, isFalse, reason: result.message);
      expect(
        stagedAtStart?.status,
        SaveCopyStatus.copied,
        reason: 'the record is staged before the process is created',
      );
      expect(
        _stagedSaveCopy(gameRoot()),
        isNull,
        reason: 'no game will take it, so it must not stay in staging',
      );
      expect(save.readAsStringSync(), 'before');
      // A later run without mods changes the save: that launch never ran,
      // so the change is not put down to its mods.
      save.writeAsStringSync('safe run');
      expect((await repo.loadGameSaves(install)).lastChange, isNull);
    });

    test('a launch stopped before its process takes its record back', () async {
      late LocalLauncherRepository repo;
      var stopping = false;
      final (prepared, install) = await prepare(
        // The second look comes once the launch request is staged: the
        // launcher closes then, so the launch stops before its process.
        probe: (_) async {
          if (stopping && _launchRequestStaged(gameRoot())) {
            stopping = false;
            unawaited(repo.dispose());
          }
          return running;
        },
      );
      repo = prepared;
      stopping = true;
      final result = await repo.launch(install, modded);
      expect(result.started, isFalse);
      expect(result.message, contains('stopped before process creation'));
      expect(_stagedSaveCopy(gameRoot()), isNull);
      final index = File(p.join(dataRoot().path, 'save-copies', 'index.json'));
      expect(
        (jsonDecode(index.readAsStringSync()) as Map)['pending'],
        isEmpty,
        reason: 'a launch that never ran is not checked later',
      );
    });

    test('a Safe Mode launch checks an earlier modded run first', () async {
      final (repo, install) = await prepare(
        // Without a process identity the launcher cannot see that game exit.
        creator: (request) async {
          running = true;
          return const LaunchProcessReceipt(pid: 700);
        },
      );
      expect((await repo.launch(install, modded)).processStarted, isTrue);
      running = false;
      final safe = modded.copyWith(
        launchSettings: const LaunchSettings(safeMode: true),
      );
      expect((await repo.launch(install, safe)).processStarted, isTrue);
      // The Safe Mode run is what changes the save.
      save.writeAsStringSync('safe run');
      running = false;
      expect((await repo.loadGameSaves(install)).lastChange, isNull);
    });

    test('a look while the game runs never puts a change down to it', () async {
      final (repo, install) = await prepare();
      final exited = repo.launchActivities.firstWhere(
        (activity) => activity.processExited,
      );
      await repo.launch(install, modded);
      save.writeAsStringSync('after');
      expect((await repo.loadGameSaves(install)).lastChange, isNull);
      running = false;
      await exited.timeout(const Duration(seconds: 10));
      await _eventually(
        () async => (await repo.loadGameSaves(install)).lastChange != null,
      );
    });

    test('a game from another install keeps checks and restores waiting', () {
      return _otherInstallWaits(
        prepare: prepare,
        gameRoot: gameRoot(),
        save: save,
        modded: modded,
      );
    });

    _registerGameSaveIdleTests(
      prepare: prepare,
      dataRoot: dataRoot,
      gameRoot: gameRoot,
      save: () => save,
      modded: modded,
    );

    test('a restore waits while a launch holds the game', () async {
      final (repo, install) = await prepare();
      await repo.launch(install, modded);
      running = false;
      save.writeAsStringSync('after');
      final copy = (await repo.loadGameSaves(install)).copies.single;
      final lease = await LaunchStagingStore(install.path).acquireLaunchLease();
      expect(lease, isNotNull);
      final refused = await repo.restoreGameSave(install, copy.id);
      expect(refused.outcome, GameSaveRestoreOutcome.busy);
      expect(save.readAsStringSync(), 'after');
      await lease!.release();
      expect((await repo.restoreGameSave(install, copy.id)).restored, isTrue);
      expect(save.readAsStringSync(), 'before');
    });

    test("a failed copy is logged without the player's folders", () async {
      save.deleteSync();
      Directory(save.path).createSync();
      final (repo, install) = await prepare();
      final result = await repo.launch(install, modded);
      expect(result.processStarted, isTrue, reason: result.message);
      expect(stagedAtStart?.status, SaveCopyStatus.failed);
      final logged = File(repo.launcherLogPath)
          .readAsLinesSync()
          .where((line) => line.contains('Robotopia save copy for request'))
          .single;
      final home =
          Platform.environment['USERPROFILE'] ??
          Platform.environment['HOME'] ??
          '';
      for (final folder in [
        gameData.path,
        dataRoot().path,
        gameRoot().path,
        if (home.isNotEmpty) home,
      ]) {
        expect(logged.toLowerCase(), isNot(contains(folder.toLowerCase())));
      }
      expect(logged, contains('%GAME_SAVE%'));
    });

    test('says copies are off for a profile that turned them off', () async {
      final (repo, install) = await prepare();
      final result = await repo.launch(
        install,
        modded.copyWith(
          launchSettings: const LaunchSettings(copySaveBeforeLaunch: false),
        ),
      );
      expect(result.processStarted, isTrue, reason: result.message);
      expect(stagedAtStart?.status, SaveCopyStatus.off);
      expect((await repo.loadGameSaves(install)).copies, isEmpty);
    });

    for (final (name, profile) in [
      (
        'Safe Mode',
        modded.copyWith(launchSettings: const LaunchSettings(safeMode: true)),
      ),
      (
        'a profile without mods',
        const LauncherProfile(id: 'bare', name: 'Bare'),
      ),
    ]) {
      test('$name writes no record and copies nothing', () async {
        final (repo, install) = await prepare();
        final result = await repo.launch(install, profile);
        expect(result.processStarted, isTrue, reason: result.message);
        expect(stagedAtStart, isNull);
        expect(_stagedSaveCopy(gameRoot()), isNull);
        expect(
          Directory(p.join(dataRoot().path, 'save-copies')).existsSync(),
          isFalse,
        );
      });
    }

    test('a copy goes back only while the game is closed', () async {
      final (repo, install) = await prepare();
      await repo.launch(install, modded);
      save.writeAsStringSync('after');
      final copy = (await repo.loadGameSaves(install)).copies.single;
      final refused = await repo.restoreGameSave(install, copy.id);
      expect(refused.outcome, GameSaveRestoreOutcome.gameRunning);
      expect(save.readAsStringSync(), 'after');
      running = false;
      final restored = await repo.restoreGameSave(install, copy.id);
      expect(restored.restored, isTrue, reason: restored.message);
      expect(save.readAsStringSync(), 'before');
    });
  });
}
