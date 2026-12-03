part of '../local_developer_repository.dart';

extension _ManifestIconPackaging on LocalDeveloperRepository {
  /// Stages the file the manifest's `icon` names, wherever it lives, as
  /// `apiAssemblies` entries are staged: at its portable package path, once.
  /// Content directories such as `assets/` usually staged it already.
  ///
  /// The project comes first, then the build output when there is one. A
  /// missing file fails the pack, because the manifest asks for it. So does a
  /// file whose name differs from the manifest's only in letter case or
  /// Unicode form: a host looks the icon up by the manifest's exact name, and
  /// a package must not carry two names a reader takes for one. Whether the
  /// file meets the icon contract is a warning for `check package`.
  void _stageManifestIcon(
    Map<String, Object?> manifest,
    Directory root,
    void Function(String archivePath, File source) addFile,
    Set<String> staged, {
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
    if (staged.contains(archivePath)) {
      return;
    }
    final key = _iconNameKey(archivePath);
    for (final name in staged) {
      if (key != null && _iconNameKey(name) == key) {
        _refuseIconName(archivePath, name);
      }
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
  /// Like an explicit map file, it is never reached through a link, and every
  /// name on the way must be the manifest's, exactly.
  File? _ordinaryIconFile(Directory base, String archivePath) {
    final segments = archivePath.split('/');
    final onDisk = <String>[];
    var path = base.path;
    for (final (index, segment) in segments.indexed) {
      final entity = _iconPathEntry(path, segment);
      if (entity == null) {
        return null;
      }
      onDisk.add(p.basename(entity.path));
      path = entity.path;
      final last = index == segments.length - 1;
      if (last ? entity is! File : entity is! Directory) {
        throw StateError(
          'icon must be an ordinary file, not a directory or a link, and '
          'not reached through one: $archivePath',
        );
      }
    }
    if (onDisk.join('/') != archivePath) {
      _refuseIconName(archivePath, onDisk.join('/'));
    }
    return File(path);
  }

  /// The entry of [directory] named [segment], or else one whose name a
  /// reader would take for it, or null. Listing the directory sees each name
  /// as it is stored, which a lookup by name on Windows or macOS would not.
  FileSystemEntity? _iconPathEntry(String directory, String segment) {
    final key = _iconNameKey(segment);
    FileSystemEntity? similar;
    for (final entity in Directory(directory).listSync(followLinks: false)) {
      final name = p.basename(entity.path);
      if (name == segment) {
        return entity;
      }
      if (similar == null && key != null && _iconNameKey(name) == key) {
        similar = entity;
      }
    }
    return similar;
  }

  /// The name a package reader compares, or null for one it would refuse.
  String? _iconNameKey(String name) {
    try {
      return portableArchiveCollisionKey(name, label: 'TopiaForge icon');
    } on StateError {
      return null;
    }
  }

  Never _refuseIconName(String declared, String found) => throw StateError(
    'icon names $declared; the file is $found. The names must match '
    'exactly, letter case and Unicode form included.',
  );
}
