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
    void Function(String archivePath, File source) addFile, {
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
      addFile(archivePath, file);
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
    final icon = _manifestIconPath(manifest);
    if (icon == null ||
        path == icon ||
        _iconNameKey(path) != _iconNameKey(icon)) {
      return false;
    }
    final field = _requiredPackagePath(manifest, path);
    if (field != null) {
      throw StateError(
        'icon $icon conflicts with required $field entry $path.',
      );
    }
    return true;
  }

  bool _skipUndeclaredPlaceholder(Map<String, Object?> manifest, String path) =>
      p.posix.basename(path) == '.gitkeep' &&
      path != _manifestIconPath(manifest) &&
      _requiredPackagePath(manifest, path) == null;

  void _requireSameIconSource(
    Map<String, Object?> manifest,
    String path,
    File? previous,
    File source, {
    bool requiredSource = false,
  }) {
    if (previous != null && _samePackageFile(previous, source)) return;
    if (requiredSource ||
        previous == null ||
        _requiredPackagePath(manifest, path) != null) {
      throw StateError(
        'icon $path conflicts with a different required package source.',
      );
    }
  }

  bool _samePackageFile(File first, File second) {
    try {
      return FileSystemEntity.identicalSync(first.path, second.path);
    } on FileSystemException {
      throw StateError('The package file identity could not be checked.');
    }
  }

  /// Package paths with another declared role must never be discarded as art.
  String? _requiredPackagePath(Map<String, Object?> manifest, String path) {
    final required = <String, String>{
      'topiaforge.mod.json': 'generated manifest',
      _multiplayerContractLockName: 'generated contract lock',
      'bindings/${manifest['name']}.gamebindings.json': 'game bindings',
    };
    void add(Object? value, String field) {
      if (value is String && value.isNotEmpty) {
        required[portableArchivePath(value)] = field;
      }
      if (value is List) {
        for (final item in value) {
          add(item, field);
        }
      }
    }

    for (final field in [
      'entryAssembly',
      'apiAssemblies',
      'licenseFiles',
      'screenshots',
    ]) {
      add(manifest[field], field);
    }
    final hashes = manifest['hashes'];
    if (hashes is Map) add(hashes.keys.toList(), 'hashes');
    void nested(Object? value, String field) {
      if (value is List) {
        for (final item in value) {
          nested(item, field);
        }
      } else if (value is Map) {
        for (final entry in value.entries) {
          final key = entry.key.toString();
          if (const {
            'assembly',
            'file',
            'bundle',
            'definition',
            'synchronizedFiles',
          }.contains(key)) {
            add(entry.value, '$field.$key');
          } else {
            nested(entry.value, '$field.$key');
          }
        }
      }
    }

    for (final field in ['contributions', 'ui', 'multiplayer']) {
      nested(manifest[field], field);
    }
    return required[path];
  }

  String? _manifestIconPath(Map<String, Object?> manifest) {
    final icon = manifest['icon'];
    return icon is String && icon.isNotEmpty ? portableArchivePath(icon) : null;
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
