part of '../local_launcher_repository.dart';

/// [GameSaveRepository] for [LocalLauncherRepository], and the launch path's
/// part in it: every launch through [_startGame] whose mods change
/// Robotopia's own modes copies the save before its process is created and
/// stages a [SaveCopyRecord] for the game, so the desktop launcher and
/// `topiaforge launch` behave the same. The change a modded run made is
/// checked when its process exits, or on the next look once no game runs.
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
              'Robotopia save check failed: $error',
            );
          }
        }
        return copies.read();
      });

  @override
  Future<GameSaveRestore> restoreGameSave(GameInstall install, String copyId) =>
      _host._tracked(() async {
        final (restore, refusal) = await _whileGameIdle(
          install,
          () => _gameSaveCopies.restore(copyId),
        );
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
  /// launcher or CLI holds its launch lease, and no game runs from it, so
  /// nothing can start the game or write the save meanwhile. Otherwise says
  /// why not.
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
      if (await host._runningForLaunch(install)) {
        return (null, GameSaveRestoreOutcome.gameRunning);
      }
      return (await action(), null);
    } finally {
      await lease?.release();
      host._launchAdmissions.remove(identity);
    }
  }

  /// The last step before [requestId]'s process is created: when its mods
  /// change Robotopia's own modes, copies the save (unless the player turned
  /// that off for [profile]) and stages what was done for the game. Writes no
  /// record for any other launch, Safe Mode included.
  Future<SaveCopyRecord?> _protectGameSave(
    LaunchStagingStore store,
    LauncherProfile profile,
    LaunchPreview preview,
    String requestId,
  ) async {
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
        'Robotopia save copy for request $requestId failed: $error',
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

  /// The process of [requestId], a launch whose save was copied, exited:
  /// records whether that run changed the save.
  void _settleGameSaveAfterExit(String requestId) => unawaited(
    _host._tracked(() async {
      try {
        await _gameSaveCopies.settleLaunch(requestId);
      } on Object catch (error) {
        await _host._appendLauncherLogBestEffort(
          'Robotopia save check after request $requestId failed: $error',
        );
      }
    }),
  );

  /// Takes [record] back out of staging when its launch stopped before the
  /// game process started, so a stale record never stays there.
  Future<void> _withdrawSaveCopy(
    LaunchStagingStore store,
    SaveCopyRecord? record,
  ) async {
    if (record == null) return;
    // TODO(front-door): withdraw it with
    // `await store.withdrawSaveCopy(record);` once
    // LaunchStagingStore.withdrawSaveCopy lands with the native-modes base
    // changes. Until then the record stays in staging, as a failed launch
    // request does.
  }
}
