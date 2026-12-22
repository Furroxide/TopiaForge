/// Robotopia's save and the copies the launcher keeps of it, in a folder of
/// the launcher's own data root.
///
/// The launcher copies the save before each launch whose mods change
/// Robotopia's own modes (the demo, the saved game and level select), keeps
/// the newest [GameSaves.kept] copies, notices when such a launch changed the
/// save, and puts a copy back on request. It touches one file in the game's
/// folder, the save itself, and nothing else there ([GameSaveLocation]).
library;

import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:math';

import 'package:crypto/crypto.dart';
import 'package:launcher_domain/launcher_domain.dart';
import 'package:path/path.dart' as p;

import 'atomic_file_writes.dart';
import 'atomic_files.dart';

part 'game_saves/save_files.dart';
part 'game_saves/save_index.dart';
part 'game_saves/save_location.dart';

/// What the launcher did with Robotopia's save before one launch.
final class GameSaveProtection {
  const GameSaveProtection(this.status, {this.copiedAt, this.error});

  final SaveCopyStatus status;

  /// When the copy of the save as it is now was taken.
  final DateTime? copiedAt;

  /// Why a copy [SaveCopyStatus.failed], for the launcher log.
  final Object? error;
}

/// The copies of Robotopia's save in [folder], and the record of the launches
/// that may change it.
final class GameSaveCopies {
  GameSaveCopies({
    required this.location,
    required String folder,
    DateTime Function()? clock,
  }) : folder = Directory(folder),
       _clock = clock ?? DateTime.now;

  /// The launcher's folder for copies, under its data root.
  static const folderName = 'save-copies';

  final GameSaveLocation location;
  final Directory folder;
  final DateTime Function() _clock;

  /// A failed copy the index could not record, as when its folder cannot
  /// be written to; cleared by the next copy that succeeds.
  DateTime? _unrecordedFailure;

  File get _indexFile => File(p.join(folder.path, 'index.json'));

  DateTime _now() {
    final now = _clock().toUtc();
    return DateTime.utc(
      now.year,
      now.month,
      now.day,
      now.hour,
      now.minute,
      now.second,
    );
  }

  /// Before a launch whose mods, [mods], change Robotopia's own modes: copies
  /// the save, or finds it unchanged since the newest copy, and remembers the
  /// launch until its exit is checked ([settleLaunch]). It settles no other
  /// launch: the caller does, first, once no game runs from any install
  /// ([settleUnseenExits]).
  Future<GameSaveProtection> protect({
    required String requestId,
    required String profileId,
    required List<String> mods,
    required bool enabled,
  }) async {
    if (!enabled) return const GameSaveProtection(SaveCopyStatus.off);
    final save = location.saveFile;
    if (save == null) {
      return const GameSaveProtection(SaveCopyStatus.unsupported);
    }
    // Nothing to copy: leave the folder untouched.
    if (_typeOf(save) == FileSystemEntityType.notFound) {
      return const GameSaveProtection(SaveCopyStatus.noSave);
    }
    try {
      // Check the persisted fields before creating a copy that the index
      // could never accept. Snapshot the input list across the async copy.
      _text(requestId);
      _text(profileId);
      final names = _names(mods);
      return await _whileLocked(folder, () async {
        _sweep(save);
        final index = await _readForChange();
        final (copy, incoming) = await _stage(
          index,
          save,
          beforeRestore: false,
          profileId: profileId,
          mods: names,
        );
        index.pending.add(
          _PendingLaunch(
            requestId: requestId,
            profileId: profileId,
            mods: names,
            saveSha256: copy.sha256,
            copyFile: copy.file,
          ),
        );
        index.copyFailedAt = null;
        await _commit(index, incoming: incoming);
        _unrecordedFailure = null;
        return GameSaveProtection(
          incoming == null ? SaveCopyStatus.unchanged : SaveCopyStatus.copied,
          copiedAt: copy.copiedAt,
        );
      });
    } on Object catch (error) {
      await _recordFailure();
      return GameSaveProtection(SaveCopyStatus.failed, error: error);
    }
  }

