import 'dart:convert';
import 'dart:io';

import 'package:archive/archive.dart';
import 'package:launcher_data/launcher_data.dart';
import 'package:path/path.dart' as p;
import 'package:test/test.dart';

void main() {
  test(
    'compiled CLI uses its bundled helper for compatibility and package checks',
    () async {
      final packageRoot = Directory.current.absolute.path;
      final temp = Directory.systemTemp.createTempSync(
        'topiaforge-compiled-game-compat-',
      );
      try {
        final cliName = Platform.isWindows
            ? 'topiaforge.exe'
            : Platform.isMacOS
            ? Platform.version.contains('arm64')
                  ? 'topiaforge-arm64'
                  : 'topiaforge-x64'
            : 'topiaforge';
        final extractorName = Platform.isWindows
            ? 'TopiaForge.GameCompat.Extractor.exe'
            : 'TopiaForge.GameCompat.Extractor';
        final cli = p.join(temp.path, cliName);
        final extractor = p.join(temp.path, extractorName);

        await _compile(
          packageRoot,
          p.join(packageRoot, 'bin', 'topiaforge.dart'),
          cli,
        );
        await _compile(
          packageRoot,
          p.join(packageRoot, 'test', 'fixtures', 'game_compat_probe.dart'),
          extractor,
        );

        final outsideRelease = Directory(p.join(temp.path, 'outside-release'))
          ..createSync();
        final managed = p.join(outsideRelease.path, 'Managed path with spaces');
        final result = await runBoundedProcess(
          cli,
          ['compat', '--managed', managed, '--json'],
          workingDirectory: outsideRelease.path,
          timeout: const Duration(minutes: 1),
          maxStdoutBytes: 1024 * 1024,
          maxStderrBytes: 1024 * 1024,
        );

        expect(result.exitCode, 0, reason: result.stderr);
        final report = jsonDecode(result.stdout) as Map<String, dynamic>;
        expect(report['probe'], 'packaged-game-compat');
        expect(report['arguments'], [
          'verify',
          '--managed',
          managed,
          '--format',
          'json',
        ]);
        final resolvedProbe = File(
          report['resolvedExecutable'] as String,
        ).resolveSymbolicLinksSync();
        final resolvedExtractor = File(extractor).resolveSymbolicLinksSync();
        expect(
          p.equals(resolvedProbe, resolvedExtractor),
          isTrue,
          reason:
              'the sibling executable itself must handle the request '
              '(reported $resolvedProbe, expected $resolvedExtractor)',
        );

        final overflow = await runBoundedProcess(
          cli,
          const ['compat', '--json'],
          workingDirectory: outsideRelease.path,
          environment: {
            ...Platform.environment,
            'TOPIAFORGE_GAME_COMPAT_PROBE_MODE': 'overflow',
          },
          timeout: const Duration(minutes: 1),
          maxStdoutBytes: 1024 * 1024,
          maxStderrBytes: 1024 * 1024,
        );
        expect(overflow.exitCode, 1);
        expect(overflow.stdout, isEmpty);
        expect(
          overflow.stderr,
          contains(
            'GameCompat extractor exceeded the 4 MiB combined output limit',
          ),
        );

        final package = _writePackage(outsideRelease);
        final checked = await runBoundedProcess(
          cli,
          ['check', 'package', package.path],
          workingDirectory: outsideRelease.path,
          environment: {'TOPIAFORGE_PACKAGE_VALIDATOR_PATH': ''},
          timeout: const Duration(minutes: 1),
          maxStdoutBytes: 1024 * 1024,
          maxStderrBytes: 1024 * 1024,
        );
        expect(checked.exitCode, 1);
        expect(
          checked.stderr,
          contains('TFPKG160: bundled validator rejected the fixture.'),
        );
        expect(
          checked.stdout,
          isNot(contains('Managed assembly metadata is valid')),
        );

        final legacy = await runBoundedProcess(
          cli,
          ['check', 'package', package.path],
          workingDirectory: outsideRelease.path,
          environment: {
            'TOPIAFORGE_GAME_COMPAT_PROBE_MODE': 'legacy',
            'TOPIAFORGE_PACKAGE_VALIDATOR_PATH': '',
          },
          timeout: const Duration(minutes: 1),
          maxStdoutBytes: 1024 * 1024,
          maxStderrBytes: 4 * 1024 * 1024,
        );
        expect(legacy.exitCode, 1);
        expect(
          legacy.stderr,
          contains('Re-extract the complete TopiaForge release.'),
        );

        for (final name in ['dist', 'templates', 'tools']) {
          Directory(p.join(temp.path, name)).createSync();
        }
        final game = Directory(p.join(outsideRelease.path, 'Robotopia'))
          ..createSync();
        File(p.join(game.path, 'Robotopia.exe')).createSync();
        File(
          p.join(game.path, 'Robotopia_Data', 'Managed', 'UnityEngine.dll'),
        ).createSync(recursive: true);
        final installed = await runBoundedProcess(
          cli,
          ['install', package.path, '--game-dir', game.path],
          workingDirectory: outsideRelease.path,
          environment: {
            'TOPIAFORGE_DATA_ROOT': p.join(outsideRelease.path, 'data'),
            'TOPIAFORGE_PACKAGE_VALIDATOR_PATH': '',
            'TOPIAFORGE_REPOSITORY_ROOT': temp.path,
          },
          timeout: const Duration(minutes: 1),
          maxStdoutBytes: 1024 * 1024,
          maxStderrBytes: 1024 * 1024,
        );
        expect(installed.exitCode, 1);
        expect(
          installed.stderr,
          contains('TFPKG160: bundled validator rejected the fixture.'),
        );
        expect(
          Directory(
            p.join(
              game.path,
              'BepInEx',
              'TopiaForge',
              'packages',
              'test.managed-validator',
              '1.0.0',
            ),
          ).existsSync(),
          isFalse,
        );
      } finally {
        if (temp.existsSync()) {
          temp.deleteSync(recursive: true);
        }
      }
    },
    timeout: const Timeout(Duration(minutes: 3)),
  );
}

