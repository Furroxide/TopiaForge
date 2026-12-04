part of 'front_door_test.dart';

Finder _tilesAt(double size, {bool skipOffstage = true}) =>
    find.byWidgetPredicate(
      (widget) => widget is PackageIconTile && widget.size == size,
      skipOffstage: skipOffstage,
    );

void _registerPackageIconPlacementTests() {
  testWidgets('Mods rows use 40-point tiles with a 12-point text gap', (
    tester,
  ) async {
    await _pumpLauncher(
      tester,
      _FrontDoorRepository(mods: [_games(), _gravityGun()]),
    );
    await _openSection(tester, 'Mods');
    expect(_tilesAt(40), findsNWidgets(2));
    for (final element in _tilesAt(40).evaluate()) {
      final tile = element.widget as PackageIconTile;
      expect(tester.getSize(find.byWidget(tile)), const Size.square(40));
      final row = tester.widget<ListTile>(
        find.ancestor(of: find.byWidget(tile), matching: find.byType(ListTile)),
      );
      expect(row.horizontalTitleGap, 12);
    }
    expect(
      find.byWidgetPredicate(
        (widget) => widget is Icon && widget.semanticLabel == 'Enabled',
      ),
      findsNWidgets(2),
    );
    expect(tester.takeException(), isNull);
  });
  testWidgets('Start in gives game items a 24-point tile and Main menu none', (
    tester,
  ) async {
    await _pumpLauncher(
      tester,
      _FrontDoorRepository(mods: [_games(freePlay: true)]),
    );
    final picker = tester.widget<DropdownButtonFormField<String>>(
      find.byType(DropdownButtonFormField<String>).first,
    );
    // Open the menu: offstage selected-item copies must not affect layout checks.
    expect(picker, isNotNull);
    await tester.tap(find.byType(DropdownButtonFormField<String>).first);
    await tester.pumpAndSettle();
    final game = find
        .ancestor(of: find.text('Free Play').last, matching: find.byType(Row))
        .first;
    expect(find.descendant(of: game, matching: _tilesAt(24)), findsOneWidget);
    final iconRect = tester.getRect(
      find.descendant(of: game, matching: _tilesAt(24)),
    );
    final titleRect = tester.getRect(find.text('Free Play').last);
    expect(titleRect.left - iconRect.right, 10);
    final main = find.ancestor(
      of: find.text('Main menu').last,
      matching: find.byType(DropdownMenuItem<String>),
    );
    expect(
      find.descendant(of: main, matching: find.byType(PackageIconTile)),
      findsNothing,
    );
    expect(_tilesAt(56), findsNothing);
    expect(tester.takeException(), isNull);
  });
  testWidgets(
    'Home game hero has a top-aligned 56-point tile with a 16-point gap',
    (tester) async {
      await _pumpLauncher(
        tester,
        _FrontDoorRepository(
          mods: [_games()],
          profiles: [
            _profile(
              'default',
              'Default',
              mods: {_gamesPackage},
              selection: LaunchSelection.target(
                LaunchRequest(targetId: _zombiesTarget),
              ),
            ),
          ],
        ),
      );
      expect(_tilesAt(56), findsOneWidget);
      final icon = tester.getRect(_tilesAt(56));
      final title = tester.getRect(find.text('Ready for liftoff'));
      expect(icon.size, const Size.square(56));
      expect(icon.top, title.top);
      expect(title.left - icon.right, 16);
      expect(tester.widget<PackageIconTile>(_tilesAt(56)).letter, 'Z');
      expect(tester.takeException(), isNull);
    },
  );
  for (final safe in [false, true]) {
    testWidgets(
      'Home has no hero icon for ${safe ? 'Safe mode' : 'Main menu'}',
      (tester) async {
        await _pumpLauncher(
          tester,
          _FrontDoorRepository(
            mods: [_games()],
            profiles: [
              _profile(
                'default',
                'Default',
                mods: {_gamesPackage},
                safeMode: safe,
                selection: safe
                    ? LaunchSelection.target(
                        LaunchRequest(targetId: _zombiesTarget),
                      )
                    : const LaunchSelection.mainMenu(),
              ),
            ],
          ),
        );
        expect(_tilesAt(56), findsNothing);
        expect(tester.takeException(), isNull);
      },
    );
  }
  testWidgets(
    'a saved mixed-case target keeps its hero and canonical picker value',
    (tester) async {
      final repository = _FrontDoorRepository(
        mods: [_games()],
        profiles: [
          _profile(
            'default',
            'Default',
            mods: {_gamesPackage},
            selection: LaunchSelection.target(
              LaunchRequest(targetId: _zombiesTarget.toUpperCase()),
            ),
          ),
        ],
      );
      await _pumpLauncher(tester, repository);
      expect(_tilesAt(56), findsOneWidget);
      expect(
        find.text('Default profile · 1 mod enabled · Opens in Zombies'),
        findsOneWidget,
      );
      expect(find.textContaining('Unavailable:'), findsNothing);
      final picker = tester.widget<DropdownButtonFormField<String>>(
        find.byType(DropdownButtonFormField<String>).first,
      );
      expect(picker.initialValue, _zombiesTarget);
      expect(
        repository.snapshot.profiles.single.launchSelection.request!.targetId,
        _zombiesTarget.toUpperCase(),
        reason: 'Displaying a saved selection does not rewrite it',
      );
      await tester.tap(find.byType(DropdownButtonFormField<String>).first);
      await tester.pumpAndSettle();
      expect(find.textContaining('Unavailable:'), findsNothing);
      expect(_tilesAt(24), findsWidgets);
      expect(tester.takeException(), isNull);
    },
  );
}
