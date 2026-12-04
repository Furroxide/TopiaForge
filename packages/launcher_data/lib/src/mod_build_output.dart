import 'dart:io';

import 'package:path/path.dart' as p;

/// The existing output selected by mod packaging, without running a build.
/// A caller that reads an icon must still validate its project ancestry.
Directory? findExistingModBuildOutput(
  Directory root, {
  String configuration = 'Release',
}) {
  final bin = Directory(p.join(root.path, 'bin', configuration));
  final candidates = bin.existsSync()
      ? (bin.listSync().whereType<Directory>().toList()
          ..sort((left, right) => left.path.compareTo(right.path)))
      : const <Directory>[];
  return candidates.firstOrNull;
}
