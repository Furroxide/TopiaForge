import 'dart:io';

import 'package:launcher_data/src/launch_staging_store.dart';
import 'package:launcher_data/src/launch_storage_keys.dart';
import 'package:launcher_domain/launcher_domain.dart';
import 'package:path/path.dart' as p;
import 'package:test/test.dart';

void main() {
  late Directory root;
  late Directory staging;
  late LaunchStagingStore store;

  File channel(String prefix, String id) => File(
    p.join(staging.path, '$prefix-${LaunchStorageKeys.request(id)}.json'),
  );

  Iterable<String> entries() =>
      staging.listSync().map((entry) => p.basename(entry.path));

  setUp(() {
    root = Directory(
      Directory.systemTemp
          .createTempSync('topiaforge-front-door-')
          .resolveSymbolicLinksSync(),
    );
    final game = Directory(p.join(root.path, 'game'))..createSync();
    staging = Directory(p.join(game.path, 'BepInEx', 'TopiaForge', 'staging'))
      ..createSync(recursive: true);
    store = LaunchStagingStore(game.path);
  });
  tearDown(() {
    if (root.existsSync()) root.deleteSync(recursive: true);
  });

  group('save copy', () {
    test('is staged at its channel name as the exact record text', () async {
      final record = SaveCopyRecord(
        requestId: 'request-1',
        status: SaveCopyStatus.copied,
        copiedAt: DateTime.utc(2026, 11, 30, 18, 2, 11),
      );
      final file = await store.writeSaveCopy(record);
      expect(file.path, channel('save-copy', 'request-1').path);
      expect(file.readAsStringSync(), LaunchTransport.writeSaveCopy(record));
    });

    test('a newer record replaces one the game has not taken', () async {
      await store.writeSaveCopy(
        SaveCopyRecord(requestId: 'request-1', status: SaveCopyStatus.failed),
      );
      final newer = SaveCopyRecord(
        requestId: 'request-1',
        status: SaveCopyStatus.noSave,
      );
      await store.writeSaveCopy(newer);
      expect(
        channel('save-copy', 'request-1').readAsStringSync(),
        LaunchTransport.writeSaveCopy(newer),
      );
      expect(entries(), [p.basename(channel('save-copy', 'request-1').path)]);
    });

    test('an untaken record is withdrawn only while unchanged', () async {
      final staged = SaveCopyRecord(
        requestId: 'request-1',
        status: SaveCopyStatus.off,
      );
      await store.writeSaveCopy(staged);
      final other = SaveCopyRecord(
        requestId: 'request-1',
        status: SaveCopyStatus.failed,
      );
      expect(await store.withdrawSaveCopy(other), isFalse);
      expect(channel('save-copy', 'request-1').existsSync(), isTrue);
      expect(await store.withdrawSaveCopy(staged), isTrue);
      expect(entries(), isEmpty);
      expect(await store.withdrawSaveCopy(staged), isFalse);
    });

    test("the launcher's sweep leaves the game's save-copy claims", () {
      final key = LaunchStorageKeys.request('request-1');
      final now = DateTime.utc(2026, 11, 30, 12);
      final stale = now.subtract(const Duration(hours: 2));
      final claim =
          'save-copy-$key.json.taking-'
          '${stale.millisecondsSinceEpoch}-${'b' * 32}';
      File(p.join(staging.path, claim)).writeAsStringSync('{}');
      expect(store.sweepStaleClaims(now: now), 0);
      expect(entries(), [claim]);
    });
  });

  group('relaunch request', () {
    RelaunchRequest request(String requestId) =>
        RelaunchRequest(requestId: requestId, relaunchId: 'relaunch-1');

    test('is taken once and removed', () async {
      channel('relaunch-request', 'request-1').writeAsStringSync(
        LaunchTransport.writeRelaunchRequest(request('request-1')),
      );
      final taken = await store.takeRelaunchRequest('request-1');
      expect(taken?.relaunchId, 'relaunch-1');
      expect(taken?.mode, RelaunchMode.safe);
      expect(entries(), isEmpty);
      expect(await store.takeRelaunchRequest('request-1'), isNull);
    });

    test('a request naming another process is removed unread', () async {
      channel('relaunch-request', 'request-1').writeAsStringSync(
        LaunchTransport.writeRelaunchRequest(request('request-2')),
      );
      expect(await store.takeRelaunchRequest('request-1'), isNull);
      expect(entries(), isEmpty);
    });

    test('a malformed request is removed without being acted on', () async {
      channel('relaunch-request', 'request-1').writeAsStringSync('{"mode":1}');
      expect(await store.takeRelaunchRequest('request-1'), isNull);
      expect(entries(), isEmpty);
    });

    test('no request is no relaunch', () async {
      expect(await store.takeRelaunchRequest('request-1'), isNull);
    });

    test('a stale relaunch claim is swept, a fresh one is kept', () {
      final key = LaunchStorageKeys.request('request-1');
      final now = DateTime.utc(2026, 11, 30, 12);
      final stale = now.subtract(const Duration(hours: 2));
      final fresh = now.subtract(const Duration(minutes: 5));
      String claim(DateTime at) =>
          'relaunch-request-$key.json.taking-'
          '${at.millisecondsSinceEpoch}-${'a' * 32}';
      File(p.join(staging.path, claim(stale))).writeAsStringSync('{}');
      File(p.join(staging.path, claim(fresh))).writeAsStringSync('{}');
      expect(store.sweepStaleClaims(now: now), 1);
      expect(entries(), [claim(fresh)]);
    });
  });
}
