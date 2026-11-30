part of '../game_saves.dart';

/// No save the launcher copies is larger than this; a bigger file is not
/// Robotopia's save as observed, and copying it ten times would fill a disk.
const _maxSaveBytes = 256 * 1024 * 1024;

/// The mutations of each copies folder in this isolate, one after another.
/// Another process is kept out by the folder's lock file.
final Map<String, Future<void>> _saveFolderTails = {};

final _random = Random.secure();

String _token() => List.generate(
  8,
  (_) => _random.nextInt(256).toRadixString(16).padLeft(2, '0'),
).join();

/// Runs [operation] holding [folder]'s lock: first in this isolate, then
/// across processes through `index.lock`, waiting at most five seconds. The
/// result arrives only once the lock file is closed again.
Future<T> _whileLocked<T>(Directory folder, Future<T> Function() operation) {
  final path = p.normalize(p.absolute(folder.path));
  final key = Platform.isWindows ? path.toLowerCase() : path;
  final result = Completer<T>();
  final previous = _saveFolderTails[key] ?? Future<void>.value();
  final tail = previous.then((_) async {
    try {
      result.complete(await _holdingLock(folder, operation));
    } on Object catch (error, stack) {
      result.completeError(error, stack);
    }
  });
  _saveFolderTails[key] = tail;
  unawaited(
    tail.then((_) {
      if (identical(_saveFolderTails[key], tail)) _saveFolderTails.remove(key);
    }),
  );
  return result.future;
}

Future<T> _holdingLock<T>(
  Directory folder,
  Future<T> Function() operation,
) async {
  await folder.create(recursive: true);
  final lock = await File(
    p.join(folder.path, 'index.lock'),
  ).open(mode: FileMode.append);
  var locked = false;
  try {
    final waited = Stopwatch()..start();
    while (!locked) {
      try {
        await lock.lock();
        locked = true;
      } on FileSystemException {
        if (waited.elapsed >= const Duration(seconds: 5)) rethrow;
        await Future<void>.delayed(const Duration(milliseconds: 25));
      }
    }
    return await operation();
  } finally {
    try {
      if (locked) await lock.unlock();
    } finally {
      await lock.close();
    }
  }
}

/// The type of [file] itself, never of what a link points at.
FileSystemEntityType _typeOf(File file) =>
    FileSystemEntity.typeSync(file.path, followLinks: false);

/// The SHA-256 of [file] in lowercase hex, or null when it does not exist.
/// Throws when it is anything but a regular file no larger than a save.
Future<String?> _sha256Of(File file) async {
  final type = _typeOf(file);
  if (type == FileSystemEntityType.notFound) return null;
  return _streamSave(file, null);
}

/// Copies [source] to [target], which must not exist yet, and returns the
/// SHA-256 of the bytes written.
Future<String> _copyHashing(File source, File target) =>
    _streamSave(source, target);

Future<String> _streamSave(File source, File? target) async {
  if (_typeOf(source) != FileSystemEntityType.file) {
    throw FileSystemException('This is not a regular file.', source.path);
  }
  final digest = _DigestSink();
  final hashing = sha256.startChunkedConversion(digest);
  final input = await source.open();
  RandomAccessFile? output;
  try {
    if (target != null) {
      await target.create(exclusive: true);
      output = await target.open(mode: FileMode.writeOnly);
    }
    var total = 0;
    while (true) {
      final chunk = await input.read(64 * 1024);
      if (chunk.isEmpty) break;
      total += chunk.length;
      if (total > _maxSaveBytes) {
        throw FileSystemException(
          'This file is larger than a Robotopia save can be.',
          source.path,
        );
      }
      hashing.add(chunk);
      await output?.writeFrom(chunk);
    }
    await output?.flush();
  } finally {
    await input.close();
    await output?.close();
  }
  hashing.close();
  return digest.value!.toString();
}

/// Replaces [save] with the bytes of [copy] in one move: the bytes go to a
/// new file beside the save, are checked against [sha256], then take the
/// save's name. No other file in the game's folder is opened or listed.
Future<void> _replaceSave(File save, File copy, String sha256) async {
  await save.parent.create(recursive: true);
  final incoming = File('${save.path}.topiaforge-${_token()}.tmp');
  try {
    if (await _copyHashing(copy, incoming) != sha256) {
      throw FileSystemException(
        'The copy changed while it was read.',
        copy.path,
      );
    }
    await incoming.rename(save.path);
  } finally {
    _deleteQuietly(incoming);
  }
}

void _deleteQuietly(File file) {
  try {
    if (_typeOf(file) == FileSystemEntityType.file) file.deleteSync();
  } on FileSystemException {
    // A leftover in the launcher's or the game's folder changes nothing the
    // game reads; it is removed on a later try.
  }
}

final class _DigestSink implements Sink<Digest> {
  Digest? value;

  @override
  void add(Digest data) => value = data;

  @override
  void close() {}
}
