part of 'launcher_bloc.dart';

/// Robotopia's save through the optional [GameSaveRepository]: the copies the
/// launcher keeps, the per-profile setting, the notice that the save last
/// changed with mods, and putting a copy back.
extension LauncherGameSaveActions on LauncherBloc {
  GameSaveRepository? get _gameSaves => switch (_repository) {
    final GameSaveRepository saves => saves,
    _ => null,
  };

  Future<void> _dispatchGameSaves(
    GameSaveEvent event,
    Emitter<LauncherState> emit,
  ) async {
    final saves = _gameSaves;
    final install = state.gameInstall;
    switch (event) {
      case GameSavesRefreshed():
        if (saves == null || install == null) return;
        try {
          emit(state.copyWith(gameSaves: await saves.loadGameSaves(install)));
        } on Object {
          // The copies shown stay as last read; launches still copy the save.
        }
      case CopySaveBeforeLaunchChanged(:final enabled):
        final selected = state.selectedProfile;
        if (selected == null) return;
        await _saveUpdatedProfile(
          selected.copyWith(
            launchSettings: selected.launchSettings.copyWith(
              copySaveBeforeLaunch: enabled,
            ),
          ),
          emit,
          enabled
              ? 'TopiaForge copies your Robotopia save before each launch of '
                    '${selected.name}.'
              : 'TopiaForge no longer copies your Robotopia save before '
                    'launches of ${selected.name}.',
        );
      case GameSaveRestoreConfirmed(:final copyId):
        if (saves == null || install == null) return;
        await _guard(emit, 'Put back a copy of your Robotopia save.', () async {
          final result = await saves.restoreGameSave(install, copyId);
          final refused =
              result.outcome == GameSaveRestoreOutcome.gameRunning ||
              result.outcome == GameSaveRestoreOutcome.busy;
          emit(
            state.copyWith(
              isBusy: false,
              gameSaves: result.saves,
              statusMessage: result.message,
              statusSeverity: result.restored
                  ? IssueSeverity.info
                  : refused
                  ? IssueSeverity.warning
                  : IssueSeverity.error,
              errorMessage: result.restored ? null : result.message,
              clearError: result.restored,
            ),
          );
        });
      case GameSaveChangeDismissed():
        if (saves == null) return;
        try {
          emit(state.copyWith(gameSaves: await saves.dismissGameSaveChange()));
        } on Object catch (error) {
          emit(
            state.copyWith(
              statusMessage:
                  'The notice could not be dismissed. Try again in a moment.',
              statusSeverity: IssueSeverity.warning,
              errorMessage: error.toString(),
            ),
          );
        }
    }
  }
}
