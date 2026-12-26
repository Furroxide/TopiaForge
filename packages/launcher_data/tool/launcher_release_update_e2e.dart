import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:crypto/crypto.dart';
import 'package:launcher_data/launcher_data.dart';
import 'package:launcher_domain/launcher_domain.dart';
import 'package:path/path.dart' as p;

/// Updates a published Windows package to a release candidate, with nothing
/// replaced by a fixture: the installed launcher's own helper swaps the
/// packages, and the candidate's real launcher reports its first frame. Then
/// a candidate that cannot start must give the installed one back.
///
/// `launcher_update_e2e.dart` covers every platform in CI with stand-in
/// launchers. This one answers whether players on the last release can take
/// this candidate.
///
/// ```
/// dart run tool/launcher_release_update_e2e.dart \
///   --from-archive <published zip> --from-version 0.2.0-rc.2 \
///   --to-archive <candidate zip> --payload <topiaforge-update-v1.json> \
///   [--signature <topiaforge-update-v1.json.sig>]
/// ```
///
/// With `--signature`, the launcher's embedded key must accept the release's
/// real signature. Without it, a key made for this run signs the payload, so
/// everything but that signature is checked. GitHub is never contacted.
Future<void> main(List<String> arguments) async {
  if (!Platform.isWindows) {
    throw UnsupportedError('This check runs a Windows package.');
  }
  final inputs = _Inputs(arguments);
  if (arguments.contains(_applyOption)) {
    await _stageAndApply(inputs, arguments);
    return;
  }

  final root = await Directory.systemTemp.createTemp('tf-release-update-');
  var passed = false;
  try {
    await _accepts(inputs, Directory(p.join(root.path, 'accept')));
    await _rollsBack(inputs, Directory(p.join(root.path, 'reject')));
    passed = true;
    stdout.writeln(
      'Update ${inputs.fromVersion} -> ${inputs.toVersion} passed: '
      '${inputs.signature == null ? 'test signature' : 'release signature'}, '
      'real helper, real launcher, rollback.',
    );
  } finally {
    await _stopLaunchers(root);
    if (passed) {
      await _deleteWithRetries(root);
    } else {
      stderr.writeln('Kept for inspection: ${root.path}');
    }
  }
}

const _applyOption = '--stage-and-apply';
const _breakOption = '--break-staged';

/// The installed launcher takes the candidate and the candidate stays.
Future<void> _accepts(_Inputs inputs, Directory root) async {
  final installed = _install(inputs, root);
  await _runLauncherSide(inputs, root);
  final journal = await _finishedJournal(root);
  _expect(
    journal.phase == 'complete',
    'The candidate was not accepted: ${journal.text}',
  );
  _expect(
    _codeHash(installed) == _archiveCodeHash(inputs.toArchive),
    'The installed launcher is not the candidate.',
  );
  _expect(
    _codeHash(installed) != _archiveCodeHash(inputs.fromArchive),
    'The candidate launcher is the same as the published one.',
  );
  final health =
      jsonDecode(File(p.join(journal.folder, 'health.json')).readAsStringSync())
          as Map;
  _expect(health['healthy'] == true, 'The candidate reported no first frame.');
  final running = await _launchersIn(root);
  _expect(
    running.contains(health['processId']),
    'The candidate launcher did not stay open.',
  );
  _expect(
    !_siblings(installed).any((name) => name.startsWith('.topiaforge-')),
    'The accepted update left staging or backup folders: '
    '${_siblings(installed)}',
  );
  await _stopLaunchers(root);
  stdout.writeln(
    'Accepted: ${inputs.fromVersion} installed ${inputs.toVersion}, which '
    'reported its first frame and stayed open.',
  );
}

