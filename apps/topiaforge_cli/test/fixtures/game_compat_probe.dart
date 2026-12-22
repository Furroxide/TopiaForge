import 'dart:convert';
import 'dart:io';

void main(List<String> arguments) {
  if (arguments.firstOrNull == 'validate-package') {
    if (Platform.environment['TOPIAFORGE_GAME_COMPAT_PROBE_MODE'] == 'legacy') {
      stderr.writeln("Unknown command 'validate-package'.");
      stdout.writeln('TopiaForge GameCompat extractor usage');
      return;
    }
    if (arguments.length != 2 ||
        !File.fromUri(
          Directory(arguments[1]).uri.resolve('topiaforge.mod.json'),
        ).existsSync()) {
      exitCode = 2;
      return;
    }
    stderr.writeln('TFPKG160: bundled validator rejected the fixture.');
    exitCode = 1;
    return;
  }
  if (Platform.environment['TOPIAFORGE_GAME_COMPAT_PROBE_MODE'] == 'overflow') {
    final chunk = 'x' * (64 * 1024);
    for (var index = 0; index < 128; index += 1) {
      stdout.write(chunk);
    }
    return;
  }

  stdout.writeln(
    jsonEncode({
      'probe': 'packaged-game-compat',
      'arguments': arguments,
      'resolvedExecutable': Platform.resolvedExecutable,
    }),
  );
}
