part of '../screens.dart';

// What a profile's mods do to Robotopia's own modes (the demo, the saved game
// and level select), in the player's words. Every line reads the launch
// preview's decision, made from the packages that launch loads.

/// "Gravity Gun", "Gravity Gun and Opposite Day", "A, B and C", or the first
/// three and how many more.
String _namesList(Iterable<String> names) {
  final all = names.toList();
  if (all.length <= 1) return all.join();
  if (all.length > 3) {
    return '${all.take(3).join(', ')} and ${all.length - 3} more';
  }
  return '${all.take(all.length - 1).join(', ')} and ${all.last}';
}

String _modCount(int count) => count == 1 ? '1 mod' : '$count mods';

/// The names of the mods behind [decision], in display order.
List<String> _reasonNames(NativeModesDecision decision) => [
  for (final item in decision.reasons) item.displayName,
];

/// The decision for the launch [profile] would start, or null until its
/// launch options load.
NativeModesDecision? _nativeModesFor(
  LauncherState state,
  LauncherProfile profile,
) => state.previewFor(profile)?.nativeModes;

/// The line a profile card gains: where it opens and, for the main menu,
/// what its mods do to Robotopia's own modes.
String _profileOpensLine(LauncherState state, LauncherProfile profile) {
  if (profile.launchSettings.safeMode) return 'Safe mode · Robotopia as normal';
  final selection = _visibleLaunchSelection(state, profile);
  if (selection.kind != LaunchSelectionKind.mainMenu) {
    return _opensLabel(state, profile);
  }
  final decision = _nativeModesFor(state, profile);
  return switch (decision?.effect) {
    null => 'Main menu',
    NativeModesEffect.unaffected => 'Main menu · Robotopia as normal',
    NativeModesEffect.modified =>
      "Main menu · Robotopia's modes changed by "
          '${_modCount(decision!.reasons.length)}',
    NativeModesEffect.unsupported => "Main menu · Robotopia's modes off",
  };
}

/// What "Main menu" holds: the profile's games, then Robotopia's own modes.
String _mainMenuHolds(LaunchPreview preview) {
  final games = [
    for (final target in preview.targets)
      if (target.selectable) target.title,
  ];
  final decision = preview.nativeModes;
  final changedBy = _modCount(decision.reasons.length);
  if (games.isEmpty) {
    return switch (decision.effect) {
      NativeModesEffect.unaffected => "Robotopia's own modes, as normal",
      NativeModesEffect.modified =>
        "Robotopia's own modes, changed by $changedBy",
      NativeModesEffect.unsupported =>
        "Robotopia's own modes are off in this profile",
    };
  }
  final pick = games.length == 1
      ? 'Pick ${games.single}'
      : 'Pick from ${games.length} games';
  return switch (decision.effect) {
    NativeModesEffect.unaffected =>
      "$pick, or Robotopia's own modes (as normal)",
    NativeModesEffect.modified =>
      "$pick, or Robotopia's own modes (changed by $changedBy)",
    // Not a pick: they cannot be started in this profile, so say why.
    NativeModesEffect.unsupported =>
      "$pick. Robotopia's own modes are off in this profile",
  };
}

/// The systems-check pill for [decision], or null while Robotopia's own
/// modes play as normal.
Widget? _nativeModesPill(BuildContext context, NativeModesDecision decision) {
  final names = _namesList(_reasonNames(decision));
  final count = decision.reasons.length;
  void openMods() =>
      _add(context, const LauncherSectionSelected(LauncherSection.mods));
  return switch (decision.effect) {
    NativeModesEffect.unaffected => null,
    NativeModesEffect.modified => StatusPill(
      key: const Key('native-modes-pill'),
      label: "Robotopia's modes: changed by ${_modCount(count)}",
      tone: StatusTone.warning,
      icon: Icons.auto_fix_high,
      tooltip:
          '$names ${count == 1 ? 'changes' : 'change'} the demo, the saved '
          'game and level select. Open Mods to see what each one does.',
      onPressed: openMods,
    ),
    NativeModesEffect.unsupported => StatusPill(
      key: const Key('native-modes-pill'),
      label: "Robotopia's modes: off",
      tone: StatusTone.danger,
      icon: Icons.block,
      tooltip:
          "$names can't run in the demo, the saved game or level select, so "
          'they are off in this profile. Turn '
          '${count == 1 ? 'that mod' : 'those mods'} off in Mods to play '
          'them.',
      onPressed: openMods,
    ),
  };
}

/// The chip each installed mod carries on Mods. Chips carry no icon, so a
/// narrow list shortens their words instead of overflowing.
StatusPill _nativeModesChip(PackageNativeModes modes) =>
    switch ((modes.effect, modes.source)) {
      (NativeModesEffect.modified, _) => const StatusPill(
        label: "Changes Robotopia's modes",
        tone: StatusTone.warning,
        tooltip:
            'Changes the demo, the saved game or level select while it is '
            'loaded.',
      ),
      (NativeModesEffect.unsupported, _) => const StatusPill(
        label: "Turns Robotopia's modes off",
        tone: StatusTone.danger,
        tooltip:
            "Can't run in the demo, the saved game or level select, so a "
            'profile that loads it turns them off.',
      ),
      (NativeModesEffect.unaffected, NativeModesSource.contributions) =>
        const StatusPill(
          label: 'Runs in its own game',
          tone: StatusTone.info,
          tooltip:
              'Its games start on their own, so the demo, the saved game '
              'and level select play as normal.',
        ),
      (NativeModesEffect.unaffected, _) => const StatusPill(
        label: 'No gameplay change',
        tone: StatusTone.neutral,
        tooltip: 'The demo, the saved game and level select play as normal.',
      ),
    };

/// The plain line on a mod's detail pane.
String _nativeModesLine(PackageNativeModes modes) {
  final effect = switch (modes.effect) {
    NativeModesEffect.unaffected => 'as normal',
    NativeModesEffect.modified => 'changed',
    NativeModesEffect.unsupported => 'turned off',
  };
  final source = modes.isInferred ? 'inferred' : 'declared by the author';
  return "Robotopia's own modes: $effect ($source)";
}
