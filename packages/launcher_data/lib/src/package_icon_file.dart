import 'dart:io';

import 'package:path/path.dart' as p;

import 'safe_zip_archive.dart';

/// What one folder holds at the path a manifest's `icon` names, found by the
/// rules `topiaforge pack` applies: every name on the way must match the
/// manifest exactly, and nothing on the way may be a link. `pack` and
/// `topiaforge check package` share it, so they agree on every icon.
final class PackageIconFile {
  const PackageIconFile._({this.file, this.nearPath, this.blocked = false});

  /// Looks for [path], a portable package path, below [folder].
  ///
  /// Each directory on the way is listed, which sees names as they are
  /// stored, where a lookup by name on Windows or macOS would ignore letter
  /// case and Unicode form.
  factory PackageIconFile.find(Directory folder, String path) {
    final type = FileSystemEntity.typeSync(folder.path, followLinks: false);
    if (type != FileSystemEntityType.directory) {
      return PackageIconFile._(blocked: type != FileSystemEntityType.notFound);
    }
    final segments = path.split('/');
    final onDisk = <String>[];
    var exact = true;
    var current = folder.path;
    for (final (index, segment) in segments.indexed) {
      final (entity, sameName) = _entryNamed(current, segment);
      if (entity == null) {
        return const PackageIconFile._();
      }
      final last = index == segments.length - 1;
      if (last ? entity is! File : entity is! Directory) {
        // A link, or a file where a folder should be: only on the exact path
        // does it stand in the icon's way.
        return PackageIconFile._(blocked: exact && sameName);
      }
      exact = exact && sameName;
      onDisk.add(p.basename(entity.path));
      current = entity.path;
    }
    return exact
        ? PackageIconFile._(file: File(current))
        : PackageIconFile._(nearPath: onDisk.join('/'));
  }

  /// The same lookup as [PackageIconFile.find], without synchronous filesystem
  /// work on a caller's event or widget-update stack.
  static Future<PackageIconFile> findAsync(
    Directory folder,
    String path,
  ) async {
    final type = await FileSystemEntity.type(folder.path, followLinks: false);
    if (type != FileSystemEntityType.directory) {
      return PackageIconFile._(blocked: type != FileSystemEntityType.notFound);
    }
    final segments = path.split('/');
    final onDisk = <String>[];
    var exact = true;
    var current = folder.path;
    for (final (index, segment) in segments.indexed) {
      final (entity, sameName) = await _entryNamedAsync(current, segment);
      if (entity == null) return const PackageIconFile._();
      final last = index == segments.length - 1;
      if (last ? entity is! File : entity is! Directory) {
        return PackageIconFile._(blocked: exact && sameName);
      }
      exact = exact && sameName;
      onDisk.add(p.basename(entity.path));
      current = entity.path;
    }
    return exact
        ? PackageIconFile._(file: File(current))
        : PackageIconFile._(nearPath: onDisk.join('/'));
  }

  /// Finds an exact source or build-output file before reporting a near name.
  /// Every build-output ancestor inside [root] must be an ordinary directory.
  factory PackageIconFile.inProject(
    Directory root,
    String path, {
    Directory? buildOutput,
  }) {
    final source = PackageIconFile.find(root, path);
    if (source.file != null || source.blocked || buildOutput == null) {
      return source;
    }
    if (!_ordinaryBuildOutput(root, buildOutput)) {
      return const PackageIconFile._(blocked: true);
    }
    final built = PackageIconFile.find(buildOutput, path);
    if (built.file != null || built.blocked) return built;
    return source.nearPath != null ? source : built;
  }

  /// The ordinary file whose every name matches the manifest exactly.
  final File? file;

  /// When there is no such file: the path, as stored, of a file whose names
  /// differ from the manifest's only in letter case or Unicode form.
  final String? nearPath;

  /// Whether a link, or something other than a folder or a file, stands on
  /// the exact path.
  final bool blocked;
}

bool _ordinaryBuildOutput(Directory root, Directory output) {
  final rootPath = p.normalize(root.absolute.path);
  final outputPath = p.normalize(output.absolute.path);
  if (!p.equals(rootPath, outputPath) && !p.isWithin(rootPath, outputPath)) {
    return false;
  }
  var current = rootPath;
  for (final segment in [
    '.',
    ...p.split(p.relative(outputPath, from: rootPath)),
  ]) {
    current = p.join(current, segment);
    if (FileSystemEntity.typeSync(current, followLinks: false) !=
        FileSystemEntityType.directory) {
      return false;
    }
  }
  final resolvedRoot = root.resolveSymbolicLinksSync();
  final resolvedOutput = output.resolveSymbolicLinksSync();
  return p.equals(resolvedRoot, resolvedOutput) ||
      p.isWithin(resolvedRoot, resolvedOutput);
}

/// What `pack` stops with, and `check package` warns with, when the file
/// differs from the name the manifest gives it.
String packageIconNameMessage(String declared, String found) =>
    'icon names $declared; the file is $found. The names must match '
    'exactly, letter case and Unicode form included.';

/// What `pack` stops with, and `check package` warns with, when the icon is
/// not an ordinary file or is reached through a link.
String packageIconLinkMessage(String path) =>
    'icon must be an ordinary file, not a directory or a link, and not '
    'reached through one: $path';

/// The entry of [directory] named [segment], or else one whose name a package
/// reader would take for it, with whether its name is exactly [segment].
(FileSystemEntity?, bool) _entryNamed(String directory, String segment) {
  final key = _nameKey(segment);
  FileSystemEntity? similar;
  for (final entity in Directory(directory).listSync(followLinks: false)) {
    final name = p.basename(entity.path);
    if (name == segment) {
      return (entity, true);
    }
    if (similar == null && key != null && _nameKey(name) == key) {
      similar = entity;
    }
  }
  return (similar, false);
}

Future<(FileSystemEntity?, bool)> _entryNamedAsync(
  String directory,
  String segment,
) async {
  final key = _nameKey(segment);
  FileSystemEntity? similar;
  await for (final entity in Directory(directory).list(followLinks: false)) {
    final name = p.basename(entity.path);
    if (name == segment) return (entity, true);
    if (similar == null && key != null && _nameKey(name) == key) {
      similar = entity;
    }
  }
  return (similar, false);
}

/// The name a package reader compares, or null for one it would refuse.
String? _nameKey(String name) {
  try {
    return portableArchiveCollisionKey(name, label: 'TopiaForge icon');
  } on StateError {
    return null;
  }
}
