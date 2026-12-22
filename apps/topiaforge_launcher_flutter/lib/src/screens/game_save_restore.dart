part of '../screens.dart';

/// Lists the copies of Robotopia's save by time, profile and mods, with
/// [preselect] chosen; once the player picks one and confirms, puts it back.
Future<void> _showRestoreDialog(
  BuildContext context, {
  String? preselect,
}) async {
  final state = context.read<LauncherBloc>().state;
  final copies = state.gameSaves?.copies ?? const <GameSaveCopy>[];
  if (copies.isEmpty) return;
  final chosen = await showDialog<GameSaveCopy>(
    context: context,
    builder: (_) =>
        _RestoreDialog(state: state, copies: copies, preselect: preselect),
  );
  if (chosen == null || !context.mounted) return;
  final confirmed = await showDialog<bool>(
    context: context,
    builder: (context) => AlertDialog(
      icon: const Icon(Icons.warning_amber, color: TopiaForgePalette.danger),
      title: const Text('Put back this copy?'),
      content: Text(
        'Put back your Robotopia save from ${_copyLabel(chosen)}? '
        'If you have a current save, TopiaForge copies it first.',
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.of(context).pop(false),
          child: const Text('Cancel'),
        ),
        FilledButton(
          key: const Key('confirm-restore'),
          style: FilledButton.styleFrom(
            backgroundColor: TopiaForgePalette.danger,
            foregroundColor: TopiaForgePalette.white,
          ),
          onPressed: () => Navigator.of(context).pop(true),
          child: const Text('Put back'),
        ),
      ],
    ),
  );
  if (confirmed == true && context.mounted) {
    _add(context, GameSaveRestoreConfirmed(chosen.id));
  }
}

class _RestoreDialog extends StatefulWidget {
  const _RestoreDialog({
    required this.state,
    required this.copies,
    this.preselect,
  });

  final LauncherState state;
  final List<GameSaveCopy> copies;
  final String? preselect;

  @override
  State<_RestoreDialog> createState() => _RestoreDialogState();
}

class _RestoreDialogState extends State<_RestoreDialog> {
  late String? _selected =
      widget.copies.any((copy) => copy.id == widget.preselect)
      ? widget.preselect
      : null;

  @override
  Widget build(BuildContext context) {
    final chosen = widget.copies.where((copy) => copy.id == _selected);
    return AlertDialog(
      title: const Text('Restore a copy'),
      content: SizedBox(
        width: 540,
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            const Text(
              'Choose the copy to put back as your Robotopia save. Close '
              'Robotopia first: a copy goes back only while the game is '
              'closed.',
            ),
            const SizedBox(height: 12),
            Flexible(
              child: SingleChildScrollView(
                child: Column(
                  children: [
                    for (final copy in widget.copies)
                      ListTile(
                        key: ValueKey('save-copy-${copy.id}'),
                        selected: copy.id == _selected,
                        leading: Icon(
                          copy.id == _selected
                              ? Icons.radio_button_checked
                              : Icons.radio_button_unchecked,
                        ),
                        title: Text(_copyLabel(copy)),
                        subtitle: Text(_describeCopy(widget.state, copy)),
                        onTap: () => setState(() => _selected = copy.id),
                      ),
                  ],
                ),
              ),
            ),
          ],
        ),
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.of(context).pop(),
          child: const Text('Cancel'),
        ),
        FilledButton(
          key: const Key('choose-restore'),
          onPressed: chosen.isEmpty
              ? null
              : () => Navigator.of(context).pop(chosen.first),
          child: const Text('Put back…'),
        ),
      ],
    );
  }
}

/// Which launch a copy was taken before, or that it was taken before a
/// restore, with the mods that change Robotopia's own modes.
String _describeCopy(LauncherState state, GameSaveCopy copy) {
  final mods = _namesList(copy.mods);
  if (copy.beforeRestore) {
    return copy.mods.isEmpty
        ? 'The save a restore replaced'
        : 'The save a restore replaced · last changed with $mods';
  }
  final profile = state.profiles
      .where((profile) => profile.id == copy.profileId)
      .firstOrNull;
  final launch =
      'Taken before launching ${profile?.name ?? 'a deleted profile'}';
  return copy.mods.isEmpty ? launch : '$launch with $mods';
}

/// A copy's time, marked when it was taken before a restore, so two copies
/// of one minute stay apart in the list and in the confirmation.
String _copyLabel(GameSaveCopy copy) {
  final time = _formatCopyTime(copy.copiedAt);
  return copy.beforeRestore ? '$time (before a restore)' : time;
}

/// Profiles › Robotopia saves: the copy setting and Restore a copy….
class _GameSavesSection extends StatelessWidget {
  const _GameSavesSection({required this.state, required this.profile});

  final LauncherState state;
  final LauncherProfile profile;

  @override
  Widget build(BuildContext context) {
    final saves = state.gameSaves;
    if (saves == null) return const SizedBox.shrink();
    return Column(
      key: const Key('profile-game-saves'),
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text('Robotopia saves', style: Theme.of(context).textTheme.titleMedium),
        SwitchListTile(
          key: const Key('profile-copy-save-toggle'),
          contentPadding: EdgeInsets.zero,
          title: const Text('Copy my save before launch'),
          subtitle: Text(
            saves.supported
                ? "Before each launch whose mods change Robotopia's own "
                      'modes, TopiaForge copies your save and keeps the last '
                      '${GameSaves.kept}.'
                : "TopiaForge can't find Robotopia's save on this computer, "
                      'so it cannot copy it.',
          ),
          value: profile.launchSettings.copySaveBeforeLaunch,
          onChanged: state.isBusy
              ? null
              : (value) => _add(context, CopySaveBeforeLaunchChanged(value)),
        ),
        _RestoreCopyButton(state: state),
      ],
    );
  }
}
