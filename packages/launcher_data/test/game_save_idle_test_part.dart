part of 'launcher_data_test.dart';

/// The repository of [_registerGameSaveLaunchTests]: its save is in a test
/// folder, and Party night's package is installed.
typedef _PrepareSaveRepository =
    Future<(LocalLauncherRepository, GameInstall)> Function({
      GameProcessCreator? creator,
      GameRunningProbe? probe,
      GameProcessLiveness? liveness,
      GameInstallDiscoveryService? discovery,
    });

/// Counts the launcher's looks for installs. Each one validates every
/// install it finds, hashes its game code, and may run and record its
/// compatibility check.
final class _CountedLooks implements GameInstallDiscoveryAdapter {
  int looks = 0;

  @override
  GameInstallDiscoverySource get source => GameInstallDiscoverySources.steam;

  @override
  Future<List<String>> discoverPaths() async {
    looks++;
    return const [];
  }
}

/// A game the tests start from the install at [root], and stop.
final class _TestGame {
  _TestGame(this.root);

  final String root;
  bool running = false;

  Future<LaunchProcessReceipt> start(GameProcessRequest request) async {
    running = true;
    final identity = LaunchProcessIdentity(
      pid: 703,
      startTimeUtc: DateTime.utc(2026, 11, 30),
      executablePath: GameLayout.resolve(root)!.executablePath,
      nativeStartToken: 'test-game',
    );
    return LaunchProcessReceipt(pid: identity.pid, identity: identity);
  }
}

/// Another install of the game beside [gameRoot], by its canonical path.
String _otherInstall(Directory gameRoot) {
  final other = Directory(p.join(gameRoot.parent.path, 'OtherInstall'))
    ..createSync();
  _createGame(other);
  return other.resolveSymbolicLinksSync();
}

/// Which installs keep the save's checks and restores waiting: the ones the
/// launcher knows, checked without looking for installs again.
void _registerGameSaveIdleTests({
  required _PrepareSaveRepository prepare,
  required Directory Function() dataRoot,
  required Directory Function() gameRoot,
  required File Function() save,
  required LauncherProfile modded,
}) {
  test('checks that no game runs without looking for installs', () async {
    final looks = _CountedLooks();
    final game = _TestGame(gameRoot().path);
    final (repo, install) = await prepare(
      creator: game.start,
      probe: (_) async => game.running,
      liveness: (_) async => game.running,
      discovery: GameInstallDiscoveryService(adapters: [looks]),
    );
    final exited = repo.launchActivities.firstWhere(
      (activity) => activity.processExited,
    );
    expect((await repo.launch(install, modded)).processStarted, isTrue);
    final before = looks.looks;
    save().writeAsStringSync('after');
    game.running = false;
    await exited.timeout(const Duration(seconds: 10));
    // The check after the exit records the change.
    final index = File(p.join(dataRoot().path, 'save-copies', 'index.json'));
    await _eventually(
      () async => index.readAsStringSync().contains('"lastChange"'),
    );
    final copy = (await repo.loadGameSaves(install)).copies.single;
    final restored = await repo.restoreGameSave(install, copy.id);
    expect(restored.restored, isTrue, reason: restored.message);
    expect(looks.looks, before);
  });

  test('the install the player selected counts too', () async {
    final otherPath = _otherInstall(gameRoot());
    final game = _TestGame(gameRoot().path);
    var runningThere = false;
    final (repo, install) = await prepare(
      creator: game.start,
      probe: (known) async =>
          p.equals(known.path, otherPath) ? runningThere : game.running,
      liveness: (_) async => game.running,
    );
    expect((await repo.launch(install, modded)).processStarted, isTrue);
    game.running = false;
    // The player selects the other install, and starts its game from Steam.
    await repo.selectGameDirectory(otherPath);
    runningThere = true;
    final copy = (await repo.loadGameSaves(install)).copies.single;
    final waiting = await repo.restoreGameSave(install, copy.id);
    expect(waiting.outcome, GameSaveRestoreOutcome.gameRunning);

    runningThere = false;
    final restored = await repo.restoreGameSave(install, copy.id);
    expect(restored.restored, isTrue, reason: restored.message);
  });
}
