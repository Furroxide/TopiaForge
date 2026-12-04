part of '../screens.dart';

/// The launcher's landing screen: a mission-control style launch pad with the
/// primary Launch action, a friendly systems check, quick profile switching,
/// and a discovery rail into the mod registry. Detailed launch configuration
/// (runtime repair, world selection, load order) lives on the Setup screen.
class HomeScreen extends StatelessWidget {
  const HomeScreen({super.key, required this.state});

  final LauncherState state;

  @override
  Widget build(BuildContext context) {
    if (state.gameInstall == null) {
      return _HomeFirstRun(state: state);
    }
    return SingleChildScrollView(
      // Top padding leaves room for the mascot overhanging the hero pane.
      padding: const EdgeInsets.fromLTRB(24, 44, 24, 24),
      child: Center(
        child: ConstrainedBox(
          constraints: const BoxConstraints(maxWidth: 1180),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              StaggeredReveal(index: 0, child: _HeroLaunchPane(state: state)),
              for (final row in _gameSaveRows(state)) ...[
                const SizedBox(height: 16),
                row,
              ],
              const SizedBox(height: 24),
              StaggeredReveal(index: 1, child: _JumpBackInRow(state: state)),
              const SizedBox(height: 24),
              StaggeredReveal(index: 2, child: _DiscoverRail(state: state)),
            ],
          ),
        ),
      ),
    );
  }
}

LaunchTargetChoice? _heroIconTarget(LauncherState state) {
  final profile = state.selectedProfile;
  if (profile == null || profile.launchSettings.safeMode) return null;
  final selection = _visibleLaunchSelection(state, profile);
  if (selection.kind != LaunchSelectionKind.target) return null;
  return _findLaunchTarget(
    state.launchPreview?.targets ?? const [],
    selection.request?.targetId,
  );
}

/// Where [profile] opens Robotopia, in the player's words.
String _opensLabel(LauncherState state, LauncherProfile profile) {
  if (profile.launchSettings.safeMode) return 'Opens Robotopia in Safe mode';
  final selection = _visibleLaunchSelection(state, profile);
  if (selection.kind == LaunchSelectionKind.mainMenu) {
    return 'Opens the main menu';
  }
  if (selection.kind == LaunchSelectionKind.unresolvedLegacy) {
    return 'Choose where it starts';
  }
  final title = _targetTitle(state, profile, selection.request!.targetId);
  return title == null ? 'Its game is unavailable' : 'Opens in $title';
}

String? _targetTitle(LauncherState state, LauncherProfile profile, String id) {
  return _findLaunchTarget(
    state.previewFor(profile)?.targets ?? const [],
    id,
  )?.title;
}

/// Resolve persisted IDs like the launch resolver, keeping the declaration's
/// spelling for dropdown values and player-facing choices.
LaunchTargetChoice? _findLaunchTarget(
  Iterable<LaunchTargetChoice> targets,
  String? id,
) {
  if (id == null) return null;
  final key = id.toLowerCase();
  for (final target in targets) {
    if (target.id.toLowerCase() == key) return target;
  }
  return null;
}

int _updatesAvailable(LauncherState state) {
  return state.registryMods.where((mod) => mod.updateAvailable).length;
}

LaunchSelection _visibleLaunchSelection(
  LauncherState state,
  LauncherProfile profile,
) {
  final requested = profile.launchSelection;
  final effective = state.previewFor(profile)?.effectiveSelection;
  return requested.kind == LaunchSelectionKind.unresolvedLegacy &&
          effective?.kind == LaunchSelectionKind.target
      ? effective!
      : requested;
}
