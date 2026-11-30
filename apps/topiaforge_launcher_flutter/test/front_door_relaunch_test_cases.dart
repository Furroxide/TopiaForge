part of 'front_door_test.dart';

const _restarting =
    'Robotopia asked to restart without mods. Starting it in Safe mode…';

/// Busy work animates its progress bar, so its frames are pumped by hand.
Future<void> _pumpBusyFrames(WidgetTester tester) async {
  for (var frame = 0; frame < 5; frame++) {
    await tester.pump(const Duration(milliseconds: 100));
  }
}

LauncherProfile _savedParty(_FrontDoorRepository repository) =>
    repository.snapshot.profiles.firstWhere((profile) => profile.id == 'party');

void _registerRelaunchTests() {
  testWidgets('when the game asks, it starts again in Safe Mode for that '
      'launch only', (tester) async {
    final repository = _modded();
    await _pumpLauncher(tester, repository);
    await tester.tap(find.text('LAUNCH'));
    await tester.pumpAndSettle();
    repository.acknowledge('request-1');
    await tester.pumpAndSettle();
    expect(repository.launched.single.launchSettings.safeMode, isFalse);
    // Choosing the profile again saves it, which stops the status line from
    // following that launch; the relaunch still follows it.
    await _openSection(tester, 'Profiles');
    await tester.tap(
      find.ancestor(of: find.text('party'), matching: find.byType(ListTile)),
    );
    await tester.pumpAndSettle();
    expect(find.text('Profile selected.'), findsWidgets);

    // The player chose Restart without mods: the game left its request for
    // the launch that started it, then quit.
    repository
      ..relaunch = RelaunchRequest(
        requestId: 'request-1',
        relaunchId: 'relaunch-1',
      )
      ..launchGate = Completer<void>();
    repository.exit('request-1');
    await _pumpBusyFrames(tester);
    expect(find.text(_restarting), findsWidgets);
    expect(repository.taken, ['request-1']);

    repository.launchGate!.complete();
    await tester.pumpAndSettle();
    expect(repository.launched, hasLength(2));
    final again = repository.launched.last;
    expect(again.id, 'party');
    expect(again.launchSettings.safeMode, isTrue);
    expect(again.enabledMods, repository.launched.first.enabledMods);
    expect(again.revision, repository.launched.first.revision);
    // The profile keeps its own setting: only that one launch was safe.
    expect(_savedParty(repository).launchSettings.safeMode, isFalse);
    await _openSection(tester, 'Home');
    expect(find.text('LAUNCH'), findsOneWidget);
  });

  testWidgets('a refused launch keeps the relaunch of the running game', (
    tester,
  ) async {
    final repository = _modded();
    await _pumpLauncher(tester, repository);
    await tester.tap(find.text('LAUNCH'));
    await tester.pumpAndSettle();
    repository.acknowledge('request-1');
    await tester.pumpAndSettle();
    // LAUNCH stays enabled while the game runs; the launcher refuses it.
    repository.refuseNext = true;
    await tester.tap(find.text('LAUNCH'));
    await tester.pumpAndSettle();
    expect(repository.refused, 1);

    repository.relaunch = RelaunchRequest(
      requestId: 'request-1',
      relaunchId: 'relaunch-1',
    );
    repository.exit('request-1');
    await tester.pumpAndSettle();
    expect(repository.taken, ['request-1']);
    expect(repository.launched, hasLength(2));
    expect(repository.launched.last.launchSettings.safeMode, isTrue);
  });

  testWidgets('a game that quits without asking is not started again', (
    tester,
  ) async {
    final repository = _modded();
    await _pumpLauncher(tester, repository);
    await tester.tap(find.text('LAUNCH'));
    await tester.pumpAndSettle();
    repository.acknowledge('request-1');
    await tester.pumpAndSettle();

    repository.exit('request-1');
    await tester.pumpAndSettle();
    repository.exit('request-1');
    await tester.pumpAndSettle();

    expect(repository.taken, ['request-1'], reason: 'taken once per exit');
    expect(repository.launched, hasLength(1));
    expect(find.text(_restarting), findsNothing);
  });

  testWidgets('a request for another launch is never acted on', (tester) async {
    final repository = _modded()
      ..relaunch = RelaunchRequest(
        requestId: 'request-9',
        relaunchId: 'relaunch-9',
      );
    await _pumpLauncher(tester, repository);
    await tester.tap(find.text('LAUNCH'));
    await tester.pumpAndSettle();
    repository.acknowledge('request-1');
    await tester.pumpAndSettle();

    repository.exit('request-1');
    await tester.pumpAndSettle();

    expect(repository.taken, ['request-1']);
    expect(repository.launched, hasLength(1));
  });
}