  /// Records that the latest copy failed, so the launcher shows it. Kept in
  /// memory when the index cannot take it.
  Future<void> _recordFailure() async {
    final failedAt = _now();
    try {
      await _whileLocked(folder, () async {
        final index = await _readForChange();
        index.copyFailedAt = failedAt;
        await _write(index);
      });
      _unrecordedFailure = null;
    } on Object {
      _unrecordedFailure = failedAt;
    }
  }

  /// After the process of [requestId] exits: compares the save with the copy
  /// taken before that launch and, when it changed, records that it last
  /// changed with that launch's mods, and when.
  Future<void> settleLaunch(String requestId) => _whileLocked(folder, () async {
    final index = await _readForChange();
    final settled = [
      for (final launch in index.pending)
        if (launch.requestId == requestId) launch,
    ];
    if (settled.isEmpty) return;
    await _settle(index, settled);
    await _write(index);
  });

  /// Whether a launch's exit is still to be checked.
  Future<bool> hasUnsettledLaunches() async =>
      (await _readOrEmpty()).pending.isNotEmpty;

  /// Forgets [requestId], a launch whose game never started: there is no run
  /// to check, so a later change of the save is never put down to it.
  Future<void> forgetLaunch(String requestId) => _whileLocked(folder, () async {
    final index = await _readForChange();
    final before = index.pending.length;
    index.pending.removeWhere((launch) => launch.requestId == requestId);
    if (index.pending.length != before) await _write(index);
  });

  /// Checks every launch whose exit the launcher did not see, as when it
  /// closed while the game ran. Call only while no game runs.
  Future<void> settleUnseenExits() => _whileLocked(folder, () async {
    final index = await _readForChange();
    if (index.pending.isEmpty) return;
    await _settle(index, index.pending.toList());
    await _write(index);
  });

  /// The copies, newest first, and the last change a modded launch made,
  /// while the save is still as that launch left it.
  Future<GameSaves> read() async {
    if (!location.supported) return GameSaves.unsupported();
    final index = await _readOrEmpty();
    final copies = {for (final copy in index.copies) copy.file: copy.toCopy()};
    final change = index.lastChange;
    final before = change == null ? null : copies[change.copyFile];
    GameSaveChange? lastChange;
    if (change != null && before != null && !change.dismissed) {
      String? current;
      var known = true;
      try {
        current = await _sha256Of(location.saveFile!);
      } on FileSystemException {
        known = false;
      }
      if (known && current == change.saveSha256) {
        lastChange = GameSaveChange(
          mods: change.mods,
          changedAt: change.changedAt,
          profileId: change.profileId,
          copy: before,
        );
      }
    }
    return GameSaves(
      copies: copies.values,
      lastChange: lastChange,
      copyFailedAt: _unrecordedFailure ?? index.copyFailedAt,
    );
  }

  /// Stops reporting the last change.
  Future<GameSaves> dismissChange() async {
    await _whileLocked(folder, () async {
      final index = await _readForChange();
      final change = index.lastChange;
      if (change == null || change.dismissed) return;
      index.lastChange = change.dismiss();
      await _write(index);
    });
    return read();
  }

