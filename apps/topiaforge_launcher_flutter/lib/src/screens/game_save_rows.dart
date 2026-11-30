part of '../screens.dart';

/// Under the hero: for a profile whose mods change Robotopia's own modes, the
/// row that copies the save; for one that leaves them as normal, the notice
/// that the save last changed with mods, while that is still true.
List<Widget> _gameSaveRows(LauncherState state) {
  final profile = state.selectedProfile;
  final saves = state.gameSaves;
  final decision = profile == null ? null : _nativeModesFor(state, profile);
  if (profile == null || saves == null || decision == null) return const [];
  final change = saves.lastChange;
  return [
    if (decision.effect == NativeModesEffect.modified)
      _GameSaveRow(state: state, profile: profile, decision: decision)
    else if (decision.effect == NativeModesEffect.unaffected && change != null)
      _GameSaveNotice(state: state, change: change),
  ];
}

class _GameSaveRow extends StatelessWidget {
  const _GameSaveRow({
    required this.state,
    required this.profile,
    required this.decision,
  });

  final LauncherState state;
  final LauncherProfile profile;
  final NativeModesDecision decision;

  @override
  Widget build(BuildContext context) {
    final saves = state.gameSaves!;
    final names = _namesList(_reasonNames(decision));
    final change = decision.reasons.length == 1 ? 'changes' : 'change';
    final what = '$names $change the demo, the saved game and level select';
    final sentence = !saves.supported
        ? "$what, but TopiaForge can't find Robotopia's save on this "
              'computer, so it cannot copy it before launch.'
        : profile.launchSettings.copySaveBeforeLaunch
        ? '$what, so TopiaForge copies your Robotopia save before each launch '
              'and keeps the last ${GameSaves.kept}.'
        : '$what. Copies are off for this profile, so your Robotopia save is '
              'not copied before launch.';
    final details = Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(
          "Robotopia's own modes in ${profile.name}",
          style: Theme.of(context).textTheme.titleMedium,
        ),
        const SizedBox(height: 6),
        Text(sentence, key: const Key('game-save-row-sentence')),
      ],
    );
    final actions = Wrap(
      spacing: 12,
      runSpacing: 8,
      crossAxisAlignment: WrapCrossAlignment.center,
      children: [
        _CopySaveToggle(state: state, profile: profile),
        _RestoreCopyButton(state: state),
      ],
    );
    return Container(
      key: const Key('game-save-row'),
      padding: const EdgeInsets.fromLTRB(20, 16, 20, 16),
      decoration: BoxDecoration(
        color: TopiaForgePalette.surface,
        borderRadius: BorderRadius.circular(20),
        border: Border.all(color: TopiaForgePalette.border, width: 2),
      ),
      child: LayoutBuilder(
        builder: (context, constraints) => constraints.maxWidth < 720
            ? Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [details, const SizedBox(height: 12), actions],
              )
            : Row(
                children: [
                  Expanded(child: details),
                  const SizedBox(width: 20),
                  actions,
                ],
              ),
      ),
    );
  }
}

/// The systems-check pill for a profile whose mods change Robotopia's own
/// modes: when the save was last copied, or that copies are off. Null when
/// there is nothing to say, or the save row already explains why not.
Widget? _saveCopyPill(LauncherState state) {
  final profile = state.selectedProfile;
  final saves = state.gameSaves;
  final decision = profile == null ? null : _nativeModesFor(state, profile);
  if (profile == null ||
      saves == null ||
      !saves.supported ||
      decision?.effect != NativeModesEffect.modified) {
    return null;
  }
  if (!profile.launchSettings.copySaveBeforeLaunch) {
    return const StatusPill(
      key: Key('save-copy-pill'),
      label: 'Save copies off',
      tone: StatusTone.warning,
      icon: Icons.save_outlined,
      tooltip:
          "Your Robotopia save isn't copied before this profile's launches. "
          'Turn copies on in the row under the launch button.',
    );
  }
  if (saves.copyFailedAt != null) {
    return const StatusPill(
      key: Key('save-copy-pill'),
      label: 'Save not copied',
      tone: StatusTone.warning,
      icon: Icons.warning_amber,
      tooltip:
          "The last launch's copy of your Robotopia save failed, so that run "
          "had no copy to go back to. Check that TopiaForge's folder can be "
          'written to and that no other program has the save open, then '
          'launch again.',
    );
  }
  final newest = saves.copies.firstOrNull;
  return StatusPill(
    key: const Key('save-copy-pill'),
    label: newest == null
        ? 'Copies your save at launch'
        : 'Save copied ${_formatCopyTime(newest.copiedAt)}',
    tone: StatusTone.good,
    icon: Icons.save,
    tooltip: newest == null
        ? 'TopiaForge copies your Robotopia save just before the game starts.'
        : 'TopiaForge copies your Robotopia save before each launch and keeps '
              'the last ${GameSaves.kept}. Restore a copy… puts one back.',
  );
}

