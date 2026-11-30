part of '../local_launcher_repository.dart';

/// [RelaunchRequestRepository] for [LocalLauncherRepository]: Restart without
/// mods, in a game this launcher started, leaves a request in the install's
/// staging before the game quits, and the launcher takes it once that game's
/// process has exited.
mixin _RelaunchRequests implements RelaunchRequestRepository {
  @override
  Future<RelaunchRequest?> takeRelaunchRequest(
    GameInstall install,
    String requestId,
  ) => (this as LocalLauncherRepository)._tracked(
    () => LaunchStagingStore(install.path).takeRelaunchRequest(requestId),
  );
}
