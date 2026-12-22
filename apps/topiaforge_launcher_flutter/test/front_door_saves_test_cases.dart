part of 'front_door_test.dart';

/// A time this year, in the player's own time zone.
DateTime _thisYear(int month, int day, int hour, int minute) =>
    DateTime(DateTime.now().year, month, day, hour, minute);

GameSaveCopy _saveCopy(
  String id,
  DateTime copiedAt, {
  String? profileId = 'party',
  List<String> mods = const ['Gravity Gun', 'Opposite Day'],
  bool beforeRestore = false,
}) => GameSaveCopy(
  id: id,
  copiedAt: copiedAt,
  sha256: 'a' * 64,
  profileId: profileId,
  mods: mods,
  beforeRestore: beforeRestore,
);

LauncherProfile _party() => _profile(
  'party',
  'Party night',
  mods: {'example.gravitygun', 'example.oppositeday'},
);

_FrontDoorRepository _modded({String selected = 'party'}) =>
    _FrontDoorRepository(
      mods: [_gravityGun(), _oppositeDay()],
      profiles: [_party(), _profile('vanilla', 'Vanilla', safeMode: true)],
      selectedProfileId: selected,
    );

final _saveRow = find.byKey(const Key('game-save-row'));
final _saveNotice = find.byKey(const Key('game-save-notice'));
final _copyToggle = find.byKey(const Key('copy-save-toggle'));

const _confirmation =
    'Put back your Robotopia save from 30 Nov 18:02? '
    'If you have a current save, TopiaForge copies it first.';

Future<void> _putBackFromList(WidgetTester tester, {String? choose}) async {
  if (choose != null) {
    await tester.tap(find.text(choose));
    await tester.pumpAndSettle();
  }
  await tester.tap(find.byKey(const Key('choose-restore')));
  await tester.pumpAndSettle();
}