/// A candidate that cannot start gives the published launcher back.
Future<void> _rollsBack(_Inputs inputs, Directory root) async {
  final installed = _install(inputs, root);
  await _runLauncherSide(inputs, root, breakStaged: true);
  final journal = await _finishedJournal(root);
  _expect(
    journal.phase == 'rolled-back',
    'A launcher that cannot start was accepted: ${journal.text}',
  );
  _expect(
    _codeHash(installed) == _archiveCodeHash(inputs.fromArchive),
    'The published launcher was not restored.',
  );
  _expect(
    await _eventually(() async => (await _launchersIn(root)).isNotEmpty),
    'The restored launcher was not opened again.',
  );
  await _stopLaunchers(root);
  stdout.writeln(
    'Rolled back: a candidate that cannot start gave ${inputs.fromVersion} '
    'back and opened it.',
  );
}

/// Runs the installed launcher's side in a process of its own, because the
/// helper first waits for the process that staged the update to exit.
Future<void> _runLauncherSide(
  _Inputs inputs,
  Directory root, {
  bool breakStaged = false,
}) async {
  final result = await Process.run(
    Platform.resolvedExecutable,
    [
      Platform.script.toFilePath(),
      ...inputs.arguments,
      _applyOption,
      root.path,
      if (breakStaged) _breakOption,
    ],
    environment: _isolated(root),
    includeParentEnvironment: false,
  );
  _expect(
    result.exitCode == 0,
    'The installed launcher could not stage the update:\n'
    '${result.stdout}${result.stderr}',
  );
}

/// What the helper and the launchers it opens run with: their own data, and
/// none of the places a launcher looks for Robotopia. They would otherwise
/// find this computer's game and write to its folder.
Map<String, String> _isolated(Directory root) => {
  for (final MapEntry(:key, :value) in Platform.environment.entries)
    if (!const {
      'LOCALAPPDATA',
      'PROGRAMFILES',
      'PROGRAMFILES(X86)',
      'STEAM_PATH',
      'STEAM_COMPAT_CLIENT_INSTALL_PATH',
      'ROBOTOPIA_GAME_DIR',
      'TOPIAFORGE_DATA_ROOT',
    }.contains(key.toUpperCase()))
      key: value,
  'LOCALAPPDATA': p.join(root.path, 'local'),
  'TOPIAFORGE_DATA_ROOT': _dataRoot(root),
};

Future<void> _stageAndApply(_Inputs inputs, List<String> arguments) async {
  final root = Directory(arguments[arguments.indexOf(_applyOption) + 1]);
  final payload = inputs.payload.readAsBytesSync();
  final signature = inputs.signature;
  final LauncherUpdateTrustStore trust;
  final Uint8List signatureBytes;
  if (signature == null) {
    final key = await LauncherUpdateKeyMaterial.generate();
    trust = LauncherUpdateTrustStore([key.publicKey]);
    signatureBytes = await key.sign(payload);
  } else {
    trust = LauncherUpdateTrustStore.embedded();
    signatureBytes = signature.readAsBytesSync();
  }
  final repository = LocalLauncherUpdateRepository(
    dataRoot: _dataRoot(root),
    transport: _ReleaseTransport(
      payload: payload,
      signature: signatureBytes,
      archive: inputs.toArchive.readAsBytesSync(),
    ),
    trustStore: trust,
    installation: LauncherInstallationLayout.detect(
      resolvedExecutable: _launcher(_installRoot(root)),
    ),
  );
  try {
    final available = await repository.checkForUpdate(
      currentVersion: inputs.fromVersion,
      channel: LauncherUpdateChannel.beta,
    );
    final candidate = available.candidate;
    _expect(
      available.phase == LauncherUpdatePhase.available && candidate != null,
      '${inputs.fromVersion} is not offered the update: ${available.message}',
    );
    final staged = await repository.stageUpdate(candidate!);
    _expect(
      staged.phase == LauncherUpdatePhase.staged,
      'The update did not stage: ${staged.message}',
    );
    if (arguments.contains(_breakOption)) {
      final plan = LauncherUpdateTransactionPlan.read(
        File(staged.stagedPlanPath),
      );
      _code(plan.stagedRoot).writeAsStringSync('not a launcher');
    }
    await repository.applyStagedUpdate(staged);
  } finally {
    await repository.dispose();
  }
}

