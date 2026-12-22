import 'dart:convert';
import 'dart:io';
import 'package:path/path.dart' as p;
import 'bounded_process.dart';
import 'process_identity.dart';

typedef LaunchProbeRunner =
    Future<BoundedProcessResult> Function(
      List<String> arguments,
      Map<String, String> environment,
    );

/// True is running, false is verified absent, null is unavailable or ambiguous.
Future<bool?> probeLaunchProcessRunning(String executablePath) async {
  if (!p.isAbsolute(executablePath) || executablePath.contains('\u0000')) {
    return null;
  }
  if (Platform.isWindows) {
    return probeWindowsLaunchProcessRunning(executablePath);
  }
  if (Platform.isLinux) return probeLinuxLaunchProcessRunning(executablePath);
  if (!Platform.isMacOS) return null;
  try {
    final target = p.normalize(executablePath);
    final result = await runBoundedProcess(
      '/usr/bin/pgrep',
      ['-f', '^${escapePosixExtendedRegex(target)}([[:space:]]|\$)'],
      timeout: const Duration(seconds: 5),
      maxStdoutBytes: 65536,
      maxStderrBytes: 4096,
    );
    if (result.exitCode == 1 &&
        result.stdout.trim().isEmpty &&
        result.stderr.trim().isEmpty) {
      return false;
    }
    if (result.exitCode != 0 || result.stderr.trim().isNotEmpty) return null;
    final ids = result.stdout.trim().split(RegExp(r'\s+'));
    if (ids.any((id) => int.tryParse(id) == null)) return null;
    return ids.any((id) => int.parse(id) != pid);
  } on Object {
    return null;
  }
}

/// [probeLaunchProcessRunning] for each of [executablePaths]. On Windows one
/// process listing answers for every path with the same file name, so a
/// check of several installs of the game is one PowerShell call.
Future<Map<String, bool?>> probeLaunchProcessesRunning(
  Iterable<String> executablePaths,
) async {
  final targets = executablePaths.toSet();
  if (!Platform.isWindows) {
    return {
      for (final target in targets)
        target: await probeLaunchProcessRunning(target),
    };
  }
  return {
    for (final target in targets) target: null,
    ...await probeWindowsLaunchProcessesRunning([
      for (final target in targets)
        if (p.isAbsolute(target) && !target.contains('\u0000')) target,
    ]),
  };
}

Future<bool?> probeWindowsLaunchProcessRunning(
  String executablePath, {
  LaunchProbeRunner? runProbe,
  String Function(String path)? resolveImage,
}) async => (await probeWindowsLaunchProcessesRunning(
  [executablePath],
  runProbe: runProbe,
  resolveImage: resolveImage,
))[executablePath];

/// [probeWindowsLaunchProcessRunning] for each of [executablePaths], from
/// one process listing for each file name among them.
Future<Map<String, bool?>> probeWindowsLaunchProcessesRunning(
  Iterable<String> executablePaths, {
  LaunchProbeRunner? runProbe,
  String Function(String path)? resolveImage,
}) async {
  final byName = <String, List<String>>{};
  for (final target in executablePaths) {
    byName
        .putIfAbsent(p.windows.basename(target).toLowerCase(), () => [])
        .add(target);
  }
  final resolve =
      resolveImage ?? (path) => File(path).resolveSymbolicLinksSync();
  final answers = <String, bool?>{};
  for (final targets in byName.values) {
    final running = await _windowsProcessImages(targets.first, runProbe);
    for (final target in targets) {
      answers[target] = running == null
          ? null
          : _windowsImageListed(target, running, resolve);
    }
  }
  return answers;
}

/// Whether a listing of the processes with the game's file name shows a
/// game that can write Robotopia's save. The save is per user, so every copy
/// of the game writes it: any listed process counts, whatever its path, and
/// a listing that could not be taken counts as a running game.
bool anyListedGameRunning(List<String>? listed) => listed?.isNotEmpty ?? true;

