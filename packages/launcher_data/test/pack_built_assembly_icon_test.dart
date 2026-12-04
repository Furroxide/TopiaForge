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
  final art = File(
    p.join('..', '..', 'tests', 'fixtures', 'package-icons', 'valid-128.png'),
  ).readAsBytesSync();
  const built = [1, 2, 3];

  setUp(() async {
    temp = Directory.systemTemp.createTempSync('built-icon-');
    root = Directory(p.join(temp.path, 'project'))..createSync();
    output = Directory(p.join(root.path, 'bin', 'Release', 'net10.0'))
      ..createSync(recursive: true);
    File(p.join(root.path, 'Sample.csproj')).writeAsStringSync('<Project />');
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

  void manifest(String entry, String? icon) {
    File(p.join(root.path, 'topiaforge.mod.json')).writeAsStringSync(
      jsonEncode({
        'schemaVersion': 6,
        'name': 'sample.icon',
        'displayName': 'Sample',
        'version': '1.0.0',
        'author': {'name': 'Sam'},
        'entryAssembly': entry,
        'entryType': 'Sample.Entry',
        'supportedGameVersionRange': '*',
        'supportedLoaderVersionRange': '*',
        'supportedSdkVersionRange': '*',
        'icon': ?icon,
      }),
    );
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
  Matcher conflict() => throwsA(
    isA<StateError>().having(
      (error) => error.message,
      'message',
      contains('conflicts with'),
    ),
  );

  test(
    'a nested built entry and its same-source icon keep the built bytes',
    () async {
      manifest('runtime/Sample.dll', 'runtime/Sample.dll');
      write(output, 'runtime/Sample.dll', built);
      final archive = await pack();
      expect(
        archive.entries.where((entry) => entry.name == 'runtime/Sample.dll'),
        hasLength(1),
      );
      expect(
        archive.entryNamed('runtime/Sample.dll')!.readBytes(maxBytes: 1024),
        built,
      );
    },
  );

  for (final icon in <String?>[null, 'assets/icon.png']) {
    test('a third_party entry is collected once with icon=$icon', () async {
      manifest('third_party/Sample.dll', icon);
      write(output, 'third_party/Sample.dll', built);
      if (icon != null) write(root, icon, art);
      final archive = await pack();
      expect(
        archive.entries.where(
          (entry) => entry.name == 'third_party/Sample.dll',
        ),
        hasLength(1),
      );
      expect(
        archive.entryNamed('third_party/Sample.dll')!.readBytes(maxBytes: 1024),
        built,
      );
      if (icon != null) {
        expect(archive.entryNamed(icon)!.readBytes(maxBytes: 262144), art);
      }
    });
  }

  test('a third_party entry still rejects different source artwork', () async {
    manifest('third_party/Sample.dll', 'third_party/Sample.dll');
    write(output, 'third_party/Sample.dll', built);
    write(root, 'third_party/Sample.dll', art);
    await expectLater(pack(), conflict());
  });

  test(
    'third_party entry deduplication never collapses portable name collisions',
    () async {
      manifest('third_party/café.dll', null);
      write(output, 'third_party/café.dll', built);
      write(output, 'third_party/café.dll', [4, 5, 6]);
      if (Directory(p.join(output.path, 'third_party')).listSync().length !=
          2) {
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
    },
  );

  test(
    'packing keeps the ordinary output before an unselected TFM junction',
    () async {
      manifest('Sample.dll', 'assets/icon.png');
      write(output, 'Sample.dll', built);
      write(output, 'assets/icon.png', art);
      final target = Directory(p.join(temp.path, 'unused-output'))
        ..createSync();
      final link = Link(p.join(root.path, 'bin', 'Release', 'zzz-net99.0'));
      if (Platform.isWindows) {
        final result = await Process.run('cmd.exe', [
          '/d',
          '/c',
          'mklink',
          '/J',
          link.path,
          target.path,
        ]);
        expect(
          result.exitCode,
          0,
          reason: 'Temporary junction creation failed.',
        );
      } else {
        link.createSync(target.path);
      }
      try {
        final archive = await pack();
        expect(
          archive.entryNamed('Sample.dll')!.readBytes(maxBytes: 1024),
          built,
        );
        expect(
          archive.entryNamed('assets/icon.png')!.readBytes(maxBytes: 262144),
          art,
        );
      } finally {
        link.deleteSync();
      }
    },
  );

  test(
    'a nested built entry cannot be replaced by a distinct source icon',
    () async {
      manifest('runtime/Sample.dll', 'runtime/Sample.dll');
      write(output, 'runtime/Sample.dll', built);
      write(root, 'runtime/Sample.dll', art);
      await expectLater(pack(), conflict());
    },
  );

  test(
    'the nested declared entry ships even when the icon is elsewhere',
    () async {
      manifest('runtime/Sample.dll', 'assets/icon.png');
      write(output, 'runtime/Sample.dll', built);
      write(root, 'assets/icon.png', art);
      final archive = await pack();
      expect(
        archive.entryNamed('runtime/Sample.dll')!.readBytes(maxBytes: 1024),
        built,
      );
      expect(
        archive.entryNamed('assets/icon.png')!.readBytes(maxBytes: 262144),
        art,
      );
    },
  );

  for (final role in ['Helper.dll', 'third_party/Helper.dll']) {
    test(
      'implicit build DLL $role and its same-source icon stage once',
      () async {
        manifest('Sample.dll', role);
        write(output, 'Sample.dll', built);
        write(output, role, built);
        final archive = await pack();
        expect(
          archive.entries.where((entry) => entry.name == role),
          hasLength(1),
        );
        expect(archive.entryNamed(role)!.readBytes(maxBytes: 1024), built);
        expect(
          archive.entries.where((entry) => entry.name == 'Sample.dll'),
          hasLength(1),
        );
      },
    );

    test(
      'implicit build DLL $role cannot be replaced by source artwork',
      () async {
        manifest('Sample.dll', role);
        write(output, 'Sample.dll', built);
        write(output, role, built);
        write(root, role, art);
        await expectLater(pack(), conflict());
      },
    );

    test(
      'implicit build DLL $role cannot be suppressed by a near-name icon',
      () async {
        final icon = role.replaceFirst('Helper.dll', 'helper.dll');
        manifest('Sample.dll', icon);
        write(output, 'Sample.dll', built);
        write(output, role, built);
        write(root, icon, art);
        await expectLater(pack(), conflict());
      },
    );
  }

  for (final name in ['icon.png', 'Icon.png']) {
    test(
      'optional build artwork $name yields to the exact source icon',
      () async {
        manifest('Sample.dll', 'third_party/icon.png');
        write(output, 'Sample.dll', built);
        write(root, 'third_party/icon.png', art);
        write(output, 'third_party/$name', [9]);
        final archive = await pack();
        expect(
          archive
              .entryNamed('third_party/icon.png')!
              .readBytes(maxBytes: 262144),
          art,
        );
        expect(
          archive.entries.where(
            (entry) => entry.name.startsWith('third_party/'),
          ),
          hasLength(1),
        );
      },
    );
  }

  test(
    'a missing nested built entry reports only its declared relative path',
    () async {
      manifest('runtime/Missing.dll', 'assets/icon.png');
      write(root, 'assets/icon.png', art);
      await expectLater(
        pack(),
        throwsA(
          isA<StateError>().having(
            (error) => error.message,
            'message',
            'entryAssembly was not found in build output: runtime/Missing.dll',
          ),
        ),
      );
    },
  );
}
