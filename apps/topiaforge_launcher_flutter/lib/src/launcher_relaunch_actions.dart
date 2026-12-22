part of 'launcher_bloc.dart';

/// A launch the launcher started, while the exit of its game is awaited.
typedef _WatchedLaunch = ({
  String requestId,
  String profileId,
  GameInstall install,
});

/// Restart without mods: before it quits, the game a launch started can ask
/// the launcher to start it again in Safe Mode. Once that game's process has
/// exited, the launcher starts the same profile in Safe Mode for this one
/// launch, and leaves the profile's own Safe Mode setting as it is.
extension LauncherRelaunchActions on LauncherBloc {
  /// The game a launch started exited: its run may have changed Robotopia's
  /// save, and it may have asked to start again without its mods. This
  /// follows the launch even after the status line stopped following it, as
  /// after a profile change.
  Future<void> _afterGameExit(
    Emitter<LauncherState> emit,
    LaunchActivity activity,
  ) async {
    final watched = _watchedLaunch;
    if (!activity.processExited || watched?.requestId != activity.requestId) {
      return;
    }
    _watchedLaunch = null;
    add(const GameSavesRefreshed());
    await _relaunchIfAsked(emit, watched!);
  }

  Future<void> _relaunchIfAsked(
    Emitter<LauncherState> emit,
    _WatchedLaunch exited,
  ) async {
    final requests = switch (_repository) {
      final RelaunchRequestRepository requests => requests,
      _ => null,
    };
    if (requests == null) return;
    final RelaunchRequest? request;
    try {
      request = await requests.takeRelaunchRequest(
        exited.install,
        exited.requestId,
      );
    } on Object {
      // A request that cannot be read is never acted on.
      return;
    }
    final profile = state.profiles
        .where((profile) => profile.id == exited.profileId)
        .firstOrNull;
    // The game asked for itself: never for another install, nor a profile
    // the player deleted meanwhile.
    if (request?.mode != RelaunchMode.safe ||
        profile == null ||
        state.gameInstall?.path != exited.install.path) {
      return;
    }
    emit(
      state.copyWith(
        statusMessage: _restartingWithoutMods,
        statusSeverity: IssueSeverity.info,
      ),
    );
    await _launchSelectedProfile(
      emit,
      restart: false,
      selected: profile.copyWith(
        launchSettings: profile.launchSettings.copyWith(safeMode: true),
      ),
    );
  }
}

/// The status while the launcher starts the game again without its mods.
const _restartingWithoutMods =
    'Robotopia asked to restart without mods. Starting it in Safe mode…';
