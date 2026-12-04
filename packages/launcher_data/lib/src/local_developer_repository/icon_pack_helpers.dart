part of '../local_developer_repository.dart';

extension _ManifestIconPackaging on LocalDeveloperRepository {
  /// Stages the file the manifest's `icon` names, wherever it lives, as
  /// `apiAssemblies` entries are staged: at its portable package path, once.
  /// Content directories such as `assets/` usually staged it already.
  ///
  /// The project comes first, then the build output when there is one, and a
  /// file named exactly as the manifest says wins wherever it is. A missing
  /// file fails the pack, because the manifest asks for it. So does a file
  /// whose name differs from the manifest's only in letter case or Unicode
  /// form, when no exact one is found: a host looks the icon up by the
  /// manifest's exact name, and a package must not carry two names a reader
  /// takes for one. Whether the file meets the icon contract is a warning for
  /// `check package`, which finds the file by the same rules.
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
    final found = PackageIconFile.inProject(
      root,
      archivePath,
      buildOutput: buildOutput,
    );
    if (found.blocked) {
      throw StateError(packageIconLinkMessage(archivePath));
    }
    final file = found.file;
    if (file != null) {
      if (!staged.contains(archivePath)) addFile(archivePath, file);
      return;
    }
    final near = found.nearPath;
    if (near != null) {
      throw StateError(packageIconNameMessage(archivePath, near));
    }
    throw StateError(
      'icon was not found: $icon. Add the file or remove the icon field.',
    );
  }

  /// Defer colliding variants to the exact-name lookup. If there is no exact
  /// file, that lookup fails; otherwise only the declared spelling ships.
  bool _isManifestIconVariant(Map<String, Object?> manifest, String path) {
    final icon = manifest['icon'];
    if (icon is! String ||
        icon.isEmpty ||
        path == icon ||
        _iconNameKey(path) != _iconNameKey(icon)) {
      return false;
    }
    for (final field in ['entryAssembly', 'apiAssemblies', 'licenseFiles']) {
      final required = manifest[field];
      if (required == path || (required is List && required.contains(path))) {
        throw StateError(
          'icon $icon conflicts with required $field entry $path.',
        );
      }
    }
    return true;
  }

  /// The name a package reader compares, or null for one it would refuse.
  String? _iconNameKey(String name) {
    try {
      return portableArchiveCollisionKey(name, label: 'TopiaForge icon');
    } on StateError {
      return null;
    }
  }
}