File _writePackage(Directory directory) {
  final archive = Archive()
    ..addFile(
      ArchiveFile.string(
        'topiaforge.mod.json',
        jsonEncode({
          'schemaVersion': 6,
          'name': 'test.managed-validator',
          'displayName': 'Managed validator fixture',
          'version': '1.0.0',
          'author': {'name': 'Tester'},
          'license': 'MIT',
          'licenseFiles': ['LICENSE'],
          'entryAssembly': 'Mod.dll',
          'entryType': 'Test.Mod',
          'supportedGameVersionRange': '*',
          'supportedLoaderVersionRange': '*',
          'supportedSdkVersionRange': '*',
        }),
      ),
    )
    ..addFile(ArchiveFile.string('LICENSE', 'MIT test fixture license'))
    ..addFile(ArchiveFile.string('Mod.dll', 'fixture'));
  return File(p.join(directory.path, 'package with spaces.topiaforgemod'))
    ..writeAsBytesSync(ZipEncoder().encode(archive));
}

Future<void> _compile(String packageRoot, String source, String output) async {
  final result = await runBoundedProcess(
    Platform.resolvedExecutable,
    ['--suppress-analytics', 'compile', 'exe', source, '-o', output],
    workingDirectory: packageRoot,
    timeout: const Duration(minutes: 1),
    maxStdoutBytes: 2 * 1024 * 1024,
    maxStderrBytes: 2 * 1024 * 1024,
  );
  if (result.exitCode != 0) {
    fail(
      'Could not compile ${p.basename(source)} (exit ${result.exitCode}).\n'
      '${result.stdout}\n${result.stderr}',
    );
  }
}
