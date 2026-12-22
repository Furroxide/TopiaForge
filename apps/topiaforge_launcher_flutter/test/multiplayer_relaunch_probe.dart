import 'package:launcher_domain/launcher_domain.dart';

/// Simulates a one-shot restart request from the game under test.
mixin MultiplayerRelaunchProbe implements RelaunchRequestRepository {
  String? restartRequest;
  final taken = <String>[];
  final restarts = <LauncherProfile>[];

  @override
  Future<RelaunchRequest?> takeRelaunchRequest(
    GameInstall install,
    String requestId,
  ) async {
    taken.add(requestId);
    if (requestId != restartRequest) return null;
    restartRequest = null;
    return RelaunchRequest(requestId: requestId, relaunchId: 'restart-1');
  }

  Future<LaunchResult> launch(
    GameInstall install,
    LauncherProfile profile, {
    LaunchSelection? selectionOverride,
  }) async {
    restarts.add(profile);
    return const LaunchResult(started: true, message: 'Started');
  }
}