String _installRoot(Directory root) => p.join(root.path, 'TopiaForge');
String _dataRoot(Directory root) => p.join(root.path, 'data');
String _launcher(String installed) =>
    p.join(installed, WindowsLauncherPackage.launcherRelativePath);
File _code(String installed) =>
    File(p.join(p.dirname(_launcher(installed)), 'data', 'app.so'));
String _codeHash(String installed) =>
    sha256.convert(_code(installed).readAsBytesSync()).toString();

String _archiveCodeHash(File archive) {
  final entry = _decode(
    archive,
  ).entries.singleWhere((entry) => entry.name == 'launcher/data/app.so');
  return sha256
      .convert(entry.readBytes(maxBytes: 512 * 1024 * 1024))
      .toString();
}

SafeZipArchive _decode(File archive) => SafeZipArchive.decode(
  archive.readAsBytesSync(),
  policy: const SafeArchivePolicy(
    maxArchiveBytes: 512 * 1024 * 1024,
    maxEntries: 20000,
    maxEntryBytes: 512 * 1024 * 1024,
    maxExpandedBytes: 2 * 1024 * 1024 * 1024,
  ),
  label: 'Release package',
);

String _install(_Inputs inputs, Directory root) {
  final installed = Directory(_installRoot(root))..createSync(recursive: true);
  _decode(inputs.fromArchive).extractTo(installed);
  // The launchers this opens would otherwise ask GitHub for updates.
  File(p.join(_dataRoot(root), 'settings.json'))
    ..createSync(recursive: true)
    ..writeAsStringSync(
      jsonEncode({
        'launcherUpdates': {'checkAutomatically': false},
      }),
    );
  return installed.path;
}

List<String> _siblings(String installed) => [
  for (final entry in Directory(p.dirname(installed)).listSync())
    p.basename(entry.path),
];

typedef _Journal = ({String phase, String folder, String text});

/// Waits for the helper to exit before reading its journal: an open journal
/// stops the helper from replacing it, which rolls the update back.
Future<_Journal> _finishedJournal(Directory root) async {
  _expect(
    await _eventually(() async => (await _running(_helper, root)).isEmpty),
    'The update helper did not finish.',
  );
  final transactions = Directory(
    p.join(_dataRoot(root), 'updates', 'transactions'),
  );
  final folder = transactions.listSync().whereType<Directory>().single.path;
  final text = File(p.join(folder, 'journal.json')).readAsStringSync();
  final phase = (jsonDecode(text) as Map)['phase'] as String;
  return (phase: phase, folder: folder, text: text);
}

/// Polls for longer than the 45 seconds the helper allows a first frame.
Future<bool> _eventually(Future<bool> Function() check) async {
  final watch = Stopwatch()..start();
  while (watch.elapsed < const Duration(seconds: 75)) {
    if (await check()) return true;
    await Future<void>.delayed(const Duration(milliseconds: 250));
  }
  return false;
}

const _helper = 'topiaforge-update-helper';

Future<List<int>> _launchersIn(Directory root) =>
    _running('topiaforge_launcher', root);

/// The processes called [name] running from under [root], and no others.
Future<List<int>> _running(String name, Directory root) async {
  final result = await Process.run('powershell', [
    '-NoProfile',
    '-NonInteractive',
    '-Command',
    'Get-Process $name -ErrorAction SilentlyContinue | '
        r'ForEach-Object { "$($_.Id)|$($_.Path)" }',
  ]);
  final inside = root.resolveSymbolicLinksSync().toLowerCase();
  return [
    for (final line in const LineSplitter().convert('${result.stdout}'))
      if (line.split('|') case [
        final id,
        final path,
      ] when p.isWithin(inside, path.trim().toLowerCase()))
        int.parse(id),
  ];
}

Future<void> _stopLaunchers(Directory root) async {
  if (!root.existsSync()) return;
  for (final id in await _launchersIn(root)) {
    Process.killPid(id);
  }
}

