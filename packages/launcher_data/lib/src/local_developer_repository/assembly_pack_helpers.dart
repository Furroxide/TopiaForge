part of '../local_developer_repository.dart';

extension _BuiltAssemblyPackaging on LocalDeveloperRepository {
  /// The declared entry is bound directly, including nested portable paths.
  /// Other normally shipped build binaries retain their actual source too.
  ({String path, File source}) _stageBuiltAssemblies(
    Directory output,
    String declaredEntry,
    void Function(String archivePath, File source) addBuiltFile,
  ) {
    final entryPath = portableArchivePath(
      declaredEntry,
      label: 'entryAssembly',
    );
    final entrySource = File(
      p.joinAll([output.path, ...p.posix.split(entryPath)]),
    );
    if (!entrySource.existsSync()) {
      throw StateError(
        'entryAssembly was not found in build output: $entryPath',
      );
    }
    addBuiltFile(entryPath, entrySource);
    final files = output.listSync().whereType<File>().toList()
      ..sort((left, right) => left.path.compareTo(right.path));
    for (final file in files) {
      if (!_isBuiltAssemblyFile(file)) continue;
      final name = p.basename(file.path);
      if (portableArchiveCollisionKey(name) ==
              portableArchiveCollisionKey(entryPath) &&
          _samePackageFile(file, entrySource)) {
        continue;
      }
      final assembly = p.basenameWithoutExtension(file.path).toLowerCase();
      if (!LocalDeveloperPackOperations._loaderOwnedSdkAssemblyNames.contains(
        assembly,
      )) {
        addBuiltFile(name, file);
      }
    }
    return (path: entryPath, source: entrySource);
  }

  bool _isStagedBuiltEntry(
    Set<String> staged,
    ({String path, File source}) entry,
    String path,
    File source,
  ) =>
      staged.contains(path) &&
      path == entry.path &&
      _samePackageFile(source, entry.source);

  bool _isBuiltAssemblyFile(File file) =>
      const {'.dll', '.pdb'}.contains(p.extension(file.path).toLowerCase());
}
