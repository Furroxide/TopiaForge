part of '../local_launcher_repository.dart';

mixin _PackageIconHosting implements PackageIconRepository {
  final Map<String, Future<PackageIconImage?>> _packageIcons = {};
  final Map<String, String> _packageIconRoots = {};
  final Set<_PackageIconRead> _packageIconReads = {};
  final Map<String, int> _packageContentRevisions = {};
  final Set<String> _packageIconLogged = {};

  String _packageRootKey(String path) {
    final root = p.normalize(p.absolute(path));
    return Platform.isWindows ? root.toLowerCase() : root;
  }

  int _packageContentRevision(String path) =>
      _packageContentRevisions[_packageRootKey(path)] ?? 0;

  void _invalidatePackageIconsAt(String packagePath) {
    final root = _packageRootKey(packagePath);
    _packageContentRevisions[root] = (_packageContentRevisions[root] ?? 0) + 1;
    for (final read in _packageIconReads) {
      if (read.root == root) read.current = false;
    }
    final keys = _packageIconRoots.keys
        .where((key) => p.equals(_packageIconRoots[key]!, root))
        .toList();
    for (final key in keys) {
      _packageIcons.remove(key);
      _packageIconRoots.remove(key);
    }
  }

  @override
  Future<PackageIconImage?> loadPackageIcon(InstalledMod mod) {
    final key = '${mod.id.toLowerCase()}@${mod.version}#${mod.sourceSha256}';
    final root = _packageRootKey(mod.packagePath);
    final cached = _packageIcons[key];
    if (cached != null && _packageIconRoots[key] == root) return cached;
    // Archive identity alone cannot describe a damaged or incomplete copy in
    // another install. Replace both hits and misses when the root changes.
    _packageIcons.remove(key);
    if (_packageIcons.length >= 256) {
      final oldest = _packageIcons.keys.first;
      _packageIcons.remove(oldest);
      _packageIconRoots.remove(oldest);
    }
    _packageIconRoots[key] = root;
    final read = _PackageIconRead(root);
    _packageIconReads.add(read);
    return _packageIcons[key] = _readPackageIcon(mod, key, read);
  }

  Future<PackageIconImage?> _readPackageIcon(
    InstalledMod mod,
    String key,
    _PackageIconRead read,
  ) async {
    try {
      return await _readCurrentPackageIcon(mod, key, read);
    } finally {
      _packageIconReads.remove(read);
    }
  }

  Future<PackageIconImage?> _readCurrentPackageIcon(
    InstalledMod mod,
    String key,
    _PackageIconRead read,
  ) async {
    final declared = mod.manifest?.icon ?? '';
    if (declared.isEmpty) return null;
    var problem = packageIconUnreadable;
    PackageIconImage? image;
    try {
      // Validate before lookup or diagnostic interpolation, including for
      // programmatically constructed manifests that bypass JSON validation.
      portableArchiveCollisionKey(declared, label: 'Package icon');
      final found = await PackageIconFile.findAsync(
        Directory(mod.packagePath),
        declared,
      );
      if (found.blocked) {
        problem = packageIconLinkMessage(declared);
      } else if (found.nearPath case final near?) {
        problem = packageIconNameMessage(declared, near);
      } else if (found.file case final file?) {
        final result = await readPackageIcon(file);
        image = result.image;
        problem = result.problem ?? packageIconUnreadable;
      } else {
        problem = PackageIcon.missingMessage(declared);
      }
    } on Object {
      // Never include an I/O exception: it may contain a private path.
    }
    if (!read.current) return null;
    if (image != null) return image;
    if (_packageIconLogged.add(key)) {
      final id = ModManifest.isValidId(mod.id) ? mod.id : '?';
      await (this as LocalLauncherRepository)._appendLauncherLogBestEffort(
        'Package icon for $id not shown: $problem',
      );
    }
    return null;
  }
}

class _PackageIconRead {
  _PackageIconRead(this.root);
  final String root;
  bool current = true;
}
