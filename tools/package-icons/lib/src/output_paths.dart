import 'dart:io';

/// Rejects a preview destination that aliases a package output before rendering.
/// Relative paths remain relative to the renderer's working directory.
void checkContactSheetPath(File sheet, Iterable<File> packageFiles) {
  final sheetPath = _resolvedPath(sheet);
  final sheetKey = _comparisonPath(sheetPath);
  for (final file in packageFiles) {
    final sameFile =
        sheet.existsSync() &&
        file.existsSync() &&
        FileSystemEntity.identicalSync(sheet.path, file.path);
    if (sameFile || sheetKey == _comparisonPath(_resolvedPath(file))) {
      throw ArgumentError('The contact sheet must not replace a package icon.');
    }
  }
  if (FileSystemEntity.typeSync(sheet.path, followLinks: false) ==
          FileSystemEntityType.link &&
      !sheet.existsSync() &&
      !File(sheetPath).parent.existsSync()) {
    throw ArgumentError(
      'The contact sheet link target parent must already exist.',
    );
  }
}

/// Resolves links in existing ancestry even when the final file is new.
String _resolvedPath(File file) {
  if (!Platform.isWindows) return _resolvedPosixPath(file);
  var pending = file;
  var remainingLinks = 40;
  while (true) {
    final absolute = pending.absolute;
    var ancestor = File.fromUri(absolute.uri.normalizePath());
    final missing = <String>[];
    var type = FileSystemEntity.typeSync(ancestor.path, followLinks: false);
    while (type == FileSystemEntityType.notFound) {
      missing.add(ancestor.uri.pathSegments.last);
      final parent = ancestor.parent;
      if (parent.path == ancestor.path) {
        throw const FileSystemException('The output path cannot be resolved.');
      }
      ancestor = File(parent.path);
      type = FileSystemEntity.typeSync(ancestor.path, followLinks: false);
    }
    if (type == FileSystemEntityType.link) {
      if (remainingLinks-- == 0) {
        throw const FileSystemException('The output path has too many links.');
      }
      final target = File(Link(ancestor.path).targetSync());
      final path = target.isAbsolute
          ? target.path
          : '${ancestor.parent.path}${Platform.pathSeparator}${target.path}';
      pending = File(_append(path, missing.reversed));
      continue;
    }
    final path = _append(ancestor.resolveSymbolicLinksSync(), missing.reversed);
    return path;
  }
}

/// POSIX follows directory links before interpreting a later parent component.
String _resolvedPosixPath(File file) {
  final pending = file.absolute.path.split('/').reversed.toList();
  var path = '/';
  var remainingLinks = 40;
  while (pending.isNotEmpty) {
    final segment = pending.removeLast();
    if (segment.isEmpty || segment == '.') continue;
    if (segment == '..') {
      path = Directory(path).parent.path;
      continue;
    }
    final next = File(path == '/' ? '/$segment' : '$path/$segment');
    if (FileSystemEntity.typeSync(next.path, followLinks: false) ==
        FileSystemEntityType.link) {
      if (remainingLinks-- == 0) {
        throw const FileSystemException('The output path has too many links.');
      }
      final target = Link(next.path).targetSync();
      if (target.startsWith('/')) path = '/';
      pending.addAll(target.split('/').reversed);
    } else {
      path = next.path;
    }
  }
  return path;
}

String _append(String path, Iterable<String> segments) {
  for (final segment in segments) {
    path = '$path${Platform.pathSeparator}$segment';
  }
  return path;
}

String _comparisonPath(String path) {
  if (!Platform.isWindows) return path;
  // Match the Win32 component spelling used by the renderer's File writes.
  var native = path
      .replaceAll('/', r'\')
      .split(r'\')
      .map((part) => part.replaceFirst(RegExp(r'[ .]+$'), ''))
      .join(r'\');
  if (native.toUpperCase().startsWith(r'\\?\UNC\')) {
    native = r'\\' + native.substring(8);
  } else if (native.startsWith(r'\\?\')) {
    native = native.substring(4);
  }
  return native.toLowerCase();
}
