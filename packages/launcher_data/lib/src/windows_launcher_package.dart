import 'dart:io';

import 'package:path/path.dart' as p;

/// Paths shared by Windows release packaging and the portable updater.
abstract final class WindowsLauncherPackage {
  static const entrypoint = 'TopiaForge.exe';
  static const launcherDirectory = 'launcher';
  static const launcherName = 'topiaforge_launcher.exe';
  static const cliName = 'topiaforge.exe';
  static const launcherRelativePath = '$launcherDirectory/$launcherName';
  static const cliRelativePath = '$launcherDirectory/$cliName';

  static bool hasEntrypoint(Directory root) =>
      _rootNames(root).contains(entrypoint);

  static bool hasValidRoot(Directory root) =>
      hasExpectedRoot(_rootNames(root)) &&
      FileSystemEntity.typeSync(
            p.join(root.path, entrypoint),
            followLinks: false,
          ) ==
          FileSystemEntityType.file &&
      FileSystemEntity.typeSync(
            p.join(root.path, launcherDirectory),
            followLinks: false,
          ) ==
          FileSystemEntityType.directory;

  static bool hasExpectedRoot(Set<String> names) =>
      names.length == 2 &&
      names.contains(entrypoint) &&
      names.contains(launcherDirectory);

  static Set<String> _rootNames(Directory root) => root.existsSync()
      ? root
            .listSync(followLinks: false)
            .map((entry) => p.basename(entry.path))
            .toSet()
      : const {};
}
