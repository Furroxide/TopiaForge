import 'dart:convert';
import 'dart:io';

import 'package:launcher_data/src/game_saves.dart';
import 'package:launcher_domain/launcher_domain.dart';
import 'package:path/path.dart' as p;
import 'package:test/test.dart';

/// The game's per-user folder in a temporary root, with the save and the
/// files the game keeps beside it, and the launcher's folder for copies.
final class _Fixture {
  _Fixture()
    : root = Directory.systemTemp.createTempSync('topiaforge-save-copies-');

  final Directory root;
  late final Directory game = Directory(p.join(root.path, 'game-data'))
    ..createSync();
  late final File save = File(p.join(game.path, GameSaveLocation.fileName));
  late final String folder = p.join(root.path, 'launcher', 'save-copies');
  final DateTime start = DateTime.utc(2026, 11, 30, 17, 2);
  late DateTime _next = start;

  DateTime clock() {
    final now = _next;
    _next = _next.add(const Duration(minutes: 1));
    return now;
  }

  GameSaveCopies copies() => GameSaveCopies(
    location: GameSaveLocation(game.path),
    folder: folder,
    clock: clock,
  );

  /// The sign-in, analytics, crash state and log the game keeps beside its
  /// save; none of them may ever be read, copied or moved.
  static const neighbours = {
    'robo_token.json': '{"token":"Sam sign-in"}',
    'PostHog/queue.json': 'PostHog analytics state',
    'Sentry/session.json': 'Sentry crash state',
    'SentryNative/last_crash': 'SentryNative crash state',
    'Player.log': 'Player log',
  };

  void writeNeighbours() {
    for (final entry in neighbours.entries) {
      File(p.joinAll([game.path, ...entry.key.split('/')]))
        ..parent.createSync(recursive: true)
        ..writeAsStringSync(entry.value);
    }
  }

  /// Every file in the game's folder but the save, with its bytes and time.
  Map<String, (String, DateTime)> neighbourFiles() => {
    for (final file in game.listSync(recursive: true).whereType<File>())
      if (p.basename(file.path) != GameSaveLocation.fileName)
        p.relative(file.path, from: game.path): (
          file.readAsStringSync(),
          file.lastModifiedSync(),
        ),
  };

  /// On Windows a locked file cannot be read through another handle, so a
  /// copy or listing that opened one would fail.
  Future<List<RandomAccessFile>> lockNeighbours() async {
    if (!Platform.isWindows) return const [];
    return [
      for (final name in neighbours.keys)
        await (await File(
          p.joinAll([game.path, ...name.split('/')]),
        ).open(mode: FileMode.append)).lock(),
    ];
  }

  List<File> copyFiles() => Directory(folder).existsSync()
      ? [
          for (final entry in Directory(folder).listSync())
            if (entry is File && p.basename(entry.path).startsWith('save-'))
              entry,
        ]
      : const [];

  Future<String> copyText(GameSaveCopy copy) =>
      File(p.join(folder, copy.id)).readAsString();
}

Future<GameSaveProtection> _protect(
  GameSaveCopies copies,
  String requestId, {
  List<String> mods = const ['Gravity Gun', 'Opposite Day'],
  bool enabled = true,
}) => copies.protect(
  requestId: requestId,
  profileId: 'party',
  mods: mods,
  enabled: enabled,
);

