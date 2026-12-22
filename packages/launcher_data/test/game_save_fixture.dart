import 'dart:io';

import 'package:launcher_data/src/game_saves.dart';
import 'package:launcher_domain/launcher_domain.dart';
import 'package:path/path.dart' as p;

/// The game's per-user folder in a temporary root, with the save and the
/// files the game keeps beside it, and the launcher's folder for copies.
final class GameSaveFixture {
  GameSaveFixture()
    : root = Directory.systemTemp.createTempSync('topiaforge-save-copies-');

  final Directory root;
  late final Directory game = Directory(p.join(root.path, 'game-data'))
    ..createSync();
  late final File save = File(p.join(game.path, GameSaveLocation.fileName));
  late final String folder = p.join(root.path, 'launcher', 'save-copies');
  final DateTime start = DateTime.utc(2026, 11, 30, 17, 2);
  late DateTime _next = start;

  DateTime clock() {
    final now = _next;
    _next = _next.add(const Duration(minutes: 1));
    return now;
  }

  GameSaveCopies copies() => GameSaveCopies(
    location: GameSaveLocation(game.path),
    folder: folder,
    clock: clock,
  );

  /// The sign-in, analytics, crash state and log the game keeps beside its
  /// save; none of them may ever be read, copied or moved.
  static const neighbours = {
    'robo_token.json': '{"token":"Sam sign-in"}',
    'PostHog/queue.json': 'PostHog analytics state',
    'Sentry/session.json': 'Sentry crash state',
    'SentryNative/last_crash': 'SentryNative crash state',
    'Player.log': 'Player log',
  };

  void writeNeighbours() {
    for (final entry in neighbours.entries) {
      File(p.joinAll([game.path, ...entry.key.split('/')]))
        ..parent.createSync(recursive: true)
        ..writeAsStringSync(entry.value);
    }
  }

  /// Every file in the game's folder but the save, with its bytes and time.
  Map<String, (String, DateTime)> neighbourFiles() => {
    for (final file in game.listSync(recursive: true).whereType<File>())
      if (p.basename(file.path) != GameSaveLocation.fileName)
        p.relative(file.path, from: game.path): (
          file.readAsStringSync(),
          file.lastModifiedSync(),
        ),
  };

  /// On Windows a locked file cannot be read through another handle, so a
  /// copy or listing that opened one would fail.
  Future<List<RandomAccessFile>> lockNeighbours() async {
    if (!Platform.isWindows) return const [];
    return [
      for (final name in neighbours.keys)
        await (await File(
          p.joinAll([game.path, ...name.split('/')]),
        ).open(mode: FileMode.append)).lock(),
    ];
  }

  List<File> copyFiles() => Directory(folder).existsSync()
      ? [
          for (final entry in Directory(folder).listSync())
            if (entry is File && p.basename(entry.path).startsWith('save-'))
              entry,
        ]
      : const [];

  Future<String> copyText(GameSaveCopy copy) =>
      File(p.join(folder, copy.id)).readAsString();
}

Future<GameSaveProtection> protectFor(
  GameSaveCopies copies,
  String requestId, {
  List<String> mods = const ['Gravity Gun', 'Opposite Day'],
  bool enabled = true,
}) => copies.protect(
  requestId: requestId,
  profileId: 'party',
  mods: mods,
  enabled: enabled,
);