/// "Copy my save before launch" for [profile].
class _CopySaveToggle extends StatelessWidget {
  const _CopySaveToggle({required this.state, required this.profile});

  final LauncherState state;
  final LauncherProfile profile;

  @override
  Widget build(BuildContext context) {
    final on = profile.launchSettings.copySaveBeforeLaunch;
    return MergeSemantics(
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          Switch(
            key: const Key('copy-save-toggle'),
            value: on,
            onChanged: state.isBusy
                ? null
                : (value) => _add(context, CopySaveBeforeLaunchChanged(value)),
          ),
          const SizedBox(width: 6),
          const Text('Copy my save before launch'),
        ],
      ),
    );
  }
}

/// Restore a copy…, which opens the list of copies.
class _RestoreCopyButton extends StatelessWidget {
  const _RestoreCopyButton({required this.state});

  final LauncherState state;

  @override
  Widget build(BuildContext context) {
    final copies = state.gameSaves?.copies ?? const <GameSaveCopy>[];
    final button = OutlinedButton.icon(
      key: const Key('restore-copy-button'),
      onPressed: copies.isEmpty || state.isBusy
          ? null
          : () => _showRestoreDialog(context),
      icon: const Icon(Icons.history),
      label: const Text('Restore a copy…'),
    );
    return copies.isEmpty
        ? Tooltip(
            message:
                'No copies yet. TopiaForge takes one before the next launch '
                "whose mods change Robotopia's own modes.",
            child: button,
          )
        : button;
  }
}

/// The save last changed with mods; offers the copy from before.
class _GameSaveNotice extends StatelessWidget {
  const _GameSaveNotice({required this.state, required this.change});

  final LauncherState state;
  final GameSaveChange change;

  @override
  Widget build(BuildContext context) {
    return Container(
      key: const Key('game-save-notice'),
      padding: const EdgeInsets.fromLTRB(20, 16, 12, 12),
      decoration: BoxDecoration(
        color: TopiaForgePalette.surfaceAlt,
        borderRadius: BorderRadius.circular(20),
        border: Border.all(color: TopiaForgePalette.warning, width: 2),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              const Icon(Icons.history, color: TopiaForgePalette.warning),
              const SizedBox(width: 10),
              Expanded(
                child: Text(
                  'Your Robotopia save last changed with '
                  '${_namesList(change.mods)}. Put back the copy from '
                  '${_formatCopyTime(change.copy.copiedAt)}?',
                ),
              ),
            ],
          ),
          const SizedBox(height: 8),
          Wrap(
            alignment: WrapAlignment.end,
            spacing: 8,
            children: [
              TextButton(
                onPressed: state.isBusy
                    ? null
                    : () => _add(context, const GameSaveChangeDismissed()),
                child: const Text('Dismiss'),
              ),
              OutlinedButton(
                onPressed: state.isBusy
                    ? null
                    : () => _showRestoreDialog(
                        context,
                        preselect: change.copy.id,
                      ),
                child: const Text('Restore…'),
              ),
            ],
          ),
        ],
      ),
    );
  }
}

const _monthNames = [
  'Jan',
  'Feb',
  'Mar',
  'Apr',
  'May',
  'Jun',
  'Jul',
  'Aug',
  'Sep',
  'Oct',
  'Nov',
  'Dec',
];

/// "30 Nov 18:02" in the player's own time, with the year when it is not
/// this year.
String _formatCopyTime(DateTime time) {
  final local = time.toLocal();
  String two(int number) => number.toString().padLeft(2, '0');
  final year = local.year == DateTime.now().year ? '' : ' ${local.year}';
  return '${local.day} ${_monthNames[local.month - 1]}$year '
      '${two(local.hour)}:${two(local.minute)}';
}