void main() {
  late _Fixture fixture;
  late GameSaveCopies copies;

  setUp(() {
    fixture = _Fixture();
    copies = fixture.copies();
  });
  tearDown(() => fixture.root.deleteSync(recursive: true));

  group('before a modded launch', () {
    test('copies the save and nothing beside it', () async {
      fixture.writeNeighbours();
      fixture.save.writeAsBytesSync(gzip.encode(utf8.encode('save A')));
      final before = fixture.neighbourFiles();
      final locks = await fixture.lockNeighbours();
      late GameSaveProtection result;
      late GameSaveRestore restore;
      try {
        result = await _protect(copies, 'run-1');
        fixture.save.writeAsBytesSync(gzip.encode(utf8.encode('save B')));
        final copy = (await copies.read()).copies.single;
        restore = await copies.restore(copy.id);
      } finally {
        for (final lock in locks) {
          await lock.close();
        }
      }

      expect(result.status, SaveCopyStatus.copied, reason: '${result.error}');
      expect(result.copiedAt, fixture.start);
      expect(restore.restored, isTrue, reason: restore.message);
      expect(fixture.neighbourFiles(), before);
      final names = [
        for (final entry in Directory(fixture.game.path).listSync())
          p.basename(entry.path),
      ]..sort();
      expect(names, [
        'Player.log',
        'PostHog',
        'Sentry',
        'SentryNative',
        GameSaveLocation.fileName,
        'robo_token.json',
      ]);
      for (final file in Directory(
        fixture.folder,
      ).listSync().whereType<File>()) {
        final text = latin1.decode(file.readAsBytesSync());
        for (final secret in _Fixture.neighbours.values) {
          expect(text, isNot(contains(secret)), reason: file.path);
        }
      }
    });

    test('keeps the newest ten copies', () async {
      for (var run = 0; run < 12; run++) {
        fixture.save.writeAsStringSync('save $run');
        final result = await _protect(copies, 'run-$run');
        expect(result.status, SaveCopyStatus.copied);
      }
      final kept = (await copies.read()).copies;
      expect(kept, hasLength(GameSaves.kept));
      expect(fixture.copyFiles(), hasLength(GameSaves.kept));
      expect(await Future.wait(kept.map(fixture.copyText)), [
        for (var run = 11; run >= 2; run--) 'save $run',
      ]);
    });

    test('takes no new copy of a save equal to the newest copy', () async {
      fixture.save.writeAsStringSync('unchanged');
      final first = await _protect(copies, 'run-1');
      final second = await _protect(copies, 'run-2');
      expect(first.status, SaveCopyStatus.copied);
      expect(second.status, SaveCopyStatus.unchanged);
      expect(second.copiedAt, first.copiedAt);
      expect(fixture.copyFiles(), hasLength(1));
    });

    test('says there is no save yet, and writes nothing', () async {
      final result = await _protect(copies, 'run-1');
      expect(result.status, SaveCopyStatus.noSave);
      expect(result.copiedAt, isNull);
      expect(Directory(fixture.folder).existsSync(), isFalse);
    });

    test('says copies are off when the player turned them off', () async {
      fixture.save.writeAsStringSync('save');
      final result = await _protect(copies, 'run-1', enabled: false);
      expect(result.status, SaveCopyStatus.off);
      expect(Directory(fixture.folder).existsSync(), isFalse);
    });

    test('is unsupported where the save cannot be found', () async {
      final nowhere = GameSaveCopies(
        location: GameSaveLocation.unsupported,
        folder: fixture.folder,
      );
      expect(
        (await _protect(nowhere, 'run-1')).status,
        SaveCopyStatus.unsupported,
      );
      expect((await nowhere.read()).supported, isFalse);
      expect(
        (await nowhere.restore('any')).outcome,
        GameSaveRestoreOutcome.unsupported,
      );
    });

    test('reports a failure and leaves the save alone', () async {
      fixture.save.writeAsStringSync('save');
      File(fixture.folder)
        ..parent.createSync(recursive: true)
        ..writeAsStringSync('in the way');
      final result = await _protect(copies, 'run-1');
      expect(result.status, SaveCopyStatus.failed);
      expect(result.error, isA<FileSystemException>());
      expect(fixture.save.readAsStringSync(), 'save');
    });

    test('never copies a save that is not a regular file', () async {
      Directory(fixture.save.path).createSync();
      final result = await _protect(copies, 'run-1');
      expect(result.status, SaveCopyStatus.failed);
      expect(fixture.copyFiles(), isEmpty);
    });

    test('sets an unreadable index aside and goes on copying', () async {
      Directory(fixture.folder).createSync(recursive: true);
      File(p.join(fixture.folder, 'index.json')).writeAsStringSync('{"no');
      fixture.save.writeAsStringSync('save');
      expect((await _protect(copies, 'run-1')).status, SaveCopyStatus.copied);
      expect(
        Directory(
          fixture.folder,
        ).listSync().map((entry) => p.basename(entry.path)),
        contains(startsWith('index.unreadable-')),
      );
    });

    test('an index can never point outside its folder', () async {
      fixture.writeNeighbours();
      Directory(fixture.folder).createSync(recursive: true);
      File(p.join(fixture.folder, 'index.json')).writeAsStringSync(
        jsonEncode({
          'schemaVersion': 1,
          'copies': [
            {
              'file': '../../game-data/robo_token.json',
              'copiedAtUtc': '2026-11-30T17:02:00Z',
              'sha256': '0' * 64,
              'mods': <String>[],
            },
          ],
        }),
      );
      expect((await copies.read()).copies, isEmpty);
      expect(
        (await copies.restore('../../game-data/robo_token.json')).outcome,
        GameSaveRestoreOutcome.missingCopy,
      );
      expect(fixture.save.existsSync(), isFalse);
    });
  });

  group('putting a copy back', () {
    test('copies the current save first, so it can be undone', () async {
      fixture.save.writeAsStringSync('save A');
      await _protect(copies, 'run-1');
      fixture.save.writeAsStringSync('save B');
      final copyA = (await copies.read()).copies.single;

      final restore = await copies.restore(copyA.id);
      expect(restore.outcome, GameSaveRestoreOutcome.restored);
      expect(fixture.save.readAsStringSync(), 'save A');
      final kept = restore.saves!.copies;
      expect(kept, hasLength(2));
      expect(kept.first.beforeRestore, isTrue);
      expect(await fixture.copyText(kept.first), 'save B');

      final undo = await copies.restore(kept.first.id);
      expect(undo.restored, isTrue, reason: undo.message);
      expect(fixture.save.readAsStringSync(), 'save B');
      expect(
        Directory(
          fixture.game.path,
        ).listSync().map((entry) => p.basename(entry.path)),
        [GameSaveLocation.fileName],
      );
    });

    test('never puts back a damaged copy', () async {
      fixture.save.writeAsStringSync('save A');
      await _protect(copies, 'run-1');
      fixture.save.writeAsStringSync('save B');
      final copy = (await copies.read()).copies.single;
      File(p.join(fixture.folder, copy.id)).writeAsStringSync('damaged');
      final restore = await copies.restore(copy.id);
      expect(restore.outcome, GameSaveRestoreOutcome.missingCopy);
      expect(fixture.save.readAsStringSync(), 'save B');
    });

    test('puts back the oldest of ten copies', () async {
      for (var run = 0; run < GameSaves.kept; run++) {
        fixture.save.writeAsStringSync('save $run');
        await _protect(copies, 'run-$run');
      }
      fixture.save.writeAsStringSync('latest');
      final oldest = (await copies.read()).copies.last;
      final restore = await copies.restore(oldest.id);
      expect(restore.restored, isTrue, reason: restore.message);
      expect(fixture.save.readAsStringSync(), 'save 0');
      expect(restore.saves!.copies, hasLength(GameSaves.kept));
      expect(fixture.copyFiles(), hasLength(GameSaves.kept));
    });
  });

  group('made with mods', () {
    test('a run that changed the save is recorded with its mods', () async {
      fixture.save.writeAsStringSync('before');
      await _protect(copies, 'run-1');
      expect(await copies.hasUnsettledLaunches(), isTrue);
      fixture.save.writeAsStringSync('after');
      await copies.settleLaunch('run-1');
      expect(await copies.hasUnsettledLaunches(), isFalse);

      final saves = await copies.read();
      final change = saves.lastChange!;
      expect(change.mods, ['Gravity Gun', 'Opposite Day']);
      expect(change.profileId, 'party');
      expect(change.copy.id, saves.copies.single.id);
      expect(change.copy.copiedAt, fixture.start);
      expect(change.changedAt.isAfter(fixture.start), isTrue);

      expect((await copies.dismissChange()).lastChange, isNull);
      expect((await copies.read()).lastChange, isNull);
    });

    test('a run that left the save as it was records nothing', () async {
      fixture.save.writeAsStringSync('same');
      await _protect(copies, 'run-1');
      await copies.settleLaunch('run-1');
      expect((await copies.read()).lastChange, isNull);
    });

    test('a later change makes the record stale', () async {
      fixture.save.writeAsStringSync('before');
      await _protect(copies, 'run-1');
      fixture.save.writeAsStringSync('after');
      await copies.settleLaunch('run-1');
      expect((await copies.read()).lastChange, isNotNull);
      fixture.save.writeAsStringSync('played without mods');
      expect((await copies.read()).lastChange, isNull);
    });

    test('a run whose exit went unseen is checked on the next look', () async {
      fixture.save.writeAsStringSync('before');
      await _protect(copies, 'run-1');
      fixture.save.writeAsStringSync('after');
      await copies.settleUnseenExits();
      expect((await copies.read()).lastChange?.mods, [
        'Gravity Gun',
        'Opposite Day',
      ]);
    });

    test('a restore labels the save it copies first with those mods', () async {
      fixture.save.writeAsStringSync('before');
      await _protect(copies, 'run-1');
      fixture.save.writeAsStringSync('after');
      await copies.settleLaunch('run-1');
      final before = (await copies.read()).lastChange!.copy;
      final restore = await copies.restore(before.id);
      final undo = restore.saves!.copies.first;
      expect(undo.beforeRestore, isTrue);
      expect(undo.mods, ['Gravity Gun', 'Opposite Day']);
      expect(undo.profileId, 'party');
      expect(restore.saves!.lastChange, isNull);
    });
  });

  group("where Robotopia's save is", () {
    test('Windows: the per-user LocalLow folder', () {
      final location = GameSaveLocation.forThisComputer(
        environment: {'USERPROFILE': r'C:\Users\Sam'},
        operatingSystem: 'windows',
      );
      expect(
        location.folder,
        r'C:\Users\Sam\AppData\LocalLow\Tomato Cake\robotopia',
      );
      expect(location.verified, isTrue);
      expect(p.basename(location.saveFile!.path), 'player_data.json.gz');
    });

    test('macOS: Application Support, not yet verified', () {
      final location = GameSaveLocation.forThisComputer(
        environment: {'HOME': '/Users/Sam'},
        operatingSystem: 'macos',
      );
      expect(
        location.folder,
        '/Users/Sam/Library/Application Support/Tomato Cake/robotopia',
      );
      expect(location.verified, isFalse);
    });

    test('Linux, Proton and unknown systems are unsupported', () {
      for (final system in ['linux', 'android', 'fuchsia']) {
        final location = GameSaveLocation.forThisComputer(
          environment: {'HOME': '/home/sam', 'USERPROFILE': r'C:\Users\Sam'},
          operatingSystem: system,
        );
        expect(location.supported, isFalse, reason: system);
        expect(location.saveFile, isNull);
      }
      expect(
        GameSaveLocation.forThisComputer(
          environment: const {},
          operatingSystem: 'windows',
        ).supported,
        isFalse,
      );
    });
  });
}
