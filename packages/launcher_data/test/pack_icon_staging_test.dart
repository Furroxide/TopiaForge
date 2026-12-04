import 'dart:convert';
import 'dart:io';

import 'package:archive/archive.dart';
import 'package:launcher_data/launcher_data.dart';
import 'package:path/path.dart' as p;
import 'package:test/test.dart';

/// A prebuilt dummy output and a no-op build command exercise staging without
/// invoking a compiler, restoring packages, or contacting a package source.
void main() {
  late Directory temp;
  late Directory root;
  late Directory output;
  late LocalDeveloperRepository repository;

  setUp(() async {
    temp = Directory.systemTemp.createTempSync('icon-staging-');
    root = Directory(p.join(temp.path, 'project'))..createSync();
    output = Directory(p.join(root.path, 'bin', 'Release', 'net10.0'))
      ..createSync(recursive: true);
    File(p.join(root.path, 'Sample.csproj')).writeAsStringSync('<Project />');
    File(p.join(output.path, 'Sample.dll')).writeAsStringSync('dummy');
    final build = File(
      p.join(temp.path, Platform.isWindows ? 'build.cmd' : 'build'),
    );
    build.writeAsStringSync(
      Platform.isWindows ? '@echo off\r\nexit /b 0\r\n' : '#!/bin/sh\nexit 0\n',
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

  void manifest(String icon) {
    File(p.join(root.path, 'topiaforge.mod.json')).writeAsStringSync(
      jsonEncode({
        'schemaVersion': 6,
        'name': 'sample.icon',
        'displayName': 'Sample',
        'version': '1.0.0',
        'author': {'name': 'Tester'},
        'entryAssembly': 'Sample.dll',
        'entryType': 'Sample.Entry',
        'supportedGameVersionRange': '*',
        'supportedLoaderVersionRange': '*',
        'supportedSdkVersionRange': '*',
        'icon': icon,
      }),
    );
  }

  void write(Directory base, String name, int value) {
    File(p.joinAll([base.path, ...name.split('/')]))
      ..createSync(recursive: true)
      ..writeAsBytesSync([value]);
  }

  Future<Archive> pack() async => ZipDecoder().decodeBytes(
    File(
      await repository.packModDirectory(
        root.path,
        outputDir: p.join(temp.path, 'packed'),
      ),
    ).readAsBytesSync(),
  );

  for (final (declared, near) in [
    ('assets/icon.png', 'assets/Icon.png'),
    ('assets/icône.png', 'assets/icône.png'),
  ]) {
    test(
      'an exact build icon replaces its collected source variant: $near',
      () async {
        manifest(declared);
        write(root, near, 1);
        write(output, declared, 2);
        final archive = await pack();
        expect(archive.files.where((file) => file.name == near), isEmpty);
        expect(
          archive.files.where((file) => file.name == declared),
          hasLength(1),
        );
        expect(archive.findFile(declared)!.content, [2]);
      },
    );
  }

  test('a near icon still fails when no exact file exists', () async {
    manifest('assets/icon.png');
    write(root, 'assets/Icon.png', 1);
    await expectLater(
      pack(),
      throwsA(
        isA<StateError>().having(
          (error) => error.message,
          'message',
          packageIconNameMessage('assets/icon.png', 'assets/Icon.png'),
        ),
      ),
    );
  });

  test('an unrelated archive path collision still fails', () async {
    manifest('icon.png');
    write(root, 'icon.png', 1);
    write(root, 'sample.dll', 2);
    final file = File(p.join(root.path, 'topiaforge.mod.json'));
    final json = jsonDecode(file.readAsStringSync()) as Map<String, dynamic>;
    json['apiAssemblies'] = ['sample.dll'];
    file.writeAsStringSync(jsonEncode(json));
    await expectLater(
      pack(),
      throwsA(
        isA<StateError>().having(
          (error) => error.message,
          'message',
          contains('contains duplicate path: sample.dll'),
        ),
      ),
    );
  });

  test('an icon cannot discard the differently named entry assembly', () async {
    manifest('sample.dll');
    write(root, 'sample.dll', 1);
    await expectLater(
      pack(),
      throwsA(
        isA<StateError>().having(
          (error) => error.message,
          'message',
          'icon sample.dll conflicts with required entryAssembly entry Sample.dll.',
        ),
      ),
    );
  });

  for (final icon in ['icon.png', 'third_party/icon.png']) {
    test('packing refuses $icon behind a bin junction', () async {
      write(output, icon, 2);
      final target = output.parent.parent;
      root = Directory(p.join(temp.path, 'linked-project'))..createSync();
      File(p.join(root.path, 'Sample.csproj')).writeAsStringSync('<Project />');
      manifest(icon);
      final bin = Directory(p.join(root.path, 'bin'));
      if (Platform.isWindows) {
        expect(
          (await Process.run('cmd.exe', [
            '/d',
            '/c',
            'mklink',
            '/J',
            bin.path,
            target.path,
          ])).exitCode,
          0,
          reason: 'Temporary junction creation failed.',
        );
      } else {
        Link(bin.path).createSync(target.path);
      }
      try {
        await expectLater(
          pack(),
          throwsA(
            isA<StateError>().having(
              (error) => error.message,
              'message',
              packageIconLinkMessage(icon),
            ),
          ),
        );
      } finally {
        Link(bin.path).deleteSync();
      }
    });
  }
}
