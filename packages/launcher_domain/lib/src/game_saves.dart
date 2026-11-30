/// Robotopia's save as the launcher protects it: the copies it takes before
/// launches whose mods change Robotopia's own modes (the demo, the saved game
/// and level select), and whether the save last changed while such mods were
/// loaded.
library;

import 'models.dart';

/// One copy of Robotopia's save that the launcher keeps.
final class GameSaveCopy {
  GameSaveCopy({
    required this.id,
    required DateTime copiedAt,
    required this.sha256,
    this.profileId,
    Iterable<String> mods = const [],
    this.beforeRestore = false,
  }) : copiedAt = copiedAt.toUtc(),
       mods = List.unmodifiable(mods);

  /// Names this copy to the repository that keeps it; opaque elsewhere.
  final String id;

  /// When the copy was taken, in UTC.
  final DateTime copiedAt;

  /// The SHA-256 of the copied bytes, in lowercase hex.
  final String sha256;

  /// The profile whose launch took the copy, or, for a copy taken before a
  /// restore, the profile whose mods last changed the save it holds.
  final String? profileId;

  /// The names of the mods that change Robotopia's own modes in that launch,
  /// or that last changed the save a copy taken before a restore holds.
  final List<String> mods;

  /// Whether the copy holds the save as it was just before a restore
  /// replaced it, so that restore can itself be undone.
  final bool beforeRestore;
}

/// Robotopia's save last changed during a launch whose mods change
/// Robotopia's own modes, and is still as that launch left it.
final class GameSaveChange {
  GameSaveChange({
    required Iterable<String> mods,
    required DateTime changedAt,
    required this.copy,
    this.profileId,
  }) : mods = List.unmodifiable(mods),
       changedAt = changedAt.toUtc();

  /// The names of the mods that change Robotopia's own modes in that launch.
  final List<String> mods;

  /// When the launcher saw the change, in UTC.
  final DateTime changedAt;

  /// The profile that launch started.
  final String? profileId;

  /// The copy taken before that launch: the save as it was before the mods
  /// changed it.
  final GameSaveCopy copy;
}

/// What the launcher keeps of Robotopia's save.
final class GameSaves {
  GameSaves({
    this.supported = true,
    Iterable<GameSaveCopy> copies = const [],
    this.lastChange,
    DateTime? copyFailedAt,
  }) : copies = List.unmodifiable(copies),
       copyFailedAt = copyFailedAt?.toUtc();

  /// Where the launcher cannot find Robotopia's save, as on Linux.
  factory GameSaves.unsupported() => GameSaves(supported: false);

  /// How many copies the launcher keeps: the newest ones.
  static const kept = 10;

  /// Whether the launcher knows where Robotopia keeps its save here.
  final bool supported;

  /// The copies, newest first.
  final List<GameSaveCopy> copies;

  /// Set while the save is still as a launch whose mods change Robotopia's
  /// own modes left it, a copy from before that launch exists, and the
  /// player has not dismissed the notice.
  final GameSaveChange? lastChange;

  /// When the latest attempt to copy the save before a launch failed, in
  /// UTC; null once a later copy succeeds, or when none failed.
  final DateTime? copyFailedAt;
}

/// How putting a copy of Robotopia's save back ended.
enum GameSaveRestoreOutcome {
  /// The copy is back; the save it replaced was copied first.
  restored,

  /// Robotopia is running, so nothing changed.
  gameRunning,

  /// A launch or install was using the game's files, so nothing changed.
  busy,

  /// The copy is gone or no longer holds what it held, so nothing changed.
  missingCopy,

  /// The launcher cannot find Robotopia's save here, so nothing changed.
  unsupported,

  /// Reading or writing a file failed; the save was left as it was.
  failed,
}

/// The end of a restore: its outcome, a message for the player, and what the
/// launcher keeps of the save afterwards.
final class GameSaveRestore {
  const GameSaveRestore(this.outcome, this.message, {this.saves});

  final GameSaveRestoreOutcome outcome;

  /// What happened and, when nothing changed, what to do.
  final String message;

  /// The copies after the restore, when they could be read.
  final GameSaves? saves;

  bool get restored => outcome == GameSaveRestoreOutcome.restored;
}

/// Optional launcher-repository capability for Robotopia's save. Callers test
/// for it with `is`: a repository without it never copies, restores or
/// reports the save.
///
/// The save is exactly one file the game names; nothing else in the game's
/// per-user folder, where it also keeps the player's sign-in, analytics and
/// logs, is ever read, copied or moved.
abstract interface class GameSaveRepository {
  /// The copies the launcher keeps and, when it applies, the notice that the
  /// save last changed with mods. A modded launch whose exit the launcher did
  /// not see is settled first, once no launch or game holds [install].
  Future<GameSaves> loadGameSaves(GameInstall install);

  /// Puts the copy [copyId] back as Robotopia's save, only while the game is
  /// closed and no launch or install uses [install]. The save it replaces is
  /// copied first, so the restore can itself be undone, and the file is
  /// replaced in one move.
  Future<GameSaveRestore> restoreGameSave(GameInstall install, String copyId);

  /// Stops reporting the current [GameSaves.lastChange].
  Future<GameSaves> dismissGameSaveChange();
}
