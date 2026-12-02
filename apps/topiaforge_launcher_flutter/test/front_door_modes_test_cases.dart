part of 'front_door_test.dart';

final _modesPill = find.byKey(const Key('native-modes-pill'));

String _pillLabel(WidgetTester tester) =>
    tester.widget<StatusPill>(_modesPill).label;

String _opensOn(WidgetTester tester, String key) =>
    tester.widget<Text>(find.byKey(ValueKey(key))).data!;

void _registerNativeModesTests() {
  testWidgets('a profile whose mods change Robotopia says so before launch', (
    tester,
  ) async {
    final repository = _FrontDoorRepository(
      mods: [_gravityGun(), _oppositeDay(), _performance()],
    );
    await _pumpLauncher(tester, repository);

    expect(find.text('Ready for liftoff'), findsOneWidget);
    expect(find.text('Start in'), findsOneWidget);
    expect(find.text('Launch target'), findsNothing);
    expect(
      find.text('Default profile · 3 mods enabled · Opens the main menu'),
      findsOneWidget,
    );
    expect(
      find.text("Robotopia's own modes, changed by 2 mods"),
      findsOneWidget,
    );
    expect(_pillLabel(tester), "Robotopia's modes: changed by 2 mods");
    expect(
      find.byTooltip(
        'Gravity Gun and Opposite Day change the demo, the saved game and '
        'level select. Open Mods to see what each one does.',
      ),
      findsOneWidget,
    );
    expect(
      _opensOn(tester, 'profile-opens-default'),
      "Main menu · Robotopia's modes changed by 2 mods",
    );

    await tester.tap(_modesPill);
    await tester.pumpAndSettle();
    expect(find.text('Search installed mods'), findsOneWidget);
  });

  testWidgets('main menu names the games first, then the modes', (
    tester,
  ) async {
    final repository = _FrontDoorRepository(
      mods: [_games(freePlay: true), _gravityGun()],
    );
    await _pumpLauncher(tester, repository);

    expect(
      find.text(
        "Pick from 2 games, or Robotopia's own modes (changed by 1 mod)",
      ),
      findsOneWidget,
    );
    expect(_pillLabel(tester), "Robotopia's modes: changed by 1 mod");
    expect(find.byKey(const Key('launch-target-details')), findsNothing);
    expect(
      find.byTooltip(
        'Gravity Gun changes the demo, the saved game and level select. '
        'Open Mods to see what each one does.',
      ),
      findsOneWidget,
    );

    await tester.tap(find.byType(DropdownButtonFormField<String>).first);
    await tester.pumpAndSettle();
    await tester.tap(find.text('Zombies').last);
    await tester.pumpAndSettle();

    expect(
      repository.snapshot.profiles.single.launchSelection.kind,
      LaunchSelectionKind.target,
    );
    expect(
      find.text('Default profile · 2 mods enabled · Opens in Zombies'),
      findsOneWidget,
    );
    expect(_opensOn(tester, 'profile-opens-default'), 'Opens in Zombies');
    expect(find.textContaining('Pick from 2 games'), findsNothing);
  });

  testWidgets('Robotopia as normal adds no pill', (tester) async {
    final repository = _FrontDoorRepository(mods: [_games(), _performance()]);
    await _pumpLauncher(tester, repository);

    expect(_modesPill, findsNothing);
    expect(
      find.text("Pick Zombies, or Robotopia's own modes (as normal)"),
      findsOneWidget,
    );
    expect(
      _opensOn(tester, 'profile-opens-default'),
      'Main menu · Robotopia as normal',
    );
  });

  testWidgets('without games, main menu holds Robotopia as normal', (
    tester,
  ) async {
    await _pumpLauncher(tester, _FrontDoorRepository(mods: [_performance()]));

    expect(_modesPill, findsNothing);
    expect(find.text("Robotopia's own modes, as normal"), findsOneWidget);
  });

  testWidgets('a mod that cannot run in Robotopia turns its modes off', (
    tester,
  ) async {
    final repository = _FrontDoorRepository(mods: [_strict(), _gravityGun()]);
    await _pumpLauncher(tester, repository);

    expect(_pillLabel(tester), "Robotopia's modes: off");
    expect(tester.widget<StatusPill>(_modesPill).tone, StatusTone.danger);
    expect(
      find.byTooltip(
        "Strict Mod can't run in the demo, the saved game or level select, "
        'so they are off in this profile. Turn that mod off in Mods to play '
        'them.',
      ),
      findsOneWidget,
    );
    expect(
      find.text("Robotopia's own modes are off in this profile"),
      findsOneWidget,
    );
    expect(
      _opensOn(tester, 'profile-opens-default'),
      "Main menu · Robotopia's modes off",
    );
  });

  testWidgets('games stay a pick when a mod turns Robotopia off', (
    tester,
  ) async {
    await _pumpLauncher(
      tester,
      _FrontDoorRepository(mods: [_games(freePlay: true), _strict()]),
    );
    expect(
      find.text(
        "Pick from 2 games. Robotopia's own modes are off in this profile",
      ),
      findsOneWidget,
    );
    expect(find.textContaining("Robotopia's own modes (off"), findsNothing);
  });

  testWidgets('Safe Mode opens Robotopia as normal, whatever the mods', (
    tester,
  ) async {
    final repository = _FrontDoorRepository(
      mods: [_gravityGun(), _games()],
      profiles: [
        _profile(
          'vanilla',
          'Vanilla',
          mods: {'example.gravitygun', _gamesPackage},
          safeMode: true,
        ),
      ],
      selectedProfileId: 'vanilla',
    );
    await _pumpLauncher(tester, repository);

    expect(
      find.text(
        'Vanilla profile · 0 mods enabled · Opens Robotopia in Safe mode',
      ),
      findsOneWidget,
    );
    expect(_modesPill, findsNothing);
    expect(find.text("Robotopia's own modes, as normal"), findsOneWidget);
    expect(
      _opensOn(tester, 'profile-opens-vanilla'),
      'Safe mode · Robotopia as normal',
    );
  });

  testWidgets('Profiles says where each profile opens', (tester) async {
    final repository = _FrontDoorRepository(
      mods: [_games(), _gravityGun()],
      profiles: [
        LauncherProfile.defaultProfile(),
        _profile(
          'party',
          'Party night',
          mods: {_gamesPackage},
          selection: LaunchSelection.target(
            LaunchRequest(targetId: _zombiesTarget),
          ),
        ),
        _profile('vanilla', 'Vanilla', safeMode: true),
      ],
    );
    await _pumpLauncher(tester, repository);
    await _openSection(tester, 'Profiles');

    expect(
      _opensOn(tester, 'profiles-opens-default'),
      "Main menu · Robotopia's modes changed by 1 mod",
    );
    expect(_opensOn(tester, 'profiles-opens-party'), 'Opens in Zombies');
    expect(
      _opensOn(tester, 'profiles-opens-vanilla'),
      'Safe mode · Robotopia as normal',
    );
  });

  testWidgets('Mods gives each mod one chip and a plain detail line', (
    tester,
  ) async {
    final repository = _FrontDoorRepository(
      mods: [
        _gravityGun(),
        _strict(),
        _games(),
        _performance(),
        _mod('example.robotkit', 'RobotKit', nativeModes: 'unaffected'),
        _mod('example.mystery', 'Mystery Mod'),
      ],
    );
    await _pumpLauncher(tester, repository);
    await _openSection(tester, 'Mods');

    expect(find.text("Changes Robotopia's modes"), findsNWidgets(2));
    expect(find.text("Turns Robotopia's modes off"), findsOneWidget);
    expect(find.text('Runs in its own game'), findsOneWidget);
    expect(find.text('No gameplay change'), findsNWidgets(2));
    expect(
      tester
          .widget<StatusPill>(
            find.widgetWithText(StatusPill, 'Runs in its own game'),
          )
          .tone,
      StatusTone.info,
    );

    String detail() => tester
        .widget<Text>(find.byKey(const Key('mod-native-modes-line')))
        .data!;
    expect(detail(), "Robotopia's own modes: changed (declared by the author)");
    for (final (name, line) in [
      ('Mystery Mod', "Robotopia's own modes: changed (inferred)"),
      ('Zombies', "Robotopia's own modes: as normal (inferred)"),
      (
        'Performance',
        "Robotopia's own modes: as normal (declared by the author)",
      ),
      ('RobotKit', "Robotopia's own modes: as normal (declared by the author)"),
      (
        'Strict Mod',
        "Robotopia's own modes: turned off (declared by the author)",
      ),
    ]) {
      await tester.tap(find.text(name).first);
      await tester.pumpAndSettle();
      expect(detail(), line, reason: name);
    }
  });
}
