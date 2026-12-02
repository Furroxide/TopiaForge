part of 'widget_test.dart';

void _registerHomeLaunchTests(_PumpHome pumpHome) {
  testWidgets(
    'first run links to bundled packages when no mods are installed',
    (tester) async {
      final package = RegistryMod(
        manifest: _manifest('bundled.mod', version: '0.2.0'),
        downloadUrl: 'file:///dist/bundled.topiaforgemod',
        sourceName: 'Bundled Local Packages',
      );
      final repository = _FakeLauncherRepository(
        snapshot: _readySnapshot(registryMods: [package]),
      );
      await pumpHome(tester, repository);
      await tester.tap(find.text('Browse mods'));
      await tester.pumpAndSettle();

      expect(find.text(package.manifest.name), findsOneWidget);
      expect(find.textContaining('Bundled Local Packages'), findsOneWidget);
      expect(find.widgetWithText(OutlinedButton, 'Preview'), findsOneWidget);
      expect(repository.installPackageCount, 0);
    },
  );

  testWidgets('home target picker starts the declared target', (tester) async {
    final repository = _FakeLauncherRepository(
      snapshot: _readySnapshot(installedMods: _declaredLaunchMods()),
    );
    await pumpHome(tester, repository);
    expect(find.text('LAUNCH'), findsOneWidget);
    await tester.tap(find.byType(DropdownButtonFormField<String>).first);
    await tester.pumpAndSettle();
    await tester.tap(find.text('Zombies').last);
    await tester.pumpAndSettle();
    expect(find.text('LAUNCH'), findsOneWidget);
    final saved = repository.savedProfiles.single.launchSelection;
    expect(saved.kind, LaunchSelectionKind.target);
    expect(saved.request!.targetId, _targetId);
    expect(saved.request!.worldOverride, isNull);
    expect(saved.request!.transitionOverride, isNull);
    expect(repository.savedProfiles.single.revision, greaterThan(0));
  });

  testWidgets('home target picker explicitly returns to main menu', (
    tester,
  ) async {
    final profile = LauncherProfile.defaultProfile().copyWith(
      launchSelection: LaunchSelection.target(
        LaunchRequest(targetId: _targetId),
      ),
    );
    final repository = _FakeLauncherRepository(
      snapshot: _readySnapshot(
        profiles: [profile],
        installedMods: _declaredLaunchMods(),
      ),
    );
    await pumpHome(tester, repository);
    expect(find.text('LAUNCH'), findsOneWidget);
    await tester.tap(find.byType(DropdownButtonFormField<String>).first);
    await tester.pumpAndSettle();
    await tester.tap(find.text('Main menu').last);
    await tester.pumpAndSettle();
    expect(find.text('LAUNCH'), findsOneWidget);
    expect(
      repository.savedProfiles.single.launchSelection.kind,
      LaunchSelectionKind.mainMenu,
    );
  });

  testWidgets('conflicting mods block launch and say so', (tester) async {
    final repository = _FakeLauncherRepository(
      snapshot: _readySnapshot(installedMods: _conflictingMods()),
    );
    await pumpHome(tester, repository);
    expect(find.text('Mods need attention'), findsOneWidget);
    expect(find.text('Almost ready'), findsNothing);
    final button = tester.widget<GlowButton>(find.byType(GlowButton));
    expect(button.onPressed, isNull);
    expect(find.text('0 of 2 mods enabled'), findsOneWidget);
  });

  testWidgets('shows a rejected launch status once', (tester) async {
    const message = 'The profile changed on disk. Reload it before launching.';
    final repository = _FakeLauncherRepository(snapshot: _readySnapshot())
      ..launchResult = const LaunchResult(started: false, message: message);
    await pumpHome(tester, repository);

    await tester.tap(find.text('LAUNCH'));
    await tester.pumpAndSettle();

    final status = find.text(message);
    expect(status, findsOneWidget);
    expect(tester.widget<Text>(status).style?.color, TopiaForgePalette.danger);
  });

  testWidgets('confirms restart before relaunching TopiaForge', (tester) async {
    final repository = _FakeLauncherRepository(
      snapshot: _updateSnapshot(needsRepair: true),
    );
    await tester.pumpWidget(TopiaForgeLauncherApp(repository: repository));
    await tester.pumpAndSettle();

    await tester.tap(find.text('Mods'));
    await tester.pumpAndSettle();

    await tester.tap(find.text('Restart').first);
    await tester.pumpAndSettle();

    expect(find.text('Restart TopiaForge?'), findsOneWidget);
    expect(repository.restartCount, 0);

    await tester.tap(find.widgetWithText(FilledButton, 'Restart'));
    await tester.pumpAndSettle();

    expect(repository.installOrRepairRuntimeCount, 1);
    expect(repository.restartCount, 1);
    expect(find.textContaining('session start is unconfirmed'), findsOneWidget);
  });
  testWidgets('a restart that had to stop the game says this start is in '
      'safe mode', (tester) async {
    const replaced = ReplacedGame(ReplacedGameExit.stopped, safeMode: true);
    final repository =
        _FakeLauncherRepository(snapshot: _updateSnapshot(needsRepair: true))
          ..restartResult = const LaunchResult(
            started: true,
            message: 'Restarted TopiaForge.',
            replacedGame: replaced,
          );
    await tester.pumpWidget(TopiaForgeLauncherApp(repository: repository));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Mods'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Restart').first);
    await tester.pumpAndSettle();
    await tester.tap(find.widgetWithText(FilledButton, 'Restart'));
    await tester.pumpAndSettle();

    expect(repository.restartCount, 1);
    expect(find.textContaining(replaced.message()), findsOneWidget);
    expect(find.textContaining('session start is unconfirmed'), findsOneWidget);
  });
  testWidgets('a restart says the running game is asked to quit while it '
      'waits for it', (tester) async {
    final gate = Completer<void>();
    final repository = _FakeLauncherRepository(
      snapshot: _updateSnapshot(needsRepair: true),
    )..restartGate = gate;
    await tester.pumpWidget(TopiaForgeLauncherApp(repository: repository));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Mods'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Restart').first);
    await tester.pumpAndSettle();
    await tester.tap(find.widgetWithText(FilledButton, 'Restart'));
    // Busy work animates its progress bar, so the frames are pumped by hand.
    for (var frame = 0; frame < 5; frame++) {
      await tester.pump(const Duration(milliseconds: 100));
    }

    expect(repository.restartCount, 1);
    expect(
      find.textContaining('Asking the running game to quit'),
      findsWidgets,
    );
    gate.complete();
    await tester.pumpAndSettle();
    expect(
      find.textContaining('Asking the running game to quit'),
      findsNothing,
    );
    expect(find.textContaining('session start is unconfirmed'), findsOneWidget);
  });
}
