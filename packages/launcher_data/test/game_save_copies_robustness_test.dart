import 'dart:io';

import 'package:launcher_data/src/game_saves.dart';
import 'package:launcher_domain/launcher_domain.dart';
import 'package:path/path.dart' as p;
import 'package:test/test.dart';

import 'game_save_fixture.dart';

/// Copies of Robotopia's save when the launcher's own files are missing,
/// damaged or left behind.
void main() {
  late GameSaveFixture fixture;
  late GameSaveCopies copies;

  setUp(() {
    fixture = GameSaveFixture();
    copies = fixture.copies();
  });
  tearDown(() => fixture.root.deleteSync(recursive: true));

  group('a copy counts only while its file holds it', () {
    test('an unchanged save whose copy is gone is copied again', () async {
      fixture.save.writeAsStringSync('save A');
      final first = await protectFor(copies, 'run-1');
      final gone = (await copies.read()).copies.single;
      File(p.join(fixture.folder, gone.id)).deleteSync();

      final second = await protectFor(copies, 'run-2');
      expect(second.status, SaveCopyStatus.copied);
      expect(second.copiedAt, isNot(first.copiedAt));
      final newest = (await copies.read()).copies.first;
      expect(await fixture.copyText(newest), 'save A');
    });

    test('a restore keeps a real copy of the save it replaces', () async {
      fixture.save.writeAsStringSync('save A');
      await protectFor(copies, 'run-1');
      fixture.save.writeAsStringSync('save B');
      await protectFor(copies, 'run-2');
      final [copyB, copyA] = (await copies.read()).copies;
      File(p.join(fixture.folder, copyB.id)).deleteSync();

      final restore = await copies.restore(copyA.id);
      expect(restore.restored, isTrue, reason: restore.message);
      expect(fixture.save.readAsStringSync(), 'save A');
      final undo = restore.saves!.copies.first;
      expect(undo.beforeRestore, isTrue);
      expect(await fixture.copyText(undo), 'save B');

      expect((await copies.restore(undo.id)).restored, isTrue);
      expect(fixture.save.readAsStringSync(), 'save B');
    });
  });

  group('a damaged index', () {
    File index() => File(p.join(fixture.folder, 'index.json'));
    Iterable<String> setAside() => Directory(fixture.folder)
        .listSync()
        .map((entry) => p.basename(entry.path))
        .where((name) => name.startsWith('index.unreadable-'));

    for (final (name, text) in [
      ('an index without a version is set aside', '{}'),
      (
        'an index whose version is text is set aside',
        '{"schemaVersion":"1","copies":[]}',
      ),
    ]) {
      test(name, () async {
        Directory(fixture.folder).createSync(recursive: true);
        index().writeAsStringSync(text);
        fixture.save.writeAsStringSync('save');
        final result = await protectFor(copies, 'run-1');
        expect(result.status, SaveCopyStatus.copied, reason: '${result.error}');
        expect(setAside(), hasLength(1));
        expect((await copies.read()).copies, hasLength(1));
      });
    }

    test('a newer index is left alone, and the failed copy shows', () async {
      Directory(fixture.folder).createSync(recursive: true);
      const newer = '{"schemaVersion":2,"copies":[],"from":"a newer launcher"}';
      index().writeAsStringSync(newer);
      fixture.save.writeAsStringSync('save');
      final result = await protectFor(copies, 'run-1');
      expect(result.status, SaveCopyStatus.failed);
      expect(index().readAsStringSync(), newer);
      expect(setAside(), isEmpty);
      expect((await copies.read()).copyFailedAt, isNotNull);
    });
  });

  test('a failed copy shows until a later one succeeds', () async {
    Directory(fixture.save.path).createSync();
    expect((await protectFor(copies, 'run-1')).status, SaveCopyStatus.failed);
    expect((await copies.read()).copyFailedAt, isNotNull);
    // The index records it, so another launcher shows it too.
    expect((await fixture.copies().read()).copyFailedAt, isNotNull);

    Directory(fixture.save.path).deleteSync();
    fixture.save.writeAsStringSync('save');
    expect((await protectFor(copies, 'run-2')).status, SaveCopyStatus.copied);
    expect((await copies.read()).copyFailedAt, isNull);
    expect((await fixture.copies().read()).copyFailedAt, isNull);
  });

  group('leftovers', () {
    final aged = DateTime.now().subtract(const Duration(minutes: 11));
    File leftover(String folder, String name, {bool old = true}) {
      final file = File(p.join(folder, name))
        ..parent.createSync(recursive: true)
        ..writeAsStringSync('left over');
      if (old) file.setLastModifiedSync(aged);
      return file;
    }

    test('sweeps only its own stale files', () async {
      fixture.writeNeighbours();
      for (final name in GameSaveFixture.neighbours.keys) {
        File(
          p.joinAll([fixture.game.path, ...name.split('/')]),
        ).setLastModifiedSync(aged);
      }
      fixture.save.writeAsStringSync('save');
      final game = fixture.game.path;
      final copiesFolder = fixture.folder;
      final staleRestore = leftover(
        game,
        'player_data.json.gz.topiaforge-0123456789abcdef.tmp',
      );
      final staleCopy = leftover(copiesFolder, 'incoming-0123456789abcdef.tmp');
      final kept = [
        // Another launcher may still be writing these.
        leftover(
          game,
          'player_data.json.gz.topiaforge-fedcba9876543210.tmp',
          old: false,
        ),
        leftover(copiesFolder, 'incoming-fedcba9876543210.tmp', old: false),
        // Not this launcher's names.
        leftover(game, 'player_data.json.gz.topiaforge-other.tmp'),
        leftover(game, 'robo_token.json.topiaforge-0123456789abcdef.tmp'),
        leftover(copiesFolder, 'incoming-0123456789abcdef.tmp.keep'),
      ];

      expect((await protectFor(copies, 'run-1')).status, SaveCopyStatus.copied);
      expect(staleRestore.existsSync(), isFalse);
      expect(staleCopy.existsSync(), isFalse);
      for (final file in kept) {
        expect(file.existsSync(), isTrue, reason: file.path);
      }
      for (final name in GameSaveFixture.neighbours.keys) {
        expect(
          File(p.joinAll([game, ...name.split('/')])).existsSync(),
          isTrue,
        );
      }

      // A restore sweeps too.
      final again = leftover(
        game,
        'player_data.json.gz.topiaforge-00112233445566ff.tmp',
      );
      final copy = (await copies.read()).copies.single;
      expect((await copies.restore(copy.id)).restored, isTrue);
      expect(again.existsSync(), isFalse);
    });
  });

  test('never copies a save larger than a save can be', () async {
    final handle = fixture.save.openSync(mode: FileMode.write);
    try {
      handle.truncateSync(256 * 1024 * 1024 + 1);
    } finally {
      handle.closeSync();
    }
    final result = await protectFor(copies, 'run-1');
    expect(result.status, SaveCopyStatus.failed);
    expect(fixture.copyFiles(), isEmpty);
    expect(
      Directory(fixture.folder).listSync().where(
        (entry) => p.basename(entry.path).startsWith('incoming-'),
      ),
      isEmpty,
    );
  });

  test('never follows a save that is a link', () async {
    final elsewhere = Directory(p.join(fixture.root.path, 'elsewhere'))
      ..createSync();
    File(p.join(elsewhere.path, 'secret.json')).writeAsStringSync('secret');
    Link(fixture.save.path).createSync(elsewhere.path);

    expect((await protectFor(copies, 'run-1')).status, SaveCopyStatus.failed);
    expect(fixture.copyFiles(), isEmpty);
    final restore = await copies.restore('save-20261130T170200Z-0123456789ab');
    expect(restore.restored, isFalse);
    expect(Link(fixture.save.path).targetSync(), elsewhere.path);
    expect(
      File(p.join(elsewhere.path, 'secret.json')).readAsStringSync(),
      'secret',
    );
  });

  test('a failure the index cannot take still shows', () async {
    fixture.save.writeAsStringSync('save');
    File(fixture.folder)
      ..parent.createSync(recursive: true)
      ..writeAsStringSync('in the way');
    expect((await protectFor(copies, 'run-1')).status, SaveCopyStatus.failed);
    expect((await copies.read()).copyFailedAt, isNotNull);
  });
}
