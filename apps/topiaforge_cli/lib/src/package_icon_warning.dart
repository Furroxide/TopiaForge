import 'dart:io';
import 'dart:typed_data';

import 'package:launcher_data/launcher_data.dart';
import 'package:launcher_domain/launcher_domain.dart';
import 'package:path/path.dart' as p;

import 'bounded_file_reader.dart';

/// The warning `topiaforge check package` and `topiaforge dev` print when the
/// icon a manifest declares will not be shown. It never fails a command: the
/// field is optional, and packages without an icon keep working.
String packageIconWarning(String reason) =>
    'The icon will not be shown: $reason';

/// What `check package` says about the icon [manifest] declares, read from
/// the project [root] or its existing build output, or null when there is
/// nothing to say. This check never runs a build.
///
/// The file is found by the rules `pack` applies, through the same lookup, so
/// a name that differs from the manifest's only in letter case or Unicode
/// form, or a link on the way, gets the warning that `pack` would stop with.
/// Only the file's length and its header are read. A project with a root C#
/// project that lacks the file gets a note rather than a warning, because
/// `pack` also looks for the icon in the build output. A manifest without an
/// icon, or whose icon path is unsafe, gets nothing here: manifest validation
/// reports a bad path.
LauncherIssue? packageIconIssueInDirectory(
  Directory root,
  ModManifest manifest,
) {
  final path = _iconPath(manifest);
  if (path == null) return null;
  PackageIconFile found;
  try {
    found = PackageIconFile.find(root, path);
    if (found.file == null && !found.blocked && _hasRootProject(root)) {
      final output = findExistingModBuildOutput(
        root,
        requireOrdinaryDirectories: true,
      );
      if (output != null) {
        found = PackageIconFile.inProject(root, path, buildOutput: output);
      }
    }
  } on UnsafeModBuildOutput {
    return _warning(manifest, packageIconLinkMessage(path));
  } on FileSystemException catch (error) {
    return _warning(manifest, _unreadable(path, error.message));
  }
  if (found.blocked) {
    return _warning(manifest, packageIconLinkMessage(path));
  }
  final near = found.nearPath;
  if (near != null) {
    return _warning(manifest, packageIconNameMessage(path, near));
  }
  final file = found.file;
  if (file == null) {
    return _hasRootProject(root)
        ? LauncherIssue(
            severity: IssueSeverity.info,
            subjectId: manifest.id,
            message:
                '$path is not in the project folder, so the icon is expected '
                'from the build output. Run `topiaforge check package` on the '
                'packed .topiaforgemod to check it.',
          )
        : _warning(manifest, PackageIcon.missingMessage(path));
  }
  try {
    final handle = file.openSync();
    try {
      final length = handle.lengthSync();
      final wanted = length < PackageIcon.headerLength
          ? length
          : PackageIcon.headerLength;
      final head = _readHead(handle, wanted);
      if (head.length < wanted) {
        return _warning(
          manifest,
          _unreadable(path, 'it changed while it was read.'),
        );
      }
      return _checked(manifest, PackageIcon.checkHeader(length, head));
    } finally {
      handle.closeSync();
    }
  } on FileSystemException catch (error) {
    return _warning(manifest, _unreadable(path, error.message));
  }
}

/// What `check package` and `topiaforge dev` say about the icon [manifest]
/// declares, read from a packed `.topiaforgemod` [archive], or null when there
/// is nothing to say. Only the entry's header is inflated, and its length is
/// the size the archive declares, which the archive's limits already bound.
LauncherIssue? packageIconIssueInArchive(
  SafeZipArchive archive,
  ModManifest manifest,
) {
  final path = _iconPath(manifest);
  if (path == null) return null;
  final entry = archive.entryNamed(path);
  if (entry == null || !entry.isFile || entry.isSymbolicLink) {
    return _warning(manifest, PackageIcon.missingMessage(path));
  }
  try {
    final head = entry.readHead(PackageIcon.headerLength, label: 'The icon');
    return _checked(manifest, PackageIcon.checkHeader(entry.size, head));
  } on StateError catch (error) {
    return _warning(manifest, _unreadable(path, error.message));
  }
}

String? _iconPath(ModManifest manifest) {
  if (manifest.icon.isEmpty) return null;
  try {
    return portableArchivePath(manifest.icon, label: 'icon');
  } on StateError {
    return null;
  }
}

/// Whether [root] holds a C# project, which `pack` builds and whose output
/// it searches for the icon, as it does for `apiAssemblies`. A folder that
/// cannot be listed counts as having none.
bool _hasRootProject(Directory root) {
  try {
    return listBoundedDirectorySync(root).any(
      (entity) =>
          entity is File && p.extension(entity.path).toLowerCase() == '.csproj',
    );
  } on StateError {
    return false;
  } on FileSystemException {
    return false;
  }
}

/// Up to [count] bytes from the start of [handle].
Uint8List _readHead(RandomAccessFile handle, int count) {
  final head = BytesBuilder(copy: false);
  while (head.length < count) {
    final piece = handle.readSync(count - head.length);
    if (piece.isEmpty) break;
    head.add(piece);
  }
  return head.takeBytes();
}

LauncherIssue? _checked(ModManifest manifest, PackageIconCheck check) =>
    check.isValid ? null : _warning(manifest, check.message);

LauncherIssue _warning(ModManifest manifest, String reason) => LauncherIssue(
  severity: IssueSeverity.warning,
  subjectId: manifest.id,
  message: packageIconWarning(reason),
);

String _unreadable(String path, String detail) =>
    'The icon file $path could not be read: $detail';
