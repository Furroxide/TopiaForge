import 'dart:io';

import 'package:launcher_data/launcher_data.dart';
import 'package:launcher_domain/launcher_domain.dart';
import 'package:path/path.dart' as p;

import 'bounded_file_reader.dart';

/// The warning `topiaforge check package` and `topiaforge dev` print when the
/// icon a manifest declares will not be shown. It never fails a command: the
/// field is optional, and packages without an icon keep working.
String packageIconWarning(String reason) =>
    'The icon will not be shown: $reason';

/// Why the icon [manifest] declares will not be shown, read from the project
/// directory [root], or null when there is nothing to warn about.
///
/// A manifest without an icon, or whose icon path is not a safe portable
/// path, gets no warning here: manifest validation reports the bad path.
String? packageIconProblemInDirectory(Directory root, ModManifest manifest) {
  final path = _iconPath(manifest);
  if (path == null) return null;
  final file = File(p.joinAll([root.path, ...path.split('/')]));
  if (FileSystemEntity.typeSync(file.path, followLinks: false) ==
      FileSystemEntityType.notFound) {
    return PackageIcon.missingMessage(path);
  }
  try {
    return _problem(
      PackageIcon.check(
        readBoundedRegularFileSync(
          file,
          maxBytes: CliFileLimits.package,
          allowEmpty: true,
        ),
      ),
    );
  } on StateError catch (error) {
    return _unreadable(path, error.message);
  } on FileSystemException catch (error) {
    return _unreadable(path, error.message);
  }
}

/// Why the icon [manifest] declares will not be shown, read from a packed
/// `.topiaforgemod` [archive], or null when there is nothing to warn about.
String? packageIconProblemInArchive(
  SafeZipArchive archive,
  ModManifest manifest,
) {
  final path = _iconPath(manifest);
  if (path == null) return null;
  final entry = archive.entryNamed(path);
  if (entry == null || !entry.isFile || entry.isSymbolicLink) {
    return PackageIcon.missingMessage(path);
  }
  try {
    return _problem(
      PackageIcon.check(
        entry.readBytes(
          maxBytes: archive.policy.maxEntryBytes,
          label: 'The icon',
        ),
      ),
    );
  } on StateError catch (error) {
    return _unreadable(path, error.message);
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

String? _problem(PackageIconCheck check) =>
    check.isValid ? null : check.message;

String _unreadable(String path, String detail) =>
    'The icon file $path could not be read: $detail';
