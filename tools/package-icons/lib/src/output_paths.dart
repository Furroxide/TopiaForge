import 'dart:io';

/// Rejects a preview destination that aliases a package output before rendering.
/// Relative paths remain relative to the renderer's working directory.
void checkContactSheetPath(File sheet, Iterable<File> packageFiles) {
  final sheetPath = _resolvedPath(sheet);
  for (final file in packageFiles) {
    final sameFile =
        sheet.existsSync() &&
        file.existsSync() &&
        FileSystemEntity.identicalSync(sheet.path, file.path);
    if (sameFile || sheetPath == _resolvedPath(file)) {
      throw ArgumentError('The contact sheet must not replace a package icon.');
    }
  }
}

/// Resolves links in existing ancestry even when the final file is new.
String _resolvedPath(File file) {
  var ancestor = File.fromUri(file.absolute.uri.normalizePath());
  final missing = <String>[];
  while (FileSystemEntity.typeSync(ancestor.path) ==
      FileSystemEntityType.notFound) {
    missing.add(ancestor.uri.pathSegments.last);
    final parent = ancestor.parent;
    if (parent.path == ancestor.path) {
      throw const FileSystemException('The output path cannot be resolved.');
    }
    ancestor = File(parent.path);
  }
  var path = ancestor.resolveSymbolicLinksSync();
  for (final segment in missing.reversed) {
    path = '$path${Platform.pathSeparator}$segment';
  }
  return Platform.isWindows ? path.toLowerCase() : path;
}
