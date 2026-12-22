import 'dart:convert';
import 'dart:io';

import 'package:launcher_data/launcher_data.dart';
import 'package:path/path.dart' as p;

Future<void> verifyWindowsEntrypoint(
  Directory extracted,
  Directory workingDirectory,
  File fixture,
) async {
  final package = Directory(p.join(workingDirectory.path, 'entry point check'))
    ..createSync();
  final entrypoint = File(
    p.join(extracted.path, WindowsLauncherPackage.entrypoint),
  ).copySync(p.join(package.path, WindowsLauncherPackage.entrypoint));
  final launcher = File(
    p.join(package.path, WindowsLauncherPackage.launcherRelativePath),
  );
  launcher.parent.createSync();
  fixture.copySync(launcher.path);
  fixture.copySync(
    p.join(package.path, WindowsLauncherPackage.cliRelativePath),
  );

  const markerName = 'launcher arguments.json';
  final marker = File(p.join(launcher.parent.path, markerName));
  for (final arguments in <List<String>>[
    [],
    ['TopiaForge://join/fixture'],
  ]) {
    final started = await runBoundedProcess(
      entrypoint.path,
      arguments,
      workingDirectory: workingDirectory.path,
      environment: {'TOPIAFORGE_ENTRYPOINT_PROBE': markerName},
      timeout: const Duration(seconds: 8),
    );
    final deadline = DateTime.now().add(const Duration(seconds: 5));
    while ((!marker.existsSync() || marker.lengthSync() == 0) &&
        DateTime.now().isBefore(deadline)) {
      await Future<void>.delayed(const Duration(milliseconds: 50));
    }
    if (started.exitCode != 0 ||
        !marker.existsSync() ||
        marker.readAsStringSync() != jsonEncode(arguments)) {
      throw StateError(
        'TopiaForge.exe did not open its launcher with the requested arguments.',
      );
    }
    marker.deleteSync();
  }

  const cliArguments = ['two words', 'quoted"value'];
  final cli = await Process.start(entrypoint.path, [
    'cli-probe',
    ...cliArguments,
  ], workingDirectory: workingDirectory.path);
  try {
    final output = utf8.decoder.bind(cli.stdout).join();
    final errors = utf8.decoder.bind(cli.stderr).join();
    cli.stdin.writeln('stdin through the entry point');
    await cli.stdin.close();
    final result = await cli.exitCode.timeout(const Duration(seconds: 8));
    final cliMarker = File(
      p.join(workingDirectory.path, 'cli working directory.txt'),
    );
    if (result != 17 ||
        (await output).trim() != jsonEncode(cliArguments) ||
        (await errors).trim() != 'cli probe stderr' ||
        !cliMarker.existsSync() ||
        cliMarker.readAsStringSync() != 'stdin through the entry point') {
      throw StateError(
        'TopiaForge.exe did not preserve CLI arguments, working directory, streams, or exit code.',
      );
    }
  } finally {
    cli.kill();
  }
}
