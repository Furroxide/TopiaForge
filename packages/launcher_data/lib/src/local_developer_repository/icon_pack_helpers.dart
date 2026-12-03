part of '../local_developer_repository.dart';

extension _ManifestIconPackaging on LocalDeveloperRepository {
  /// Stages the file the manifest's `icon` names, wherever it lives, as
  /// `apiAssemblies` entries are staged: at its portable package path, once.
  /// Content directories such as `assets/` usually staged it already.
  ///
  /// The project comes first, then the build output when there is one. A
  /// missing file fails the pack, because the manifest asks for it. Whether
  /// the file meets the icon contract is a warning for `check package`.
  void _stageManifestIcon(
    Map<String, Object?> manifest,
    Directory root,
    void Function(String archivePath, File source) addFile,
    bool Function(String archivePath) hasArchivePath, {
    Directory? buildOutput,
  }) {
    final icon = manifest['icon'];
    if (icon is! String || icon.trim().isEmpty) {
      return;
    }
    final archivePath = _portableDeveloperArchivePath(
      p.posix.joinAll(p.split(icon)),
      label: 'TopiaForge icon',
    );
    if (hasArchivePath(archivePath)) {
      return;
    }
    for (final base in [root, ?buildOutput]) {
      final source = _ordinaryIconFile(base, archivePath);
      if (source != null) {
        addFile(archivePath, source);
        return;
      }
    }
    throw StateError(
      'icon was not found: $icon. Add the file or remove the icon field.',
    );
  }

  /// The icon at [archivePath] below [base], or null when it is not there.
  /// Like an explicit map file, it is never reached through a link.
  File? _ordinaryIconFile(Directory base, String archivePath) {
    final segments = archivePath.split('/');
    var path = base.path;
    for (final (index, segment) in segments.indexed) {
      path = p.join(path, segment);
      final type = FileSystemEntity.typeSync(path, followLinks: false);
      if (type == FileSystemEntityType.notFound) {
        return null;
      }
      final last = index == segments.length - 1;
      final wanted = last
          ? FileSystemEntityType.file
          : FileSystemEntityType.directory;
      if (type != wanted) {
        throw StateError(
          'icon must be an ordinary file, not a directory or a link, and '
          'not reached through one: $archivePath',
        );
      }
    }
    return File(path);
  }
}
