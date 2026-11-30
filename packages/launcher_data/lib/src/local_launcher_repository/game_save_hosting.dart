part of '../local_launcher_repository.dart';

/// [GameSaveRepository] for [LocalLauncherRepository], and the launch path's
/// part in it: every launch through [_startGame] whose mods change
/// Robotopia's own modes copies the save before its process is created and
/// stages a [SaveCopyRecord] for the game, so the desktop launcher and
/// `topiaforge launch` behave the same. The change a modded run made is
/// checked when its process exits, or on the next look or launch, and only
/// while no game runs from any install the launcher knows: the save is per
/// user, so every install's game writes the same file.
mixin _GameSaveHosting implements GameSaveRepository {
  LocalLauncherRepository get _host => this as LocalLauncherRepository;

  late final GameSaveCopies _gameSaveCopies = GameSaveCopies(
    location: _host._gameSaveLocation,
    folder: p.join(_host._dataRoot.path, GameSaveCopies.folderName),
  );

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
  /// launcher or CLI holds its launch lease, and no game runs from any
  /// install the launcher knows, so nothing can start the game or write the
  /// save meanwhile. Otherwise says why not.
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
      if (await _anyKnownGameRunning(install)) {
        return (null, GameSaveRestoreOutcome.gameRunning);
      }
      return (await action(), null);
    } finally {
      await lease?.release();
      host._launchAdmissions.remove(identity);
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

  /// Whether Robotopia may be running from [install] or any other install
  /// this launcher knows: the ones it found or was given, and the ones it
  /// launched. A game whose state is unknown counts as running.
  Future<bool> _anyKnownGameRunning(GameInstall install) async {
    final host = _host;
    final installs = <String, GameInstall>{
      host._launchInstallIdentity(install): install,
      for (final owned in host._ownedLaunchInstalls.values)
        host._launchInstallIdentity(owned): owned,
      for (final candidate in await host._discoverGameInstalls())
        host._launchInstallIdentity(candidate.install): candidate.install,
    };
    for (final known in installs.values) {
      if (await host._runningForLaunch(known)) return true;
    }
    return false;
  }

  /// Checks the launches whose exit went unseen, before [install] starts a
  /// game of any kind, Safe Mode included: until then, a change of the save
  /// can only be theirs. Skipped while any install's game runs, since that
  /// game may be changing the save; a later look tries again.
  Future<void> _settleEarlierLaunches(GameInstall install) async {
    final copies = _gameSaveCopies;
    try {
      if (!copies.location.supported ||
          !await copies.hasUnsettledLaunches() ||
          await _anyKnownGameRunning(install)) {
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
  /// game still runs from any install; a later look or launch then checks
  /// it. It takes no launch admission, so Restart without mods can start
  /// the game again at once.
  void _settleGameSaveAfterExit(GameInstall install, String requestId) =>
      unawaited(
        _host._tracked(() async {
          try {
            if (await _anyKnownGameRunning(install)) return;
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