/// [anyListedGameRunning] from one Windows listing of the processes with
/// [executablePath]'s file name, wherever they run from. Only that file name
/// is taken from [executablePath]; the file need not exist.
Future<bool> probeWindowsGameRunningAnywhere(
  String executablePath, {
  LaunchProbeRunner? runProbe,
}) async =>
    anyListedGameRunning(await _windowsProcessImages(executablePath, runProbe));

/// Whether [running] lists [executablePath], or null when an image cannot
/// be resolved.
bool? _windowsImageListed(
  String executablePath,
  List<String> running,
  String Function(String path) resolve,
) {
  if (running.isEmpty) return false;
  try {
    final target = p.windows.normalize(resolve(executablePath)).toLowerCase();
    return running.any(
      (path) => p.windows.normalize(resolve(path)).toLowerCase() == target,
    );
  } on Object {
    return null;
  }
}

/// The executables of every process with [executablePath]'s file name, or
/// null when the listing fails or shows anything unexpected.
Future<List<String>?> _windowsProcessImages(
  String executablePath,
  LaunchProbeRunner? runProbe,
) async {
  try {
    final bytes = windowsLaunchRunningProbeScript.codeUnits
        .expand((unit) => [unit & 255, unit >> 8])
        .toList();
    final arguments = [
      '-NoProfile',
      '-NonInteractive',
      '-ExecutionPolicy',
      'Bypass',
      '-EncodedCommand',
      base64Encode(bytes),
    ];
    final environment = {'TOPIAFORGE_PROCESS_PROBE_TARGET': executablePath};
    final result = runProbe == null
        ? await runBoundedProcess(
            '${Platform.environment['SystemRoot']}\\System32\\WindowsPowerShell\\v1.0\\powershell.exe',
            arguments,
            environment: environment,
            timeout: const Duration(seconds: 10),
            maxStdoutBytes: 4096,
            maxStderrBytes: 4096,
          )
        : await runProbe(arguments, environment);
    if (result.exitCode != 0 || result.stderr.trim().isNotEmpty) return null;
    final decoded = jsonDecode(result.stdout);
    if (decoded is! Map ||
        decoded.length != 2 ||
        decoded['schemaVersion'] is! int ||
        decoded['schemaVersion'] != 1 ||
        decoded['paths'] is! List) {
      return null;
    }
    final paths = decoded['paths'] as List;
    if (paths.length > 32768 ||
        paths.any(
          (path) =>
              path is! String ||
              path.trim().isEmpty ||
              path.contains('\u0000') ||
              !p.windows.isAbsolute(path),
        )) {
      return null;
    }
    return paths.cast<String>();
  } on Object {
    return null;
  }
}

