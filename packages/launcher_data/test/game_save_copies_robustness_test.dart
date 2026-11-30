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
}