void _registerGameSaveTests() {
  testWidgets('a modded profile shows its save row and the copy setting', (
    tester,
  ) async {
    final repository = _modded()
      ..saves = GameSaves(
        copies: [_saveCopy('copy-1', _thisYear(11, 30, 18, 2))],
      );
    await _pumpLauncher(tester, repository);

    expect(find.text("Robotopia's own modes in Party night"), findsOneWidget);
    expect(
      find.text(
        'Gravity Gun and Opposite Day change the demo, the saved game and '
        'level select, so TopiaForge copies your Robotopia save before each '
        'launch and keeps the last 10.',
      ),
      findsOneWidget,
    );
    expect(tester.widget<Switch>(_copyToggle).value, isTrue);
    expect(find.text('Copy my save before launch'), findsOneWidget);

    await tester.tap(_copyToggle);
    await tester.pumpAndSettle();

    final party = repository.snapshot.profiles.firstWhere(
      (profile) => profile.id == 'party',
    );
    expect(party.launchSettings.copySaveBeforeLaunch, isFalse);
    expect(tester.widget<Switch>(_copyToggle).value, isFalse);
    expect(
      find.text(
        'Gravity Gun and Opposite Day change the demo, the saved game and '
        'level select. Copies are off for this profile, so your Robotopia '
        'save is not copied before launch.',
      ),
      findsOneWidget,
    );
  });

  testWidgets('the systems check says when the save was last copied', (
    tester,
  ) async {
    final pill = find.byKey(const Key('save-copy-pill'));
    final repository = _modded()
      ..saves = GameSaves(
        copies: [
          _saveCopy('copy-2', _thisYear(11, 30, 18, 2)),
          _saveCopy('copy-1', _thisYear(11, 29, 9, 15)),
        ],
      );
    await _pumpLauncher(tester, repository);
    expect(
      find.descendant(
        of: pill,
        matching: find.text('Save copied 30 Nov 18:02'),
      ),
      findsOneWidget,
      reason: "the newest copy, in the player's own time",
    );

    await tester.tap(_copyToggle);
    await tester.pumpAndSettle();
    expect(
      find.descendant(of: pill, matching: find.text('Save copies off')),
      findsOneWidget,
    );
  });

  testWidgets('a failed copy turns the pill into a warning', (tester) async {
    final pill = find.byKey(const Key('save-copy-pill'));
    await _pumpLauncher(
      tester,
      _modded()
        ..saves = GameSaves(
          copies: [_saveCopy('copy-1', _thisYear(11, 29, 9, 15))],
          copyFailedAt: _thisYear(11, 30, 18, 2),
        ),
    );
    expect(
      find.descendant(of: pill, matching: find.text('Save not copied')),
      findsOneWidget,
    );
    expect(tester.widget<StatusPill>(pill).tone, StatusTone.warning);
    expect(
      tester.widget<StatusPill>(pill).tooltip,
      startsWith("The last launch's copy of your Robotopia save failed"),
    );
  });

  testWidgets('before the first copy, the pill says when one is taken', (
    tester,
  ) async {
    await _pumpLauncher(tester, _modded()..saves = GameSaves());
    expect(find.text('Copies your save at launch'), findsOneWidget);
  });

  testWidgets('no save pill where the save is unknown or not at stake', (
    tester,
  ) async {
    final pill = find.byKey(const Key('save-copy-pill'));
    await _pumpLauncher(tester, _modded()..saves = GameSaves.unsupported());
    expect(pill, findsNothing, reason: 'the save row explains why');
    await _pumpLauncher(
      tester,
      _FrontDoorRepository(mods: [_performance()])..saves = GameSaves(),
    );
    expect(pill, findsNothing);
    await _pumpLauncher(tester, _modded(selected: 'vanilla'));
    expect(pill, findsNothing);
  });

  testWidgets('without a known save, the row says the save cannot be copied', (
    tester,
  ) async {
    final repository = _modded()..saves = GameSaves.unsupported();
    await _pumpLauncher(tester, repository);

    expect(
      find.text(
        'Gravity Gun and Opposite Day change the demo, the saved game and '
        "level select, but TopiaForge can't find Robotopia's save on this "
        'computer, so it cannot copy it before launch.',
      ),
      findsOneWidget,
    );
    expect(
      tester
          .widget<OutlinedButton>(find.byKey(const Key('restore-copy-button')))
          .onPressed,
      isNull,
    );
  });

  testWidgets('profiles that leave Robotopia as normal have no save row', (
    tester,
  ) async {
    await _pumpLauncher(tester, _FrontDoorRepository(mods: [_performance()]));
    expect(_saveRow, findsNothing);
  });

  testWidgets('Safe Mode has no save row', (tester) async {
    await _pumpLauncher(tester, _modded(selected: 'vanilla'));
    expect(_saveRow, findsNothing);
    expect(_saveNotice, findsNothing);
  });

  testWidgets('Restore a copy… lists copies by time, profile and mods, and '
      'confirms with the date', (tester) async {
    final repository = _modded()
      ..saves = GameSaves(
        copies: [
          _saveCopy('copy-2', _thisYear(11, 30, 18, 2)),
          _saveCopy(
            'copy-1',
            _thisYear(11, 29, 21, 15),
            profileId: null,
            mods: const [],
            beforeRestore: true,
          ),
        ],
      );
    await _pumpLauncher(tester, repository);

    await tester.tap(find.text('Restore a copy…'));
    await tester.pumpAndSettle();
    expect(find.text('Restore a copy'), findsOneWidget);
    expect(find.text('30 Nov 18:02'), findsOneWidget);
    expect(
      find.text(
        'Taken before launching Party night with Gravity Gun and Opposite Day',
      ),
      findsOneWidget,
    );
    expect(find.text('29 Nov 21:15 (before a restore)'), findsOneWidget);
    expect(find.text('The save a restore replaced'), findsOneWidget);
    expect(
      tester
          .widget<FilledButton>(find.byKey(const Key('choose-restore')))
          .onPressed,
      isNull,
      reason: 'nothing is chosen until the player picks a copy',
    );

    await _putBackFromList(tester, choose: '30 Nov 18:02');
    expect(find.text(_confirmation), findsOneWidget);
    await tester.tap(find.text('Cancel'));
    await tester.pumpAndSettle();
    expect(repository.restored, isEmpty);

    // A copy taken before a restore says so, in the list and when asked.
    await tester.tap(find.text('Restore a copy…'));
    await tester.pumpAndSettle();
    await _putBackFromList(tester, choose: '29 Nov 21:15 (before a restore)');
    expect(
      find.text(
        'Put back your Robotopia save from 29 Nov 21:15 (before a restore)? '
        'If you have a current save, TopiaForge copies it first.',
      ),
      findsOneWidget,
    );
    await tester.tap(find.text('Cancel'));
    await tester.pumpAndSettle();
    expect(repository.restored, isEmpty);

    await tester.tap(find.text('Restore a copy…'));
    await tester.pumpAndSettle();
    await _putBackFromList(tester, choose: '30 Nov 18:02');
    await tester.tap(find.byKey(const Key('confirm-restore')));
    await tester.pumpAndSettle();

    expect(repository.restored, ['copy-2']);
    expect(
      find.text('Your Robotopia save is back as it was in the copy you chose.'),
      findsWidgets,
    );
  });

  testWidgets('a refused restore says what to do', (tester) async {
    final copy = _saveCopy('copy-1', _thisYear(11, 30, 18, 2));
    const refusal =
        'Close Robotopia, then put the copy back. Your save was not changed.';
    final repository = _modded()
      ..saves = GameSaves(copies: [copy])
      ..restoreAnswer = GameSaveRestore(
        GameSaveRestoreOutcome.gameRunning,
        refusal,
        saves: GameSaves(copies: [copy]),
      );
    await _pumpLauncher(tester, repository);

    await tester.tap(find.text('Restore a copy…'));
    await tester.pumpAndSettle();
    await _putBackFromList(tester, choose: '30 Nov 18:02');
    await tester.tap(find.byKey(const Key('confirm-restore')));
    await tester.pumpAndSettle();

    expect(repository.restored, ['copy-1']);
    expect(find.text(refusal), findsWidgets);
  });

  GameSaves changedWithMods() {
    final before = _saveCopy('copy-1', _thisYear(11, 30, 18, 2));
    return GameSaves(
      copies: [before],
      lastChange: GameSaveChange(
        mods: const ['Gravity Gun', 'Opposite Day'],
        changedAt: _thisYear(11, 30, 19, 40),
        profileId: 'party',
        copy: before,
      ),
    );
  }

  const notice =
      'Your Robotopia save last changed with Gravity Gun and Opposite Day. '
      'Put back the copy from 30 Nov 18:02?';

  testWidgets('a profile that leaves Robotopia as normal offers the copy from '
      'before mods changed the save', (tester) async {
    final repository = _modded(selected: 'vanilla')..saves = changedWithMods();
    await _pumpLauncher(tester, repository);

    expect(find.text(notice), findsOneWidget);
    expect(_saveRow, findsNothing);

    await tester.tap(find.text('Restore…'));
    await tester.pumpAndSettle();
    // The copy from before is already chosen.
    await _putBackFromList(tester);
    expect(find.text(_confirmation), findsOneWidget);
    await tester.tap(find.byKey(const Key('confirm-restore')));
    await tester.pumpAndSettle();
    expect(repository.restored, ['copy-1']);
  });

  testWidgets('a restore without a refreshed list clears the old offer', (
    tester,
  ) async {
    const warning = 'Save restored. Reopen TopiaForge to refresh copies.';
    final repository = _modded(selected: 'vanilla')
      ..saves = changedWithMods()
      ..restoreAnswer = const GameSaveRestore(
        GameSaveRestoreOutcome.restored,
        warning,
      );
    await _pumpLauncher(tester, repository);
    expect(_saveNotice, findsOneWidget);
    await tester.tap(find.text('Restore…'));
    await tester.pumpAndSettle();
    await _putBackFromList(tester);
    await tester.tap(find.byKey(const Key('confirm-restore')));
    await tester.pumpAndSettle();
    expect(repository.restored, ['copy-1']);
    expect(_saveNotice, findsNothing);
    expect(find.text(warning), findsWidgets);
  });

  testWidgets('a failure says what to do, never where the files are', (
    tester,
  ) async {
    const folder = r'C:\Users\Sam\AppData\Roaming\TopiaForgeLauncher';
    final repository = _modded(selected: 'vanilla')
      ..saves = changedWithMods()
      ..failure = const FileSystemException('Cannot open file', folder);
    await _pumpLauncher(tester, repository);

    await tester.tap(find.text('Dismiss'));
    await tester.pumpAndSettle();
    expect(repository.dismissed, 1);
    expect(find.textContaining(r'C:\Users'), findsNothing);
    expect(find.textContaining('could not use its record'), findsWidgets);

    await tester.tap(find.text('Restore…'));
    await tester.pumpAndSettle();
    await _putBackFromList(tester);
    await tester.tap(find.byKey(const Key('confirm-restore')));
    await tester.pumpAndSettle();
    expect(repository.restored, ['copy-1']);
    expect(find.textContaining(r'C:\Users'), findsNothing);
    expect(find.textContaining('could not use its record'), findsWidgets);
  });

  testWidgets('the notice can be dismissed', (tester) async {
    final repository = _modded(selected: 'vanilla')..saves = changedWithMods();
    await _pumpLauncher(tester, repository);

    await tester.tap(find.text('Dismiss'));
    await tester.pumpAndSettle();
    expect(repository.dismissed, 1);
    expect(find.text(notice), findsNothing);
  });

  testWidgets('the notice waits while the selected profile changes the modes', (
    tester,
  ) async {
    final repository = _modded()..saves = changedWithMods();
    await _pumpLauncher(tester, repository);
    expect(_saveNotice, findsNothing);
    expect(_saveRow, findsOneWidget);
  });

  testWidgets('Profiles has Robotopia saves with the setting and Restore', (
    tester,
  ) async {
    final repository = _modded()
      ..saves = GameSaves(
        copies: [_saveCopy('copy-1', _thisYear(11, 30, 18, 2))],
      );
    await _pumpLauncher(tester, repository);
    await _openSection(tester, 'Profiles');

    expect(find.text('Robotopia saves'), findsOneWidget);
    final toggle = find.byKey(const Key('profile-copy-save-toggle'));
    await tester.ensureVisible(toggle);
    await tester.tap(toggle);
    await tester.pumpAndSettle();
    expect(
      repository.snapshot.profiles
          .firstWhere((profile) => profile.id == 'party')
          .launchSettings
          .copySaveBeforeLaunch,
      isFalse,
    );

    await tester.ensureVisible(find.text('Restore a copy…'));
    await tester.tap(find.text('Restore a copy…'));
    await tester.pumpAndSettle();
    expect(find.text('30 Nov 18:02'), findsOneWidget);
  });
}