  /// Puts the copy [copyId] back as the save. The save it replaces is copied
  /// first, then replaced in one move. Call only while no game runs.
  Future<GameSaveRestore> restore(String copyId) async {
    final save = location.saveFile;
    if (save == null) {
      return const GameSaveRestore(
        GameSaveRestoreOutcome.unsupported,
        "TopiaForge can't find Robotopia's save on this computer, so it "
        "can't put a copy back.",
      );
    }
    var replaced = false;
    try {
      return await _whileLocked(folder, () async {
        _sweep(save);
        final index = await _readForChange();
        await _settle(index, index.pending.toList());
        final chosen = index.copies.where((copy) => copy.file == copyId);
        final entry = chosen.firstOrNull;
        if (entry == null || !await _holds(entry)) {
          await _write(index);
          return GameSaveRestore(
            GameSaveRestoreOutcome.missingCopy,
            'That copy is missing or damaged, so your Robotopia save was not '
            'changed. Choose another copy.',
            saves: await read(),
          );
        }
        final hadSave = _typeOf(save) != FileSystemEntityType.notFound;
        if (hadSave) {
          // Recorded before the save is touched, so this restore can be
          // undone even if replacing the save fails.
          final (_, incoming) = await _stage(index, save, beforeRestore: true);
          await _commit(index, incoming: incoming, sparing: entry);
        }
        await _replaceSave(save, _fileOf(entry), entry.sha256);
        replaced = true;
        index.lastChange = null;
        await _commit(index);
        return GameSaveRestore(
          GameSaveRestoreOutcome.restored,
          hadSave
              ? 'Your Robotopia save is back as it was in the copy you chose. '
                    'You can also restore the previous save from your copies.'
              : 'Your missing Robotopia save was restored from the copy you chose.',
          saves: await read(),
        );
      });
    } on Object {
      // The rename is the point of no return. A later index or lock failure
      // cannot undo it, so do not encourage a second restore.
      if (replaced) {
        return const GameSaveRestore(
          GameSaveRestoreOutcome.restored,
          'Save restored. Reopen TopiaForge to refresh copies.',
        );
      }
      return const GameSaveRestore(
        GameSaveRestoreOutcome.failed,
        'Your Robotopia save could not be put back, so it was left as it '
        "was. Check that the game's folder and TopiaForge's folder can be "
        'written to, then try again.',
      );
    }
  }

  /// Stages a copy of [save] for [_commit], reusing the newest copy without
  /// a temporary file when it already holds the same bytes. A copy taken
  /// before a restore names the profile and mods of the last change when it
  /// holds the save that change left.
  Future<(_CopyEntry, File?)> _stage(
    _SaveIndex index,
    File save, {
    required bool beforeRestore,
    String? profileId,
    List<String> mods = const [],
  }) async {
    final incoming = File(p.join(folder.path, 'incoming-${_token()}.tmp'));
    try {
      final sha256 = await _copyHashing(save, incoming);
      final newest = index.copies.firstOrNull;
      // The newest copy stands for these bytes only while its file still
      // holds them, so a launch or a restore always leaves a real copy.
      if (newest != null && newest.sha256 == sha256 && await _holds(newest)) {
        _deleteQuietly(incoming);
        return (newest, null);
      }
      final copiedAt = _now();
      final change = index.lastChange;
      final changed = beforeRestore && change?.saveSha256 == sha256;
      final entry = _CopyEntry(
        file: _freeName(copiedAt, sha256),
        copiedAt: copiedAt,
        sha256: sha256,
        profileId: changed ? change!.profileId : profileId,
        mods: changed ? change!.mods : List.unmodifiable(mods),
        beforeRestore: beforeRestore,
      );
      // If the original disappeared and we copied the same save again in
      // the same second, its filename can be reused. Keep only the new row.
      index.copies.removeWhere((old) => old.file == entry.file);
      index.copies.insert(0, entry);
      return (entry, incoming);
    } on Object {
      _deleteQuietly(incoming);
      rethrow;
    }
  }

  String _freeName(DateTime copiedAt, String sha256) {
    final stamp = _formatUtcSecond(
      copiedAt,
    ).replaceAll('-', '').replaceAll(':', '');
    final stem = 'save-$stamp-${sha256.substring(0, 12)}';
    var name = '$stem.json.gz';
    for (var n = 2; File(p.join(folder.path, name)).existsSync(); n++) {
      name = '$stem-$n.json.gz';
    }
    return name;
  }

  File _fileOf(_CopyEntry entry) => File(p.join(folder.path, entry.file));