Future<void> _deleteWithRetries(Directory root) async {
  for (var attempt = 0; ; attempt++) {
    try {
      await root.delete(recursive: true);
      return;
    } on FileSystemException {
      // Windows holds a stopped launcher's files for a moment.
      if (attempt == 20) rethrow;
      await Future<void>.delayed(const Duration(milliseconds: 250));
    }
  }
}

void _expect(bool condition, String message) {
  if (!condition) throw StateError(message);
}

final class _Inputs {
  _Inputs(List<String> arguments)
    : fromArchive = File(_required(arguments, '--from-archive')),
      fromVersion = _required(arguments, '--from-version'),
      toArchive = File(_required(arguments, '--to-archive')),
      payload = File(_required(arguments, '--payload')),
      signature = arguments.contains('--signature')
          ? File(_required(arguments, '--signature'))
          : null;

  final File fromArchive;
  final String fromVersion;
  final File toArchive;
  final File payload;
  final File? signature;

  late final String toVersion =
      (jsonDecode(payload.readAsStringSync()) as Map)['version'] as String;

  List<String> get arguments => [
    '--from-archive',
    fromArchive.absolute.path,
    '--from-version',
    fromVersion,
    '--to-archive',
    toArchive.absolute.path,
    '--payload',
    payload.absolute.path,
    if (signature != null) ...['--signature', signature!.absolute.path],
  ];

  static String _required(List<String> arguments, String name) {
    final index = arguments.indexOf(name);
    if (index < 0 || index + 1 >= arguments.length) {
      throw FormatException('Missing $name.');
    }
    return arguments[index + 1];
  }
}

/// Serves the release as GitHub would once it is published.
final class _ReleaseTransport implements LauncherUpdateTransport {
  _ReleaseTransport({
    required this.payload,
    required this.signature,
    required this.archive,
  }) : _json = (jsonDecode(utf8.decode(payload)) as Map).cast();

  final Uint8List payload;
  final Uint8List signature;
  final Uint8List archive;
  final Map<String, Object?> _json;

  String get _tag => _json['tag']! as String;
  Map<String, Object?> get _artifact =>
      ((_json['platforms']! as Map)['windows-x64'] as Map).cast();
  String _url(String name) =>
      'https://github.com/furroxide/TopiaForge/releases/download/$_tag/$name';

  static const _payloadName = 'topiaforge-update-v1.json';
  static const _signatureName = 'topiaforge-update-v1.json.sig';

  @override
  Future<Uint8List> fetch(
    Uri uri, {
    required int maxBytes,
    required String label,
  }) async {
    if (uri == LocalLauncherUpdateRepository.releasesApi) {
      return Uint8List.fromList(
        utf8.encode(
          jsonEncode([
            {
              'tag_name': _tag,
              'html_url': _json['releaseUrl'],
              'draft': false,
              'prerelease': _json['channel'] == 'beta',
              'assets': [
                for (final (name, size) in [
                  (_payloadName, payload.length),
                  (_signatureName, signature.length),
                  (_artifact['assetName']! as String, archive.length),
                ])
                  {
                    'name': name,
                    'browser_download_url': _url(name),
                    'size': size,
                  },
              ],
            },
          ]),
        ),
      );
    }
    if ('$uri' == _url(_payloadName)) return payload;
    if ('$uri' == _url(_signatureName)) return signature;
    throw StateError('Unexpected request for $label: $uri');
  }

  @override
  Future<LauncherUpdateDownloadResult> download(
    Uri uri, {
    required File partialFile,
    required int expectedSize,
    required String expectedSha256,
    void Function(double progress)? onProgress,
  }) async {
    final actual = sha256.convert(archive).toString();
    _expect(
      '$uri' == _artifact['url'] &&
          expectedSize == archive.length &&
          expectedSha256 == actual,
      'The payload does not describe the candidate archive.',
    );
    partialFile.createSync(exclusive: true);
    partialFile.writeAsBytesSync(archive, flush: true);
    onProgress?.call(1);
    return LauncherUpdateDownloadResult(
      path: partialFile.path,
      size: archive.length,
      sha256: actual,
    );
  }

  @override
  void close() {}
}
