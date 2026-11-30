part of 'launch_staging_store.dart';

/// Robotopia's own modes in manager staging. Both are sorted JSON written
/// atomically, and neither names a path or an address.
///
/// - `save-copy-<request key>.json`, launcher to game: what the launcher did
///   with Robotopia's save before a launch whose packages change Robotopia's
///   own modes. Written before the process is created.
/// - `relaunch-request-<request key>.json`, game to launcher: Restart without
///   mods asks the launcher that started the game to start it again once the
///   process has exited.
extension LaunchStagingFrontDoor on LaunchStagingStore {
  /// Stages what the launcher did with Robotopia's save for the process it is
  /// about to start as [SaveCopyRecord.requestId]. The game takes it once.
  Future<File> writeSaveCopy(SaveCopyRecord value) => _replace(
    _channel('save-copy', value.requestId),
    LaunchTransport.writeSaveCopy(value),
  );

  /// Withdraws [expected] if the game has not taken it, and says whether it
  /// did. Called when a launch fails after the record was written but before
  /// the game started, so no stale record stays in staging.
  Future<bool> withdrawSaveCopy(SaveCopyRecord expected) => _withdraw(
    _channel('save-copy', expected.requestId),
    LaunchTransport.writeSaveCopy(expected),
  );

  /// Takes the relaunch request the game launched as [requestId] left before
  /// it quit: returns it and removes it, once. A malformed or foreign request
  /// is removed without being acted on.
  Future<RelaunchRequest?> takeRelaunchRequest(String requestId) => _take(
    'relaunch-request',
    requestId,
    LaunchTransport.readRelaunchRequest,
    (request) => request.requestId == requestId,
  );
}
