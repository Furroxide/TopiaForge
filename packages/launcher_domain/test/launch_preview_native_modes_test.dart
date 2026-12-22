import 'package:launcher_domain/launcher_domain.dart';
import 'package:test/test.dart';

import 'launch_preview_test_helpers.dart';

void main() {
  group('a launch preview says what its packages do to Robotopia', () {
    test('a package that changes the modes makes the launch modified', () {
      final preview = buildPreview(
        previewProfile([
          previewPackage(),
          _plain('gravity.gun', 'Gravity Gun', nativeModes: 'modified'),
        ]),
      );
      expect(preview.nativeModes.effect, NativeModesEffect.modified);
      expect(preview.nativeModes.reasons.map((item) => item.displayName), [
        'Gravity Gun',
      ]);
    });

    test('an undeclared plain package is modified until its author says '
        'otherwise', () {
      final preview = buildPreview(
        previewProfile([previewPackage(), _plain('mystery.mod', 'Mystery')]),
      );
      expect(preview.nativeModes.effect, NativeModesEffect.modified);
      expect(
        preview.nativeModes.reasons.single.source,
        NativeModesSource.conservativeDefault,
      );
    });

    test('games in their own sessions leave the modes as normal', () {
      final preview = buildPreview(
        previewProfile([
          previewPackage(),
          _plain('quiet.mod', 'Quiet', nativeModes: 'unaffected'),
        ]),
      );
      expect(preview.nativeModes.effect, NativeModesEffect.unaffected);
      expect(preview.nativeModes.reasons, isEmpty);
      expect(preview.nativeModes.packages, hasLength(2));
    });

    test('one package that cannot run in them turns them off', () {
      final preview = buildPreview(
        previewProfile([
          _plain('gravity.gun', 'Gravity Gun', nativeModes: 'modified'),
          _plain('strict.mod', 'Strict', nativeModes: 'unsupported'),
        ]),
        selection: const LaunchSelection.mainMenu(),
      );
      expect(preview.nativeModes.effect, NativeModesEffect.unsupported);
      expect(preview.nativeModes.reasons.map((item) => item.displayName), [
        'Strict',
      ]);
    });

    test('disabled packages never count', () {
      final preview = buildPreview(
        previewProfile(
          [previewPackage()],
          disabled: [_plain('gravity.gun', 'Gravity Gun')],
        ),
      );
      expect(preview.nativeModes.effect, NativeModesEffect.unaffected);
      expect(preview.nativeModes.packages.map((item) => item.packageId), [
        ownerId,
      ]);
    });

    test('Safe Mode loads nothing, so Robotopia plays as normal', () {
      final preview = buildPreview(
        previewProfile([
          _plain('gravity.gun', 'Gravity Gun', nativeModes: 'modified'),
        ]),
        safe: true,
      );
      expect(preview.nativeModes, same(NativeModesDecision.none));
      expect(preview.effectiveSelection.kind, LaunchSelectionKind.mainMenu);
    });

    test('a preview built without packages stays as normal', () {
      final preview = LaunchPreview(
        profileId: 'profile',
        profileRevision: 0,
        installIdentity: 'install',
        packageDigest: packageSetDigest(const []),
        requestedSelection: const LaunchSelection.mainMenu(),
        effectiveSelection: const LaunchSelection.mainMenu(),
      );
      expect(preview.nativeModes.effect, NativeModesEffect.unaffected);
      expect(preview.nativeModes.packages, isEmpty);
    });
  });
}

ResolvedPackage _plain(String id, String name, {String nativeModes = ''}) =>
    ResolvedPackage(
      id: id,
      version: '1.0.0',
      manifest: ModManifest(
        schemaVersion: 6,
        id: id,
        name: name,
        version: '1.0.0',
        author: const ModAuthor(name: 'Sam'),
        entryAssembly: 'Plain.dll',
        entryType: 'Plain.Mod',
        nativeModes: nativeModes,
      ),
    );
