import 'dart:convert';
import 'dart:io';

import 'package:launcher_data/launcher_data.dart';
import 'package:path/path.dart' as p;
import 'package:test/test.dart';

void main() {
  late Directory temp;
  late Directory root;
  late Directory output;
  late LocalDeveloperRepository repository;

  setUp(() async {
    temp = Directory.systemTemp.createTempSync('icon-repair-');
    root = Directory(p.join(temp.path, 'project'))..createSync();
    output = Directory(p.join(root.path, 'bin', 'Release', 'net10.0'));
    final build =
        File(p.join(temp.path, Platform.isWindows ? 'build.cmd' : 'build'))
          ..writeAsStringSync(
            Platform.isWindows
                ? '@echo off\r\nexit /b 0\r\n'
                : '#!/bin/sh\nexit 0\n',
          );
    if (!Platform.isWindows) {
      expect((await Process.run('chmod', ['700', build.path])).exitCode, 0);
    }
    repository = LocalDeveloperRepository(
      dataRoot: p.join(temp.path, 'data'),
      repositoryRoot: temp.path,
      dotnetSdkResolver: (_) async => DotnetSdkSelection(
        executable: build.path,
        version: '10.0.301',
        requiredVersion: '10.0.301',
      ),
    );
  });
  tearDown(() => temp.deleteSync(recursive: true));

  void write(Directory base, String name, List<int> bytes) {
    File(p.joinAll([base.path, ...name.split('/')]))
      ..createSync(recursive: true)
      ..writeAsBytesSync(bytes);
  }

  void manifest(String icon, [Map<String, Object?> extra = const {}]) {
    File(p.join(root.path, 'topiaforge.mod.json')).writeAsStringSync(
      jsonEncode({
        'schemaVersion': 6,
        'name': 'sample.icon',
        'displayName': 'Sample',
        'version': '1.0.0',
        'author': {'name': 'Sam'},
        'entryAssembly': 'Sample.dll',
        'entryType': 'Sample.Entry',
        'supportedGameVersionRange': '*',
        'supportedLoaderVersionRange': '*',
        'supportedSdkVersionRange': '*',
        'icon': icon,
        ...extra,
      }),
    );
  }

  void prebuilt() {
    File(p.join(root.path, 'Sample.csproj')).writeAsStringSync('<Project />');
    write(output, 'Sample.dll', [1, 2, 3]);
  }

  Future<SafeZipArchive> pack() async => SafeZipArchive.decode(
    File(
      await repository.packModDirectory(
        root.path,
        outputDir: p.join(temp.path, 'out'),
      ),
    ).readAsBytesSync(),
    label: 'Package',
  );

  test('an icon alias cannot suppress the generated manifest', () async {
    const icon = 'tｏpiaforge.mod.json';
    manifest(icon);
    write(root, icon, [7]);
    await expectLater(
      pack(),
      throwsA(
        isA<StateError>().having(
          (error) => error.message,
          'message',
          contains('duplicate path: topiaforge.mod.json'),
        ),
      ),
    );
  });

  test('an icon alias cannot discard a declared screenshot', () async {
    manifest('assets/straße.png', {
      'screenshots': ['assets/strasse.png'],
    });
    write(root, 'assets/straße.png', [7]);
    write(root, 'assets/strasse.png', [8]);
    await expectLater(
      pack(),
      throwsA(
        isA<StateError>().having(
          (error) => error.message,
          'message',
          contains('required screenshots entry assets/strasse.png'),
        ),
      ),
    );
  });

  test('optional collected aliases still yield to the exact icon', () async {
    manifest('assets/straße.png');
    write(root, 'assets/straße.png', [7]);
    write(root, 'assets/strasse.png', [8]);
    final archive = await pack();
    expect(archive.entryNamed('topiaforge.mod.json'), isNotNull);
    expect(archive.entryNamed('assets/strasse.png'), isNull);
    expect(archive.entryNamed('assets/straße.png')!.readBytes(maxBytes: 10), [
      7,
    ]);
  });

  test(
    'an exact source icon cannot mask a distinct required build assembly',
    () async {
      manifest('Sample.dll');
      write(root, 'Sample.dll', [7]);
      prebuilt();
      await expectLater(
        pack(),
        throwsA(
          isA<StateError>().having(
            (error) => error.message,
            'message',
            'icon Sample.dll conflicts with a different required package source.',
          ),
        ),
      );
    },
  );

  test(
    'one actual file serving icon and entry assembly is deduplicated',
    () async {
      manifest('Sample.dll');
      prebuilt();
      final archive = await pack();
      expect(
        archive.entries.where((entry) => entry.name == 'Sample.dll'),
        hasLength(1),
      );
      expect(archive.entryNamed('Sample.dll')!.readBytes(maxBytes: 10), [
        1,
        2,
        3,
      ]);
      expect(archive.entryNamed('topiaforge.mod.json'), isNotNull);
    },
  );

  test('optional exact build content keeps the selected source icon', () async {
    manifest('third_party/icon.png');
    write(root, 'third_party/icon.png', [7]);
    prebuilt();
    write(output, 'third_party/icon.png', [8]);
    expect(
      (await pack())
          .entryNamed('third_party/icon.png')!
          .readBytes(maxBytes: 10),
      [7],
    );
  });

  test(
    'a declared gitkeep icon ships but undeclared placeholders do not',
    () async {
      manifest('assets/.gitkeep');
      write(root, 'assets/.gitkeep', [7]);
      write(root, 'art/.gitkeep', []);
      final archive = await pack();
      expect(archive.entryNamed('assets/.gitkeep')!.readBytes(maxBytes: 10), [
        7,
      ]);
      expect(archive.entryNamed('art/.gitkeep'), isNull);
    },
  );

  test('a declared gitkeep screenshot also ships', () async {
    manifest('icon.png', {
      'screenshots': ['assets/.gitkeep'],
    });
    write(root, 'icon.png', [7]);
    write(root, 'assets/.gitkeep', [8]);
    expect(
      (await pack()).entryNamed('assets/.gitkeep')!.readBytes(maxBytes: 10),
      [8],
    );
  });

  test('non-icon Unicode collisions are refused by the writer', () async {
    manifest('icon.png');
    write(root, 'icon.png', [7]);
    write(root, 'assets/café.txt', [1]);
    write(root, 'assets/café.txt', [2]);
    if (Directory(p.join(root.path, 'assets')).listSync().length != 2) {
      markTestSkipped('This file system normalizes Unicode names.');
      return;
    }
    await expectLater(
      pack(),
      throwsA(
        isA<StateError>().having(
          (error) => error.message,
          'message',
          startsWith('TopiaForge package contains duplicate path:'),
        ),
      ),
    );
  });
}
