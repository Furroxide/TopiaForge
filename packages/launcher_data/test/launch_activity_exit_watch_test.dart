import 'dart:convert';
import 'dart:io';

import 'package:launcher_data/src/launch_activity_monitor.dart';
import 'package:launcher_data/src/launch_staging_store.dart';
import 'package:launcher_data/src/launch_storage_keys.dart';
import 'package:launcher_domain/launcher_domain.dart';
import 'package:path/path.dart' as p;
import 'package:test/test.dart';

/// A launch that loads mods is watched until its game exits, after its
/// outcome is in; any other launch stops at its outcome, as before.
void main() {
  late Directory root;
  late Directory staging;
  late bool? alive;
  late List<LaunchActivity> updates;

  LaunchActivityMonitor monitor({required bool watchUntilExit}) =>
      LaunchActivityMonitor(
        store: LaunchStagingStore(root.path),
        current: LaunchActivity(
          requestId: 'request',
          profileId: 'profile',
          profileRevision: 1,
          installIdentity: root.path,
          packageDigest: '0123456789abcdef',
          command: 'main-menu',
          process: LaunchProcessIdentity(
            pid: 123,
            startTimeUtc: DateTime.utc(2026),
            executablePath: p.join(root.path, 'game.exe'),
          ),
        ),
        onChanged: updates.add,
        processAlive: (_) async => alive,
        elapsed: () => Duration.zero,
        watchUntilExit: watchUntilExit,
      );

  void outcome(String status, int sequence) =>
      File(
        p.join(
          staging.path,
          'launch-outcome-${LaunchStorageKeys.request('request')}.json',
        ),
      ).writeAsStringSync(
        jsonEncode(
          LaunchOutcome(
            kind: 'launch',
            requestId: 'request',
            command: 'main-menu',
            sequence: sequence,
            phase: 'idle',
            status: status,
            error: status == 'failed'
                ? LaunchOperationError(code: 'external', message: 'later')
                : null,
          ).toJson(),
        ),
      );

  setUp(() {
    root = Directory(
      Directory.systemTemp
          .createTempSync('topiaforge-exit-watch-')
          .resolveSymbolicLinksSync(),
    );
    staging = Directory(p.join(root.path, 'BepInEx', 'TopiaForge', 'staging'))
      ..createSync(recursive: true);
    alive = true;
    updates = [];
  });
  tearDown(() => root.deleteSync(recursive: true));

  test('a launch that loads mods is watched past its outcome until the game '
      'exits', () async {
    final watcher = monitor(watchUntilExit: true);
    addTearDown(watcher.dispose);
    outcome('succeeded', 1);
    await watcher.pollOnce();
    expect(watcher.current.launchOutcome?.status, 'succeeded');
    expect(watcher.finished, isFalse);

    // Once the outcome is in, nothing more is read: it stays as reported.
    outcome('failed', 2);
    await watcher.pollOnce();
    expect(watcher.current.launchOutcome?.status, 'succeeded');
    expect(watcher.current.processExited, isFalse);

    alive = false;
    await watcher.pollOnce();
    expect(watcher.finished, isTrue);
    expect(updates.last.processExited, isTrue);
    expect(updates.last.launchOutcome?.status, 'succeeded');
  });

  test('an unknown liveness is not an exit', () async {
    final watcher = monitor(watchUntilExit: true);
    addTearDown(watcher.dispose);
    outcome('succeeded', 1);
    await watcher.pollOnce();
    alive = null;
    await watcher.pollOnce();
    expect(watcher.finished, isFalse);
    expect(watcher.current.processExited, isFalse);
  });

  test('any other launch stops watching at its outcome', () async {
    final watcher = monitor(watchUntilExit: false);
    addTearDown(watcher.dispose);
    outcome('succeeded', 1);
    await watcher.pollOnce();
    expect(watcher.finished, isTrue);
    alive = false;
    await watcher.pollOnce();
    expect(watcher.current.processExited, isFalse);
  });
}