  /// Removes what an earlier copy or restore that stopped part way left:
  /// only this launcher's own files, by their exact names.
  void _sweep(File save) {
    _sweepStale(folder, _staleIncoming);
    _sweepStale(save.parent, _staleRestore);
  }

  Future<bool> _holds(_CopyEntry entry) async {
    try {
      return await _sha256Of(_fileOf(entry)) == entry.sha256;
    } on FileSystemException {
      return false;
    }
  }

  /// Checks [launches] against the save as it is now; says whether any was
  /// checked.
  Future<bool> _settle(_SaveIndex index, List<_PendingLaunch> launches) async {
    if (launches.isEmpty) return false;
    final current = await _sha256Of(location.saveFile!);
    for (final launch in launches) {
      index.pending.remove(launch);
      if (current == launch.saveSha256) continue;
      index.lastChange = _SaveChange(
        changedAt: _now(),
        profileId: launch.profileId,
        mods: launch.mods,
        saveSha256: current,
        copyFile: launch.copyFile,
      );
    }
    return true;
  }

  /// Writes [index] with only the newest [GameSaves.kept] copies, then
  /// deletes the files of the copies it no longer lists. A restore spares the
  /// copy it is about to read until it is done. Only copies the index lists
  /// are ever deleted: a copy file no index lists is the player's data.
  Future<void> _commit(
    _SaveIndex index, {
    File? incoming,
    _CopyEntry? sparing,
  }) async {
    final pruned = [
      for (final entry in index.copies.skip(GameSaves.kept))
        if (!identical(entry, sparing)) entry,
    ];
    index.copies.removeWhere(pruned.contains);
    await _write(index, incoming: incoming);
    for (final entry in pruned) {
      // Older indexes may already contain two rows for the same file.
      if (!index.copies.any((kept) => kept.file == entry.file)) {
        _deleteQuietly(_fileOf(entry));
      }
    }
  }

  static const _maxIndexBytes = 1024 * 1024;

  Future<void> _write(_SaveIndex index, {File? incoming}) async {
    try {
      // Validate the complete, pruned record before promoting a new file.
      // Even individually valid mod names can overflow the index together.
      final bytes = _encode(index);
      if (incoming != null) {
        await incoming.rename(_fileOf(index.copies.first).path);
      }
      await writeFileBytesAtomic(_indexFile, bytes);
    } finally {
      if (incoming != null) _deleteQuietly(incoming);
    }
  }

  List<int> _encode(_SaveIndex index) {
    final json = index.toJson();
    final bytes = utf8.encode(const JsonEncoder.withIndent('  ').convert(json));
    // Never replace a readable index with one the next launch must discard.
    if (bytes.length > _maxIndexBytes) {
      throw const FormatException('The save copy index is too large.');
    }
    _SaveIndex.fromJson(json);
    return bytes;
  }

  /// The index for a change: an unreadable one is moved aside, so copies can
  /// go on; one a newer launcher wrote stops the change. The copies an index
  /// set aside listed stay where they are, unlisted: they are the player's
  /// data, so nothing deletes them.
  Future<_SaveIndex> _readForChange() async {
    try {
      return await _read();
    } on FormatException {
      final aside = File(
        p.join(folder.path, 'index.unreadable-${_token()}.json'),
      );
      await _indexFile.rename(aside.path);
      return _SaveIndex();
    }
  }

  Future<_SaveIndex> _readOrEmpty() async {
    try {
      return await _read();
    } on Object {
      return _SaveIndex();
    }
  }

  Future<_SaveIndex> _read() async {
    if (await recoverAtomicBackupIfMissing(
          _indexFile,
          label: 'The save copy index',
        ) ==
        AtomicFileState.missing) {
      return _SaveIndex();
    }
    if (await _indexFile.length() > _maxIndexBytes) {
      throw const FormatException('The save copy index is too large.');
    }
    return _SaveIndex.fromJson(jsonDecode(await _indexFile.readAsString()));
  }
}
