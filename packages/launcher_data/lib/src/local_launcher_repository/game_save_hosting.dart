part of '../local_launcher_repository.dart';

/// [GameSaveRepository] for [LocalLauncherRepository], and the launch path's
/// part in it: every launch through [_startGame] whose mods change
/// Robotopia's own modes copies the save before its process is created and
/// stages a [SaveCopyRecord] for the game, so the desktop launcher and
/// `topiaforge launch` behave the same. The change a modded run made is
/// checked when its process exits, or on the next look or launch, and only
/// while no game that can write the save runs: the save is per user, so
/// every copy of the game writes the same file.
mixin _GameSaveHosting implements GameSaveRepository {
  LocalLauncherRepository get _host => this as LocalLauncherRepository;

  late final GameSaveCopies _gameSaveCopies = GameSaveCopies(
    location: _host._gameSaveLocation,
    folder: p.join(_host._dataRoot.path, GameSaveCopies.folderName),
  );

  /// The installs this launcher found when it last looked for installs. A
  /// check that no game runs takes them as they are: looking again validates
  /// every install, hashes its game code, and may run and record its
  /// compatibility check.
  List<GameInstall> _foundInstalls = const [];

  /// The installs this launcher started a game from whose exit it has not
  /// seen, by install identity, with the request that started the game.
  final Map<String, ({String requestId, GameInstall install})>
  _startedInstalls = {};

  @override
  Future<GameSaves> loadGameSaves(GameInstall install) =>
      _host._tracked(() async {
        final copies = _gameSaveCopies;
        if (copies.location.supported && await copies.hasUnsettledLaunches()) {
          try {
            await _whileGameIdle(install, copies.settleUnseenExits);
          } on Object catch (error) {
            await _host._appendLauncherLogBestEffort(
              'Robotopia save check failed: ${_loggable(error, install)}',
            );
          }
        }
        return copies.read();
      });

  @override
  Future<GameSaveRestore> restoreGameSave(GameInstall install, String copyId) =>
      _host._tracked(() async {
        final GameSaveRestore? restore;
        final GameSaveRestoreOutcome? refusal;
        try {
          (restore, refusal) = await _whileGameIdle(
            install,
            () => _gameSaveCopies.restore(copyId),
          );
        } on Object catch (error) {
          await _host._appendLauncherLogBestEffort(
            'Robotopia save restore failed: ${_loggable(error, install)}',
          );
          return GameSaveRestore(
            GameSaveRestoreOutcome.failed,
            'TopiaForge could not check that the game is closed, so your '
            'Robotopia save was not changed. Try again in a moment.',
            saves: await _gameSaveCopies.read(),
          );
        }
        return restore ??
            GameSaveRestore(
              refusal!,
              refusal == GameSaveRestoreOutcome.gameRunning
                  ? 'Close Robotopia, then put the copy back. Your save was '
                        'not changed.'
                  : 'A launch or install is using the game just now. Wait '
                        'for it to finish, then put the copy back. Your save '
                        'was not changed.',
              saves: await _gameSaveCopies.read(),
            );
      });

  @override
  Future<GameSaves> dismissGameSaveChange() =>
      _host._tracked(_gameSaveCopies.dismissChange);

  /// Runs [action] while this launcher admits no launch for [install], no
  /// launcher or CLI holds its launch lease, and no game that can write the
  /// save runs ([_anyGameRunning]), so nothing can start the game or write
  /// the save meanwhile. Otherwise says why not.
  Future<(T?, GameSaveRestoreOutcome?)> _whileGameIdle<T>(
    GameInstall install,
    Future<T> Function() action,
  ) async {
    final host = _host;
    final identity = host._launchInstallIdentity(install);
    if (!host._launchAdmissions.add(identity)) {
      return (null, GameSaveRestoreOutcome.busy);
    }
    LaunchStagingLease? lease;
    try {
      lease = await LaunchStagingStore(install.path).acquireLaunchLease();
      if (lease == null) return (null, GameSaveRestoreOutcome.busy);
      if (await _anyGameRunning(install)) {
        return (null, GameSaveRestoreOutcome.gameRunning);
      }
      return (await action(), null);
    } finally {
      try {
        await lease?.release();
      } on FileSystemException catch (error) {
        // The game may already have been restored. Do not turn a release
        // error into a claim that the save was left untouched.
        await host._appendLauncherLogBestEffort(
          'Save check lease release failed: ${_loggable(error, install)}',
        );
      } finally {
        host._launchAdmissions.remove(identity);
      }
    }
  }

  /// [error] for the launcher log, without the folders that name the
  /// player: TopiaForge's data folder, the game's save folder, the game's
  /// install and the user's home, through the launcher's redaction.
  String _loggable(Object error, [GameInstall? install]) {
    var text = '$error';
    for (final (folder, label) in [
      (_host._gameSaveLocation.folder, '%GAME_SAVE%'),
      (_host._dataRoot.absolute.path, '%TOPIAFORGE_DATA%'),
    ]) {
      if (folder == null || folder.isEmpty) continue;
      text = text.replaceAll(
        RegExp(RegExp.escape(folder), caseSensitive: false),
        label,
      );
    }
    return _host._redact(text, [?install?.path]);
  }

  /// Whether a game that can write Robotopia's save may be running. The save
  /// is per user, so every copy of the game writes it: on Windows the
  /// launcher's own check counts a game started from any folder. Otherwise
  /// the check asks about [install] and the other installs this launcher
  /// knows without looking for installs: the one it was given or the player
  /// selected, the ones it found when it last looked, and the ones it
  /// started a game from whose exit it has not seen. Nothing is validated,
  /// hashed or written for this. An install whose game files are gone runs
  /// nothing; a game whose state cannot be told counts as running.
  Future<bool> _anyGameRunning(GameInstall install) async {
    final host = _host;
    final ownCheck = identical(
      host._gameRunningProbe,
      _defaultGameRunningProbe,
    );
    if (ownCheck && Platform.isWindows) {
      // One listing of the game's file name, whatever folder a game runs
      // from; the listing takes a path for that file name only.
      return probeWindowsGameRunningAnywhere(
        p.join(p.absolute(install.path), GameLayout._windowsExecutable),
      );
    }
    final known = <String, GameInstall>{};
    for (final candidate in [
      install,
      for (final started in _startedInstalls.values) started.install,
      ..._foundInstalls,
      ...await _settingsInstalls(),
    ]) {
      // An install whose game files are gone cannot be running Robotopia.
      if (GameLayout.resolve(candidate.path) == null) continue;
      known.putIfAbsent(
        host._launchInstallIdentity(candidate),
        () => candidate,
      );
    }
    if (ownCheck) {
      // The process checks of macOS and Linux match a game by its path, so
      // there the launcher's own check stays with the installs it knows.
      return _defaultGamesRunning(known.values);
    }
    // A probe given to the repository is asked for each install.
    for (final candidate in known.values) {
      if (await host._runningForLaunch(candidate)) return true;
    }
    return false;
  }

  /// The install the launcher was given and the one its settings say the
  /// player selected, where their game is, without validating either.
  Future<List<GameInstall>> _settingsInstalls() async {
    final host = _host;
    Map<String, Object?> settings;
    try {
      settings = await host._loadSettings();
    } on Object {
      // Settings that cannot be read name no install.
      settings = const {};
    }
    return [
      for (final path in [host._knownGamePath, settings['gamePath']])
        if (path is String && path.trim().isNotEmpty)
          if (GameLayout.resolve(path.trim()) case final layout?)
            GameInstall(
              path: layout.gameRoot,
              executablePath: layout.executablePath,
              // Only where the game is matters to a process check.
              bepInExStatus: ComponentState.missing,
              loaderStatus: ComponentState.missing,
              layout: layout.kind,
            ),
    ];
  }

  /// A game started from [install] for [requestId]: until its watched
  /// process exits, the save waits for it even once the player selects
  /// another install.
  void _gameStarted(GameInstall install, String requestId) {
    _startedInstalls[_host._launchInstallIdentity(install)] = (
      requestId: requestId,
      install: install,
    );
  }

  /// The watched process of [requestId], started from [install], exited:
  /// the save no longer waits for that install, unless a later launch
  /// started a game from it. The launcher's owned record of the game stays
  /// as it is, so a join the game handed over just before it quit is still
  /// picked up.
  void _gameExited(GameInstall install, String requestId) {
    final identity = _host._launchInstallIdentity(install);
    if (_startedInstalls[identity]?.requestId == requestId) {
      _startedInstalls.remove(identity);
    }
  }

  /// Checks the launches whose exit went unseen, before [install] starts a
  /// game of any kind, Safe Mode included: until then, a change of the save
  /// can only be theirs. Skipped while a game runs, since it may be
  /// changing the save; a later look tries again.
  Future<void> _settleEarlierLaunches(GameInstall install) async {
    final copies = _gameSaveCopies;
    try {
      if (!copies.location.supported ||
          !await copies.hasUnsettledLaunches() ||
          await _anyGameRunning(install)) {
        return;
      }
      await copies.settleUnseenExits();
    } on Object catch (error) {
      await _host._appendLauncherLogBestEffort(
        'Robotopia save check before a launch failed: '
        '${_loggable(error, install)}',
      );
    }
  }

  /// The last step before [requestId]'s process is created: when its mods
  /// change Robotopia's own modes, copies the save (unless the player turned
  /// that off for [profile]) and stages what was done for the game. Writes no
  /// record for any other launch, Safe Mode included.
  Future<SaveCopyRecord?> _protectGameSave(
    LaunchStagingStore store,
    GameInstall install,
    LauncherProfile profile,
    LaunchPreview preview,
    String requestId,
  ) async {
    await _settleEarlierLaunches(install);
    final decision = preview.nativeModes;
    if (profile.launchSettings.safeMode ||
        decision.effect != NativeModesEffect.modified) {
      return null;
    }
    final protection = await _gameSaveCopies.protect(
      requestId: requestId,
      profileId: profile.id,
      mods: [for (final item in decision.reasons) item.displayName],
      enabled: profile.launchSettings.copySaveBeforeLaunch,
    );
    if (protection.error case final error?) {
      await _host._appendLauncherLogBestEffort(
        'Robotopia save copy for request $requestId failed: '
        '${_loggable(error, install)}',
      );
    }
    final record = SaveCopyRecord(
      requestId: requestId,
      status: protection.status,
      copiedAt: protection.copiedAt,
    );
    await store.writeSaveCopy(record);
    return record;
  }

  /// The process of [requestId], a launch from [install] whose save was
  /// copied, exited: records whether that run changed the save, unless a
  /// game still runs; a later look or launch then checks it. It takes no
  /// launch admission, so Restart without mods can start the game again at
  /// once.
  void _settleGameSaveAfterExit(GameInstall install, String requestId) =>
      unawaited(
        _host._tracked(() async {
          try {
            if (await _anyGameRunning(install)) return;
            await _gameSaveCopies.settleLaunch(requestId);
          } on Object catch (error) {
            await _host._appendLauncherLogBestEffort(
              'Robotopia save check after request $requestId failed: '
              '${_loggable(error, install)}',
            );
          }
        }),
      );

  /// Takes [record] back out of staging when its launch stopped before the
  /// game process started, so a stale record never stays there. The store
  /// never throws here: a file it cannot remove, or one another process
  /// replaced, is left as it is.
  Future<void> _withdrawSaveCopy(
    LaunchStagingStore store,
    SaveCopyRecord? record,
  ) async {
    if (record == null) return;
    await store.withdrawSaveCopy(record);
    if (!record.status.hasCopy) return;
    // With no run, a later change of the save is not this launch's doing.
    try {
      await _gameSaveCopies.forgetLaunch(record.requestId);
    } on Object catch (error) {
      await _host._appendLauncherLogBestEffort(
        'Robotopia save record of request ${record.requestId} was not '
        'forgotten: ${_loggable(error)}',
      );
    }
  }
}
