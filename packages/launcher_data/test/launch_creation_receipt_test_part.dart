part of 'launcher_data_test.dart';

void _registerLaunchCreationReceiptTests({
  required Directory Function() dataRoot,
  required Directory Function() repositoryRoot,
  required Directory Function() gameRoot,
}) {
  group('V4 creation receipt authority', () {
    test(
      'creator receipt alone owns restart and never consults later PID lookup',
      () async {
        var running = false;
        var starts = 0;
        var lookups = 0;
        final stopped = <LaunchProcessIdentity>[];
        final identities = <LaunchProcessIdentity>[];
        final (repo, install) = await _prepareProfileLaunchRepository(
          dataRoot: dataRoot(),
          repositoryRoot: repositoryRoot(),
          gameRoot: gameRoot(),
          creator: (request) async {
            running = true;
            final identity = LaunchProcessIdentity(
              pid: 600 + ++starts,
              startTimeUtc: DateTime.utc(2026, 9, 7, 0, starts),
              executablePath: GameLayout.resolve(
                gameRoot().path,
              )!.executablePath,
              nativeStartToken: 'created:$starts',
            );
            identities.add(identity);
            return LaunchProcessReceipt(pid: identity.pid, identity: identity);
          },
          identityReader: (_, path) async {
            lookups++;
            return LaunchProcessIdentity(
              pid: 999,
              startTimeUtc: DateTime.utc(2026),
              executablePath: path,
              nativeStartToken: 'replacement',
            );
          },
          probe: (_) async => running,
          liveness: (_) async => running,
          stopper: (identity) async {
            stopped.add(identity);
            running = false;
            return true;
          },
        );
        const profile = LauncherProfile(id: 'menu', name: 'Menu');
        final first = await repo.launch(install, profile);
        expect(first.processStarted, isTrue, reason: first.message);
        expect(first.process, same(identities.single));
        expect(first.latestActivity!.process, same(first.process));
        final second = await repo.restart(install, profile);
        expect(second.processStarted, isTrue, reason: second.message);
        expect(stopped.single, same(first.process));
        expect(second.process, same(identities.last));
        expect(second.process, isNot(same(first.process)));
        expect(lookups, 0);
      },
    );

    for (final flaw in [
      'missing',
      'wrong-pid',
      'wrong-image',
      'local-time',
      'missing-token',
    ]) {
      test(
        '$flaw creation identity stays unowned even when a later PID lookup would succeed',
        () async {
          var running = false;
          var lookups = 0;
          var stops = 0;
          final (repo, install) = await _prepareProfileLaunchRepository(
            dataRoot: dataRoot(),
            repositoryRoot: repositoryRoot(),
            gameRoot: gameRoot(),
            creator: (request) async {
              running = true;
              final image = GameLayout.resolve(gameRoot().path)!.executablePath;
              return LaunchProcessReceipt(
                pid: 620,
                identity: flaw == 'missing'
                    ? null
                    : LaunchProcessIdentity(
                        pid: flaw == 'wrong-pid' ? 621 : 620,
                        startTimeUtc: flaw == 'local-time'
                            ? DateTime(2026)
                            : DateTime.utc(2026),
                        executablePath: flaw == 'wrong-image'
                            ? p.join(gameRoot().path, 'unrelated.exe')
                            : image,
                        nativeStartToken: flaw == 'missing-token'
                            ? ''
                            : 'created:620',
                      ),
              );
            },
            identityReader: (pid, path) async {
              lookups++;
              return LaunchProcessIdentity(
                pid: pid,
                startTimeUtc: DateTime.utc(2026),
                executablePath: path,
                nativeStartToken: 'later:620',
              );
            },
            probe: (_) async => running,
            liveness: (_) async => true,
            stopper: (_) async {
              stops++;
              running = false;
              return true;
            },
          );
          const profile = LauncherProfile(id: 'menu', name: 'Menu');
          final first = await repo.launch(install, profile);
          expect(first.processStarted, isTrue, reason: first.message);
          expect(first.processId, 620);
          expect(first.process, isNull);
          expect(first.latestActivity!.unconfirmed, isTrue);
          expect(first.latestActivity!.sessionStarted, isFalse);
          final restart = await repo.restart(install, profile);
          expect(restart.processStarted, isFalse);
          expect(restart.message, contains('not owned'));
          expect(stops, 0);
          expect(lookups, 0);
          expect(running, isTrue);
        },
      );
    }

    test('creator and legacy starter hooks are mutually exclusive', () {
      expect(
        () => LocalLauncherRepository(
          dataRoot: dataRoot().path,
          repositoryRoot: repositoryRoot().path,
          gameProcessCreator: (_) async => const LaunchProcessReceipt(pid: 630),
          gameProcessStarter: (_) async => 631,
        ),
        throwsArgumentError,
      );
    });
  });
  _registerGameSaveLaunchTests(
    dataRoot: dataRoot,
    repositoryRoot: repositoryRoot,
    gameRoot: gameRoot,
  );
}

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
        probe: (_) async => running,
        liveness: (_) async => running,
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
        final exited = repo.launchActivities.firstWhere(
          (activity) => activity.processExited,
        );
        final result = await repo.launch(install, modded);
        expect(result.processStarted, isTrue, reason: result.message);
        save.writeAsStringSync('after');
        running = false;
        await exited.timeout(const Duration(seconds: 10));
        final index = File(
          p.join(dataRoot().path, 'save-copies', 'index.json'),
        );
        final deadline = DateTime.now().add(const Duration(seconds: 10));
        while (!index.readAsStringSync().contains('"lastChange"')) {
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
