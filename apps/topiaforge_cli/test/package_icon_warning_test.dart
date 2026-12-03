import 'dart:convert';
import 'dart:io';

import 'package:archive/archive.dart';
import 'package:launcher_data/launcher_data.dart';
import 'package:launcher_domain/launcher_domain.dart';
import 'package:path/path.dart' as p;
import 'package:test/test.dart';
import 'package:topiaforge/src/package_icon_warning.dart';

void main() {
  late Directory temp;
  final fixtures = p.join(
    Directory.current.path,
    '..',
    '..',
    'tests',
    'fixtures',
    'package-icons',
  );
  List<int> fixture(String name) =>
      File(p.join(fixtures, name)).readAsBytesSync();
  const square = 'The icon must be square; it is 300 × 200.';

  setUp(() => temp = Directory.systemTemp.createTempSync('package-icon-'));
  tearDown(() => temp.deleteSync(recursive: true));

  ModManifest manifest([String? icon]) => ModManifest.fromJson({
    'schemaVersion': 6,
    'name': 'cli.icon',
    'displayName': 'Icon',
    'version': '1.0.0',
    'author': {'name': 'Tester'},
    'entryAssembly': 'Mod.dll',
    'entryType': 'Test.Mod',
    'supportedGameVersionRange': '*',
    'supportedLoaderVersionRange': '*',
    'supportedSdkVersionRange': '*',
    'icon': ?icon,
  });

  void writeIcon(String fixtureName) {
    File(p.join(temp.path, 'assets', 'icon.png'))
      ..createSync(recursive: true)
      ..writeAsBytesSync(fixture(fixtureName));
  }

  SafeZipArchive archive(Map<String, List<int>> files) {
    final zip = Archive();
    files.forEach((name, bytes) => zip.addFile(ArchiveFile.bytes(name, bytes)));
    return SafeZipArchive.decode(ZipEncoder().encode(zip), label: 'Package');
  }

  test('the warning names the reason', () {
    expect(packageIconWarning(square), 'The icon will not be shown: $square');
  });

  group('in a project directory', () {
    test('says nothing without an icon or with a valid one', () {
      expect(packageIconProblemInDirectory(temp, manifest()), isNull);
      writeIcon('valid-128.png');
      expect(
        packageIconProblemInDirectory(temp, manifest('assets/icon.png')),
        isNull,
      );
    });

    test('reports a missing icon', () {
      expect(
        packageIconProblemInDirectory(temp, manifest('assets/icon.png')),
        'The icon file assets/icon.png is missing.',
      );
    });

    test('reports the first rule the icon breaks', () {
      writeIcon('not-square-300x200.png');
      expect(
        packageIconProblemInDirectory(temp, manifest('assets/icon.png')),
        square,
      );
    });

    test('reads a large icon to report the right rule', () {
      writeIcon('too-many-bytes.png');
      expect(
        packageIconProblemInDirectory(temp, manifest('assets/icon.png')),
        'The icon must be at most 262,144 bytes; it is 262,145 bytes.',
      );
    });

    test('reports an icon that cannot be read', () {
      Directory(
        p.join(temp.path, 'assets', 'icon.png'),
      ).createSync(recursive: true);
      expect(
        packageIconProblemInDirectory(temp, manifest('assets/icon.png')),
        startsWith('The icon file assets/icon.png could not be read: '),
      );
    });

    test('leaves an unsafe path to manifest validation', () {
      final unsafe = manifest('../outside.png');
      expect(packageIconProblemInDirectory(temp, unsafe), isNull);
      expect(
        unsafe.validate().map((issue) => issue.message),
        contains(contains('icon entry ../outside.png')),
      );
    });
  });

  group('in a packed package', () {
    test('says nothing without an icon or with a valid one', () {
      expect(packageIconProblemInArchive(archive({}), manifest()), isNull);
      expect(
        packageIconProblemInArchive(
          archive({'assets/icon.png': fixture('valid-512.png')}),
          manifest('assets/icon.png'),
        ),
        isNull,
      );
    });

    test('reports a missing icon', () {
      expect(
        packageIconProblemInArchive(
          archive({'topiaforge.mod.json': utf8.encode('{}')}),
          manifest('assets/icon.png'),
        ),
        'The icon file assets/icon.png is missing.',
      );
    });

    test('reports the first rule the icon breaks', () {
      expect(
        packageIconProblemInArchive(
          archive({'assets/icon.png': fixture('not-square-300x200.png')}),
          manifest('assets/icon.png'),
        ),
        square,
      );
      expect(
        packageIconProblemInArchive(
          archive({'art/icon.png': fixture('jpeg.jpg')}),
          manifest('art/icon.png'),
        ),
        'The icon must be a PNG file; it does not start with the PNG '
        'signature.',
      );
    });
  });
}
