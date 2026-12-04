import 'dart:io';

import 'package:path/path.dart' as p;

/// Existing output cannot be searched without crossing a non-directory/link.
final class UnsafeModBuildOutput implements Exception {
  const UnsafeModBuildOutput();
}

/// The existing output selected by mod packaging, without running a build.
/// A caller that reads an icon must still validate its project ancestry.
Directory? findExistingModBuildOutput(
  Directory root, {
  String configuration = 'Release',
  bool requireOrdinaryDirectories = false,
}) {
  final bin = Directory(p.join(root.path, 'bin', configuration));
  if (requireOrdinaryDirectories && !_ordinaryAncestors(root, bin)) return null;
  if (!bin.existsSync()) return null;
  final candidates = <Directory>[];
  for (final entity in bin.listSync(followLinks: !requireOrdinaryDirectories)) {
    if (requireOrdinaryDirectories) {
      final type = FileSystemEntity.typeSync(entity.path, followLinks: false);
      if (type == FileSystemEntityType.link) throw const UnsafeModBuildOutput();
      if (type != FileSystemEntityType.directory) continue;
      final candidate = Directory(entity.path);
      if (_ordinaryAncestors(root, candidate)) candidates.add(candidate);
    } else if (entity is Directory) {
      candidates.add(entity);
    }
  }
  candidates.sort((left, right) => left.path.compareTo(right.path));
  return candidates.firstOrNull;
}

bool _ordinaryAncestors(Directory root, Directory directory) {
  final base = p.normalize(root.absolute.path);
  final target = p.normalize(directory.absolute.path);
  if (!p.equals(base, target) && !p.isWithin(base, target)) {
    throw const UnsafeModBuildOutput();
  }
  var current = base;
  for (final segment in ['.', ...p.split(p.relative(target, from: base))]) {
    current = p.join(current, segment);
    final type = FileSystemEntity.typeSync(current, followLinks: false);
    if (type == FileSystemEntityType.notFound) return false;
    if (type != FileSystemEntityType.directory) {
      throw const UnsafeModBuildOutput();
    }
  }
  return true;
}