Future<bool?> probeLinuxLaunchProcessRunning(
  String executablePath, {
  Directory? procRoot,
  Future<String> Function(String path)? readLink,
}) async {
  final root = procRoot ?? Directory('/proc');
  final elapsed = Stopwatch()..start();
  try {
    if (!await root.exists()) return null;
    var count = 0;
    await for (final entity in root.list(followLinks: false)) {
      if (++count > 32768 || elapsed.elapsed >= const Duration(seconds: 10)) {
        return null;
      }
      final processId = int.tryParse(p.basename(entity.path));
      if (processId == null || processId == pid || processId <= 0) continue;
      if (entity is! Directory) return null;
      try {
        final shown = await _linuxArguments(entity);
        if (shown == null) return null;
        var view = entity;
        var arguments = shown;
        if (arguments.every((value) => value.isEmpty)) {
          // A process whose main thread has exited shows no arguments and no
          // exe link, even to its own account, but its other threads share
          // its memory and still show both: the first of them that shows
          // arguments decides. A kernel thread or a zombie has no thread but
          // itself.
          await for (final thread in Directory(
            p.join(entity.path, 'task'),
          ).list(followLinks: false)) {
            if (p.basename(thread.path) == p.basename(entity.path)) continue;
            if (++count > 32768 ||
                elapsed.elapsed >= const Duration(seconds: 10)) {
              return null;
            }
            final threadShown = await _linuxArguments(Directory(thread.path));
            if (threadShown == null) return null;
            if (threadShown.any((value) => value.isNotEmpty)) {
              view = Directory(thread.path);
              arguments = threadShown;
              break;
            }
          }
        }
        if (processArgumentsReferenceExecutable(arguments, executablePath)) {
          return true;
        }
        final link = readLink ?? (path) => Link(path).target();
        String? image;
        try {
          image = await link(p.join(view.path, 'exe'));
        } on Object {
          // Another account's process, PID 1 included, shows its arguments
          // but refuses its exe and cwd links: its arguments alone decide
          // below. A kernel thread or a zombie has none. A process gone by
          // now is skipped.
          if (!await entity.exists()) continue;
        }
        final target = _canonicalProbeImage(executablePath);
        if (image != null) {
          if (!p.isAbsolute(image)) return null;
          if (_canonicalProbeImage(image) == target) return true;
        }
        for (final argument in arguments.where((value) => value.isNotEmpty)) {
          final name = argument.split(RegExp(r'[/\\]')).last;
          if (name.toLowerCase() != p.basename(executablePath).toLowerCase()) {
            continue;
          }
          if (p.isAbsolute(argument)) {
            if (_canonicalProbeImage(argument) == target) return true;
          } else {
            // Wine drive mappings are not inferred from an arbitrary process.
            if (p.windows.isAbsolute(argument)) return null;
            final cwd = await link(p.join(view.path, 'cwd'));
            if (!p.isAbsolute(cwd)) return null;
            if (_canonicalProbeImage(p.join(cwd, argument)) == target) {
              return true;
            }
          }
        }
      } on Object {
        // A verified disappeared PID is harmless; a present unreadable one is unknown.
        if (await entity.exists()) return null;
      }
    }
    return false;
  } on Object {
    return null;
  }
}

// The arguments /proc shows for a process or one of its threads, or null when
// they are too long to judge.
Future<List<String>?> _linuxArguments(Directory process) async {
  final bytes = <int>[];
  await for (final chunk in File(
    p.join(process.path, 'cmdline'),
  ).openRead().timeout(const Duration(seconds: 1))) {
    if (chunk.length > 1024 * 1024 - bytes.length) return null;
    bytes.addAll(chunk);
  }
  return utf8.decode(bytes).split('\u0000');
}

String _canonicalProbeImage(String path) {
  try {
    return File(path).resolveSymbolicLinksSync();
  } on FileSystemException {
    // A running image can be deleted; its native recorded path is still useful.
    return p.normalize(
      path.endsWith(' (deleted)') ? path.substring(0, path.length - 10) : path,
    );
  }
}

// A failed query or unreadable candidate never establishes absence. The target
// arrives as data in an environment value, never as interpolated PowerShell code.
// Progress is silenced: Windows PowerShell reports the module Get-CimInstance
// loads as a progress record on a redirected stderr, and any stderr makes the
// answer unknown, which would refuse every launch as Busy.
const String windowsLaunchRunningProbeScript = r'''
param([string]$TargetPath = $env:TOPIAFORGE_PROCESS_PROBE_TARGET)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
try {
  if ([string]::IsNullOrWhiteSpace($TargetPath) -or
      -not [System.IO.Path]::IsPathRooted($TargetPath)) { exit 3 }
  $target = [System.IO.Path]::GetFullPath($TargetPath)
  $name = [System.IO.Path]::GetFileName($target).Replace("'", "''")
  $candidates = @(Get-CimInstance Win32_Process -Filter "Name = '$name'" -ErrorAction Stop)
  if ($candidates.Count -gt 32768) { exit 3 }
  $paths = @()
  foreach ($candidate in $candidates) {
    $path = $candidate.ExecutablePath
    if ($path -isnot [string] -or [string]::IsNullOrWhiteSpace($path) -or
        -not [System.IO.Path]::IsPathRooted($path)) { exit 3 }
    $paths += [System.IO.Path]::GetFullPath($path)
  }
  [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
  [pscustomobject]@{ schemaVersion = 1; paths = @($paths) } | ConvertTo-Json -Compress
  exit 0
} catch { exit 3 }
''';
