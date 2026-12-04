import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:archive/archive.dart';
import 'package:launcher_data/launcher_data.dart';
import 'package:launcher_domain/launcher_domain.dart';
import 'package:path/path.dart' as p;
import 'package:test/test.dart';
import 'package:topiaforge/src/bounded_file_reader.dart';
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
  // The header of a valid 256 x 256 icon: the PNG signature and IHDR chunk.
  final header = fixture('too-many-bytes.png').sublist(0, 33);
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

  File writeIcon(List<int> bytes, [String path = 'assets/icon.png']) =>
      File(p.joinAll([temp.path, ...path.split('/')]))
        ..createSync(recursive: true)
        ..writeAsBytesSync(bytes);

  List<int> zip(Map<String, List<int>> files) {
    final archive = Archive();
    files.forEach(
      (name, bytes) => archive.addFile(ArchiveFile.bytes(name, bytes)),
    );
    return ZipEncoder().encode(archive);
  }

  SafeZipArchive archive(Map<String, List<int>> files) =>
      SafeZipArchive.decode(zip(files), label: 'Package');

  String? inDirectory([String icon = 'assets/icon.png']) =>
      packageIconIssueInDirectory(temp, manifest(icon))?.message;

  String? inArchive(
    SafeZipArchive archive, [
    String icon = 'assets/icon.png',
  ]) => packageIconIssueInArchive(archive, manifest(icon))?.message;

  String warning(String reason) => packageIconWarning(reason);

  test('the warning names the reason', () {
    expect(warning(square), 'The icon will not be shown: $square');
  });

  test('reads only headers: no whole-file read of an icon', () {
    final source = File(
      p.join('lib', 'src', 'package_icon_warning.dart'),
    ).readAsStringSync();
    expect(source, contains('.readHead('));
    expect(source, contains('.openSync('));
    for (final whole in [
      'readBytes(',
      'readBoundedRegularFileSync(',
      'readAsBytes',
    ]) {
      expect(source, isNot(contains(whole)), reason: whole);
    }
  });

  group('in a project directory', () {
    test('the folder command accepts an exact existing build icon', () async {
      File(p.join(temp.path, 'Sample.csproj')).writeAsStringSync('<Project />');
      File(
        p.join(temp.path, 'topiaforge.mod.json'),
      ).writeAsStringSync(jsonEncode(manifest('assets/icon.png').toJson()));
      writeIcon(fixture('not-square-300x200.png'), 'assets/Icon.png');
      writeIcon(
        fixture('valid-128.png'),
        'bin/Release/net10.0/assets/icon.png',
      );
      final result = await Process.run(Platform.resolvedExecutable, [
        'bin/topiaforge.dart',
        'check',
        'package',
        temp.path,
      ]);
      expect(result.exitCode, 0, reason: result.stderr.toString());
      expect(result.stdout, isNot(contains('The icon will not be shown')));
    });

    test('an exact existing build icon outranks its near source variant', () {
      File(p.join(temp.path, 'Sample.csproj')).writeAsStringSync('<Project />');
      writeIcon(fixture('not-square-300x200.png'), 'assets/Icon.png');
      writeIcon(
        fixture('valid-128.png'),
        'bin/Release/net10.0/assets/icon.png',
      );
      expect(inDirectory(), isNull);
    });

    test('an existing build-output icon uses the same header warning', () {
      File(p.join(temp.path, 'Sample.csproj')).writeAsStringSync('<Project />');
      writeIcon(
        fixture('not-square-300x200.png'),
        'bin/Release/net10.0/assets/icon.png',
      );
      expect(inDirectory(), warning(square));
    });
    test('says nothing without an icon or with a valid one', () {
      expect(packageIconIssueInDirectory(temp, manifest()), isNull);
      writeIcon(fixture('valid-128.png'));
      expect(inDirectory(), isNull);
    });

    test('warns about a missing icon', () {
      final issue = packageIconIssueInDirectory(
        temp,
        manifest('assets/icon.png'),
      )!;
      expect(issue.severity, IssueSeverity.warning);
      expect(
        issue.message,
        warning('The icon file assets/icon.png is missing.'),
      );
    });

    test('expects an icon missing from a C# project from its build output', () {
      File(p.join(temp.path, 'Sample.csproj')).writeAsStringSync('<Project />');
      final issue = packageIconIssueInDirectory(temp, manifest('icon.png'))!;
      expect(issue.severity, IssueSeverity.info);
      expect(
        issue.message,
        'icon.png is not in the project folder, so the icon is expected from '
        'the build output. Run `topiaforge check package` on the packed '
        '.topiaforgemod to check it.',
      );
    });

    test('warns about the first rule the icon breaks', () {
      writeIcon(fixture('not-square-300x200.png'));
      expect(inDirectory(), warning(square));
    });

    test('reads only the header of an icon past every read limit', () {
      // Longer than the CLI reads any whole file: a whole read would refuse
      // it, while the header gives the exact answer.
      final file = writeIcon(header);
      final handle = file.openSync(mode: FileMode.append);
      handle.truncateSync(CliFileLimits.package + 1);
      handle.closeSync();
      expect(
        inDirectory(),
        warning(
          'The icon must be at most 262,144 bytes; it is 536,870,913 bytes.',
        ),
      );
    });

    group('applies the name and link rules pack applies, in its words:', () {
      test('an exact name wins over a Unicode-form variant beside it', () {
        const composed = 'assets/icône.png';
        const decomposed = 'assets/icône.png';
        writeIcon(fixture('not-square-300x200.png'), decomposed);
        writeIcon(fixture('valid-128.png'), composed);
        // Some file systems normalize stored names. Only exercise coexistence
        // where the two distinct spellings can actually be stored.
        final names = Directory(
          p.join(temp.path, 'assets'),
        ).listSync().map((entry) => p.basename(entry.path)).toSet();
        if (names.length != 2) {
          markTestSkipped('This file system normalizes Unicode names.');
          return;
        }
        expect(inDirectory(composed), isNull);
      });

      test('a folder where the icon should be', () {
        Directory(
          p.join(temp.path, 'assets', 'icon.png'),
        ).createSync(recursive: true);
        expect(
          inDirectory(),
          warning(packageIconLinkMessage('assets/icon.png')),
        );
        expect(
          packageIconLinkMessage('assets/icon.png'),
          'icon must be an ordinary file, not a directory or a link, and not '
          'reached through one: assets/icon.png',
        );
      });

      test('a file named in another letter case', () {
        writeIcon(fixture('valid-128.png'), 'assets/Icon.png');
        expect(
          inDirectory(),
          warning(
            'icon names assets/icon.png; the file is assets/Icon.png. The '
            'names must match exactly, letter case and Unicode form included.',
          ),
        );
      });

      test('a file named in another Unicode form', () {
        const composed = 'assets/icône.png';
        const decomposed = 'assets/icône.png';
        writeIcon(fixture('valid-128.png'), decomposed);
        expect(
          inDirectory(composed),
          warning(packageIconNameMessage(composed, decomposed)),
        );
      });

      test('a folder on the way reached through a link', () {
        final outside = Directory(p.join(temp.path, 'outside'))..createSync();
        File(
          p.join(outside.path, 'icon.png'),
        ).writeAsBytesSync(fixture('valid-128.png'));
        try {
          Link(p.join(temp.path, 'assets')).createSync(outside.path);
        } on FileSystemException {
          markTestSkipped('This host cannot create links.');
          return;
        }
        expect(
          inDirectory(),
          warning(packageIconLinkMessage('assets/icon.png')),
        );
      });
    });

    test('leaves an unsafe path to manifest validation', () {
      final unsafe = manifest('../outside.png');
      expect(packageIconIssueInDirectory(temp, unsafe), isNull);
      expect(
        unsafe.validate().map((issue) => issue.message),
        contains(contains('icon entry ../outside.png')),
      );
    });
  });

  group('in a packed package', () {
    test('says nothing without an icon or with a valid one', () {
      expect(packageIconIssueInArchive(archive({}), manifest()), isNull);
      expect(
        inArchive(archive({'assets/icon.png': fixture('valid-512.png')})),
        isNull,
      );
    });

    test('warns about a missing icon', () {
      final issue = packageIconIssueInArchive(
        archive({'topiaforge.mod.json': utf8.encode('{}')}),
        manifest('assets/icon.png'),
      )!;
      expect(issue.severity, IssueSeverity.warning);
      expect(
        issue.message,
        warning('The icon file assets/icon.png is missing.'),
      );
    });

    test('warns about the first rule the icon breaks', () {
      expect(
        inArchive(
          archive({'assets/icon.png': fixture('not-square-300x200.png')}),
        ),
        warning(square),
      );
      expect(
        inArchive(
          archive({'art/icon.png': fixture('jpeg.jpg')}),
          'art/icon.png',
        ),
        warning(
          'The icon must be a PNG file; it does not start with the PNG '
          'signature.',
        ),
      );
    });

    test('inflates only the header of a large icon', () {
      const size = 64 << 20;
      final icon = Uint8List(size)..setRange(0, header.length, header);
      expect(
        inArchive(archive({'assets/icon.png': icon})),
        warning(
          'The icon must be at most 262,144 bytes; it is 67,108,864 bytes.',
        ),
      );
    });

    test('takes the length from the size the archive declares', () {
      // An entry that declares the largest size a package allows: its header
      // answers at once, while a whole read would hold a gigabyte to find
      // that the data behind it is short.
      final bytes = zip({
        'assets/icon.png': Uint8List(1 << 20)
          ..setRange(0, header.length, header),
      });
      _declareSize(
        bytes,
        'assets/icon.png',
        SafeArchivePolicy.topiaForgePackage.maxEntryBytes,
      );
      expect(
        inArchive(SafeZipArchive.decode(bytes, label: 'Package')),
        warning(
          'The icon must be at most 262,144 bytes; it is 1,073,741,824 bytes.',
        ),
      );
    });
  });
}

/// Makes [name] declare [size] uncompressed bytes in its local header and its
/// central directory entry, whatever its data expands to.
void _declareSize(List<int> zip, String name, int size) {
  int read(int at, int width) => [
    for (var index = 0; index < width; index++) zip[at + index] << (8 * index),
  ].reduce((left, right) => left | right);
  void write(int at, int value) {
    for (var index = 0; index < 4; index++) {
      zip[at + index] = (value >> (8 * index)) & 0xff;
    }
  }

  var end = zip.length - 22;
  while (read(end, 4) != 0x06054b50) {
    end--;
  }
  var central = read(end + 16, 4);
  for (var entry = 0; entry < read(end + 10, 2); entry++) {
    final nameLength = read(central + 28, 2);
    final entryName = utf8.decode(
      zip.sublist(central + 46, central + 46 + nameLength),
    );
    if (entryName == name) {
      write(read(central + 42, 4) + 22, size);
      write(central + 24, size);
      return;
    }
    central += 46 + nameLength + read(central + 30, 2) + read(central + 32, 2);
  }
  throw StateError('The ZIP has no entry named $name.');
}
