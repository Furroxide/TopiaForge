part of 'launcher_bloc.dart';

/// Restart without mods: before it quits, the game a launch started can ask
/// the launcher to start it again in Safe Mode. Once that game's process has
/// exited, the launcher starts the same profile in Safe Mode for this one
/// launch, and leaves the profile's own Safe Mode setting as it is.
extension LauncherRelaunchActions on LauncherBloc {
  Future<void> _relaunchIfAsked(
    Emitter<LauncherState> emit,
    LaunchActivity exited,
    LauncherProfile profile,
  ) async {
    final install = state.gameInstall;
    final requests = switch (_repository) {
      final RelaunchRequestRepository requests => requests,
      _ => null,
    };
    if (requests == null || install == null) return;
    final RelaunchRequest? request;
    try {
      request = await requests.takeRelaunchRequest(install, exited.requestId);
    } on Object {
      // A request that cannot be read is never acted on.
      return;
    }
    if (request?.mode != RelaunchMode.safe) return;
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
    'Robotopia asked to restart without mods. Starting it in Safe Mode…';
