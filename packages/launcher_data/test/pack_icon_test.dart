import 'dart:convert';
import 'dart:io';

import 'package:archive/archive.dart';
import 'package:launcher_data/launcher_data.dart';
import 'package:path/path.dart' as p;
import 'package:test/test.dart';

/// The packer ships the file the manifest's `icon` names, wherever it lives,
/// and refuses to pack without it.
void main() {
  late Directory root;
  late Directory projectDir;
  late LocalDeveloperRepository repository;
  const iconBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 7];

  setUp(() {
    root = Directory.systemTemp.createTempSync('pack_icon_test');
    final repoRoot = Directory(p.join(root.path, 'repo'))..createSync();
    File(p.join(repoRoot.path, 'global.json')).writeAsStringSync(
      jsonEncode({
        'sdk': {'version': '10.0.301', 'rollForward': 'disable'},
      }),
    );
    projectDir = Directory(p.join(root.path, 'sample.mod'))..createSync();
    repository = LocalDeveloperRepository(
      dataRoot: p.join(root.path, 'data'),
      repositoryRoot: repoRoot.path,
    );
  });

  tearDown(() {
    if (root.existsSync()) {
      root.deleteSync(recursive: true);
    }
  });

  void writeManifest(String icon) {
    File(p.join(projectDir.path, 'topiaforge.mod.json')).writeAsStringSync(
      jsonEncode({
        'schemaVersion': 6,
        'name': 'sample.mod',
        'displayName': 'Sample Mod',
        'version': '1.2.3',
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

  void writeIcon(String relative) {
    File(p.joinAll([projectDir.path, ...relative.split('/')]))
      ..createSync(recursive: true)
      ..writeAsBytesSync(iconBytes);
  }

  void writeProject([String items = '']) {
    File(p.join(projectDir.path, 'Sample.csproj')).writeAsStringSync('''
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <AssemblyName>Sample</AssemblyName>
  </PropertyGroup>
  <ItemGroup>$items</ItemGroup>
</Project>
''');
  }

  List<ArchiveFile> packedIcons(String packagePath, String name) => ZipDecoder()
      .decodeBytes(File(packagePath).readAsBytesSync())
      .files
      .where((file) => file.name.toLowerCase() == name.toLowerCase())
      .toList();

  group('a mod without a C# project', () {
    test('ships an icon under assets/ once', () async {
      writeManifest('assets/icon.png');
      writeIcon('assets/icon.png');

      final package = await repository.packModDirectory(projectDir.path);

      final icons = packedIcons(package, 'assets/icon.png');
      expect(icons, hasLength(1));
      expect(icons.single.content, iconBytes);
    });

    test('ships an icon from a folder the project tree skips', () async {
      writeManifest('dist/listing/icon.png');
      writeIcon('dist/listing/icon.png');

      final package = await repository.packModDirectory(
        projectDir.path,
        outputDir: p.join(root.path, 'out'),
      );

      expect(packedIcons(package, 'dist/listing/icon.png'), hasLength(1));
    });

    test('refuses to pack without the icon it names', () async {
      writeManifest('assets/icon.png');

      await expectLater(
        repository.packModDirectory(projectDir.path),
        throwsA(
          isA<StateError>().having(
            (error) => error.message,
            'message',
            contains('icon was not found: assets/icon.png'),
          ),
        ),
      );
      expect(Directory(p.join(projectDir.path, 'dist')).existsSync(), isFalse);
    });

    test('refuses an icon reached through a link', () async {
      // The project tree skips dist/, so only the icon step meets the link.
      writeManifest('dist/art/icon.png');
      final outside = Directory(p.join(root.path, 'outside'))..createSync();
      File(p.join(outside.path, 'icon.png')).writeAsBytesSync(iconBytes);
      Directory(p.join(projectDir.path, 'dist')).createSync();
      try {
        Link(p.join(projectDir.path, 'dist', 'art')).createSync(outside.path);
      } on FileSystemException {
        markTestSkipped('This host cannot create links.');
        return;
      }

      await expectLater(
        repository.packModDirectory(
          projectDir.path,
          outputDir: p.join(root.path, 'out'),
        ),
        throwsA(
          isA<StateError>().having(
            (error) => error.message,
            'message',
            contains('not reached through one: dist/art/icon.png'),
          ),
        ),
      );
    });

    group('refuses a file named other than the manifest says', () {
      Future<void> refused(String declared, String found) => expectLater(
        repository.packModDirectory(
          projectDir.path,
          outputDir: p.join(root.path, 'out'),
        ),
        throwsA(
          isA<StateError>().having(
            (error) => error.message,
            'message',
            contains('icon names $declared; the file is $found.'),
          ),
        ),
      );

      test('in letter case, already staged from assets/', () async {
        writeManifest('assets/icon.png');
        writeIcon('assets/Icon.png');
        await refused('assets/icon.png', 'assets/Icon.png');
      });

      test('in letter case, found where the project tree skips', () async {
        writeManifest('dist/Listing/icon.png');
        writeIcon('dist/listing/Icon.png');
        await refused('dist/Listing/icon.png', 'dist/listing/Icon.png');
      });

      test('in Unicode form', () async {
        // Manifests hold composed (NFC) names; macOS may store the file
        // decomposed (NFD), and every host keeps whichever form it was given.
        const composed = 'assets/icône.png';
        const decomposed = 'assets/icône.png';
        writeManifest(composed);
        writeIcon(decomposed);
        await refused(composed, decomposed);
      });
    });
  });

  group('a mod with a C# project', () {
    test('ships an icon that lives outside the content folders', () async {
      writeManifest('art/icon.png');
      writeProject();
      writeIcon('art/icon.png');

      final package = await repository.packModDirectory(projectDir.path);

      final icons = packedIcons(package, 'art/icon.png');
      expect(icons, hasLength(1));
      expect(icons.single.content, iconBytes);
    });

    test('ships an icon that only the build output holds', () async {
      writeManifest('icon.png');
      writeProject(
        '''
    <None Include="art/source.png" Link="icon.png" CopyToOutputDirectory="PreserveNewest" />''',
      );
      writeIcon('art/source.png');

      final package = await repository.packModDirectory(projectDir.path);

      final icons = packedIcons(package, 'icon.png');
      expect(icons, hasLength(1));
      expect(icons.single.content, iconBytes);
    });

    test('ships an exact match from the build output over a near one in the '
        'project', () async {
      // The project keeps the art as Icon.png and its build copies it out as
      // icon.png, the name the manifest gives.
      writeManifest('icon.png');
      writeProject(
        '''
    <None Include="Icon.png" Link="icon.png" CopyToOutputDirectory="PreserveNewest" />''',
      );
      writeIcon('Icon.png');

      final package = await repository.packModDirectory(projectDir.path);

      final icons = packedIcons(package, 'icon.png');
      expect(icons.map((file) => file.name), ['icon.png']);
      expect(icons.single.content, iconBytes);
    });
  });
}
