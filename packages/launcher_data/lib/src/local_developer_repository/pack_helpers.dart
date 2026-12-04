part of '../local_developer_repository.dart';

/// Native Dart port of the retired tools/pack-mod.ps1 so packing works the
/// same on every platform (and needs no PowerShell).
extension LocalDeveloperPackOperations on LocalDeveloperRepository {
  static const _contentDirs = [
    'ref',
    'assets',
    'AssetBundles',
    'Resources',
    'Content',
  ];
  static const _buildOutputContentDirs = ['third_party'];
  static const _excludedTreeDirs = ['bin', 'obj', 'dist', '.topiaforge'];
  static const _loaderOwnedSdkAssemblyNames = {
    'topiaforge.mods.abstractions',
    'topiaforge.mods.analyzers',
    'topiaforge.mods.chronos',
    'topiaforge.mods.interop.unity',
    'topiaforge.mods.multiplayer',
    'topiaforge.mods.prompts',
    'topiaforge.mods.robotkit',
    'topiaforge.mods.testing',
    'topiaforge.mods.ugc',
    'topiaforge.mods.unityui',
    'topiaforge.mods.worlds',
  };
  static const _rootNoticeNames = {
    'license',
    'license.txt',
    'license.md',
    'copying',
    'notice',
    'notice.txt',
    'notice.md',
    'third_party_notices.md',
  };
  static final _reproducibleZipTimestamp = DateTime(1980, 1, 1);

  /// Packs a bare mod directory (a `topiaforge.mod.json` with no
  /// `topiaforge.project.json`), e.g. the first-party mods under `mods/`.
  Future<String> packModDirectory(
    String projectDir, {
    String outputDir = '',
    String configuration = 'Release',
  }) => _packModProject(
    Directory(projectDir).absolute,
    outputDir: outputDir,
    configuration: configuration,
  );

  Future<String> _packModProject(
    Directory root, {
    String outputDir = '',
    String configuration = 'Release',
  }) async {
    final manifestFile = File(p.join(root.path, 'topiaforge.mod.json'));
    if (!manifestFile.existsSync()) {
      throw StateError('topiaforge.mod.json was not found in ${root.path}');
    }
    final manifest = _decodeDeveloperManifest(
      _readDeveloperFileBoundedSync(
        manifestFile,
        maxBytes: _maxDeveloperManifestBytes,
        label: 'topiaforge.mod.json',
      ),
    );
    final manifestContract = ModManifest.fromJson(manifest);
    final blockingManifestIssues = [
      ...manifestContract.validate(),
      ...manifestFeatures.validate(manifestContract),
    ].where((issue) => issue.isBlocking).toList();
    if (blockingManifestIssues.isNotEmpty) {
      throw StateError(
        'topiaforge.mod.json is invalid: '
        '${blockingManifestIssues.map((issue) => issue.message).join(' ')}',
      );
    }

    final uiThemes = await _prepareUiThemes(manifestContract, source: root);
    final archive = Archive();
    final declaredSynchronizedFiles =
        manifestContract.multiplayer?.synchronizedFiles ?? const <String>[];
    final synchronizesContractLock =
        manifestContract.multiplayer?.mode == ModMultiplayerMode.session;
    final synchronizedFiles = <String>[...declaredSynchronizedFiles];
    if (synchronizesContractLock) {
      final declaredLockIndex = synchronizedFiles.indexWhere(
        (path) =>
            path.toLowerCase() == _multiplayerContractLockName.toLowerCase(),
      );
      if (declaredLockIndex >= 0) {
        synchronizedFiles[declaredLockIndex] = _multiplayerContractLockName;
      } else {
        if (synchronizedFiles.length >= 256) {
          throw StateError(
            'Session mods may declare at most 255 synchronized files because '
            '$_multiplayerContractLockName is synchronized automatically.',
          );
        }
        synchronizedFiles.add(_multiplayerContractLockName);
      }
    }
    final hashedFileSet = <String>{
      ...synchronizedFiles,
      for (final world
          in manifestContract.contributions?.worlds ??
              const <ModWorldDeclaration>[])
        if (world.content?.kind == ModWorldContent.mapKind &&
            world.content!.file.isNotEmpty)
          world.content!.file,
    };
    final added = <String>{};
    final exactAdded = <String>{};
    final packedFileHashes = <String, String>{};
    File? stagedIconSource;
    var expandedBytes = 0;
    void addBytes(String archivePath, List<int> bytes) {
      final name = _portableDeveloperArchivePath(
        p.posix.joinAll(p.split(archivePath)),
        label: 'TopiaForge package',
      );
      if (_skipUndeclaredPlaceholder(manifest, name)) {
        return;
      }
      if (!added.add(portableArchiveCollisionKey(name))) {
        throw StateError('TopiaForge package contains duplicate path: $name');
      }
      exactAdded.add(name);
      if (added.length > _maxDeveloperArchiveEntries) {
        throw StateError('TopiaForge package exceeds the 8192-entry limit.');
      }
      final length = bytes.length;
      if (length > _maxDeveloperArchiveEntryBytes) {
        throw StateError('$name exceeds the 1 GB expanded-file limit.');
      }
      if (expandedBytes > _maxDeveloperArchiveExpandedBytes - length) {
        throw StateError(
          'TopiaForge package exceeds the 2 GB expanded-size limit.',
        );
      }
      expandedBytes += length;
      if (hashedFileSet.contains(name)) {
        packedFileHashes[name] = sha256.convert(bytes).toString();
      }
      archive.addFile(ArchiveFile.bytes(name, bytes));
    }

    void addFile(
      String archivePath,
      File source, {
      bool requiredSource = false,
    }) {
      final name = _portableDeveloperArchivePath(
        p.posix.joinAll(p.split(archivePath)),
        label: 'TopiaForge package',
      );
      if (_skipUndeclaredPlaceholder(manifest, name)) return;
      if (_isManifestIconVariant(manifest, name)) {
        if (requiredSource) {
          throw StateError(
            'icon ${_manifestIconPath(manifest)} conflicts with required build output entry $name.',
          );
        }
        return;
      }
      if (name == _manifestIconPath(manifest) && exactAdded.contains(name)) {
        _requireSameIconSource(
          manifest,
          name,
          stagedIconSource,
          source,
          requiredSource: requiredSource,
        );
        return;
      }
      if (uiThemes?.files.containsKey(name) == true &&
          p.equals(source.absolute.path, p.absolute(root.path, name))) {
        return;
      }
      final bytes = _readDeveloperFileBoundedSync(
        source,
        maxBytes: _maxDeveloperArchiveEntryBytes,
        label: name,
      );
      addBytes(name, bytes);
      if (name == _manifestIconPath(manifest)) stagedIconSource = source;
    }

    if (uiThemes != null) {
      for (final entry in uiThemes.files.entries) {
        addBytes(entry.key, entry.value);
      }
    }

    // First-party mods declare licenseFiles: ["LICENSE"] but carry no LICENSE of their own - the one
    // reviewed copy lives at mods/LICENSE and is injected here so sixteen identical files are not
    // checked in. The id-prefix test is a namespace convention, NOT a provenance check: it grants no
    // trust, and the file injected is always the packed directory's own parent LICENSE, never this
    // repository's, unless the mod genuinely sits under mods/. A mod that ships its own LICENSE keeps
    // it. FirstPartyManifestTests.AssertDeclaredLicenseFilesResolve asserts this actually resolves, so
    // a moved or renamed mods/LICENSE fails the build instead of shipping a dangling licenseFiles entry.
    final sharedLicenseBesideMod = File(p.join(root.parent.path, 'LICENSE'));
    final usesFirstPartyNamespace = manifestContract.id.startsWith(
      'io.github.furroxide.topiaforge.',
    );
    if (usesFirstPartyNamespace &&
        !File(p.join(root.path, 'LICENSE')).existsSync() &&
        sharedLicenseBesideMod.existsSync()) {
      addFile('LICENSE', sharedLicenseBesideMod);
    }

    final csprojCandidates =
        root
            .listSync()
            .whereType<File>()
            .where((file) => file.path.toLowerCase().endsWith('.csproj'))
            .toList()
          ..sort((a, b) => a.path.compareTo(b.path));
    final packsLock = _packsMultiplayerContractLock(root, manifestContract);
    if (packsLock && csprojCandidates.isEmpty) {
      throw StateError(
        'Multiplayer packaging requires one root C# project so TopiaForge can '
        'rebuild and verify generated contract descriptors. Source-less or '
        'precompiled-only multiplayer packages are not supported.',
      );
    }
    if (csprojCandidates.length > 1) {
      throw StateError(
        'Could not choose the entry C# project: found '
        '${csprojCandidates.length} projects in ${root.path}.',
      );
    }
    final csproj = csprojCandidates.firstOrNull;
    final generatedContracts = csproj != null
        ? await _buildAndStage(
            root,
            csproj,
            manifest,
            configuration,
            addFile,
            (path, file) => addFile(path, file, requiredSource: true),
            exactAdded,
            emitContractMetadata: packsLock,
          )
        : const <_GeneratedMultiplayerContract>[];
    if (csproj == null) {
      _stageManifestIcon(manifest, root, addFile);
      _stageProjectTree(root, addFile);
    }

    _validateMultiplayerContractLock(
      root,
      manifestContract,
      generatedContracts,
    );
    if (packsLock && !exactAdded.contains(_multiplayerContractLockName)) {
      addFile(
        _multiplayerContractLockName,
        File(p.join(root.path, _multiplayerContractLockName)),
      );
    }

    // Ship the mod's game-binding manifest (from the centralized repo-root
    // bindings/ dir) inside its package, so a game-compatibility check can
    // travel with the mod.
    final modName = manifestContract.id;
    final bindingFile = File(
      p.join(_repositoryRoot.path, 'bindings', '$modName.gamebindings.json'),
    );
    if (bindingFile.existsSync()) {
      addFile(p.join('bindings', '$modName.gamebindings.json'), bindingFile);
    }

    final generatedHashes = _mapFileHashes(
      root,
      manifestContract,
      packedFileHashes,
      addFile,
    );
    for (final path in synchronizedFiles) {
      final digest = packedFileHashes[path];
      if (digest == null) {
        throw StateError(
          'multiplayer.synchronizedFiles entry was not included in the package: $path',
        );
      }
      generatedHashes[path] = digest;
    }
    final packedManifest = _manifestWithBuildMetadata(
      root,
      manifest,
      generatedHashes: generatedHashes,
      synchronizedFiles: synchronizesContractLock ? synchronizedFiles : null,
      uiCatalogue: uiThemes?.catalogue,
    );
    final packedManifestIssues = packedManifest
        .validate()
        .where((issue) => issue.isBlocking)
        .toList(growable: false);
    if (packedManifestIssues.isNotEmpty) {
      throw StateError(
        'The packed manifest is invalid after deriving package metadata: '
        '${packedManifestIssues.map((issue) => issue.message).join(' ')}',
      );
    }
    addBytes(
      'topiaforge.mod.json',
      utf8.encode('${_prettyJson(packedManifest.toJson())}\n'),
    );

    final output = Directory(
      outputDir.isEmpty ? p.join(root.path, 'dist') : outputDir,
    )..createSync(recursive: true);
    final safeId = _sanitizePackageToken(modName);
    final safeVersion = _sanitizePackageToken(manifestContract.version);
    final packagePath = p.join(
      output.path,
      '$safeId-$safeVersion.topiaforgemod',
    );
    final packageBytes = _encodeReproducibleZip(archive);
    if (packageBytes.length > _maxDeveloperArchiveBytes) {
      throw StateError('TopiaForge package exceeds the 512 MB archive limit.');
    }
    _writeDeveloperBytesAtomic(File(packagePath), packageBytes);
    return packagePath;
  }

  List<int> _encodeReproducibleZip(Archive archive) {
    final ordered = Archive();
    final files = archive.files.toList()
      ..sort((left, right) => left.name.compareTo(right.name));
    for (final file in files) {
      ordered.addFile(file);
    }
    return ZipEncoder().encode(ordered, modified: _reproducibleZipTimestamp);
  }

  Future<List<_GeneratedMultiplayerContract>> _buildAndStage(
    Directory root,
    File csproj,
    Map<String, Object?> manifest,
    String configuration,
    void Function(String archivePath, File source) addFile,
    void Function(String archivePath, File source) addBuiltFile,
    Set<String> staged, {
    required bool emitContractMetadata,
  }) async {
    final build = await _buildTopiaForgeMod(
      root,
      csproj,
      configuration,
      emitContractMetadata: emitContractMetadata,
    );
    final tfmDir = build.outputDirectory;
    // Resolve the icon before generic content reads, including third_party.
    // Later passes keep this one exact entry without opening another source.
    _stageManifestIcon(manifest, root, addFile, buildOutput: tfmDir);

    final builtEntry = _stageBuiltAssemblies(
      tfmDir,
      manifest['entryAssembly'] as String,
      addBuiltFile,
    );

    final rootNotices =
        root
            .listSync(followLinks: false)
            .whereType<File>()
            .where(
              (file) => _rootNoticeNames.contains(
                p.basename(file.path).toLowerCase(),
              ),
            )
            .toList()
          ..sort((left, right) => left.path.compareTo(right.path));
    for (final notice in rootNotices) {
      addFile(p.basename(notice.path), notice);
    }
    // Referenced SDK assemblies can carry redistributable assets internally.
    // Preserve their build-provided license/notice bundle with the standalone
    // mod package instead of relying on a surrounding launcher archive.
    for (final dirName in _buildOutputContentDirs) {
      final contentDir = Directory(p.join(tfmDir.path, dirName));
      if (!contentDir.existsSync()) {
        continue;
      }
      final contentFiles = _collectRegularPackFiles(contentDir);
      for (final file in contentFiles) {
        final path = portableArchivePath(
          p.relative(file.path, from: tfmDir.path),
        );
        if (_isStagedBuiltEntry(staged, builtEntry, path, file)) {
          continue;
        }
        final stage = _isBuiltAssemblyFile(file) ? addBuiltFile : addFile;
        stage(path, file);
      }
    }

    for (final dirName in _contentDirs) {
      final contentDir = Directory(p.join(root.path, dirName));
      if (!contentDir.existsSync()) {
        continue;
      }
      final contentFiles = _collectRegularPackFiles(contentDir);
      for (final file in contentFiles) {
        addFile(p.relative(file.path, from: root.path), file);
      }
    }

    final apiAssemblies = (manifest['apiAssemblies'] as List<Object?>?) ?? [];
    for (final entry in apiAssemblies.whereType<String>()) {
      if (entry.trim().isEmpty) {
        continue;
      }
      final archivePath = _portableDeveloperArchivePath(
        p.posix.joinAll(p.split(entry)),
        label: 'TopiaForge API assembly',
      );
      // Project-referenced contract assemblies are normally copied beside the
      // entry assembly and staged by the build-output DLL pass above.
      if (staged.contains(archivePath)) {
        continue;
      }
      var source = File(p.join(root.path, entry));
      if (!source.existsSync()) {
        source = File(p.join(tfmDir.path, entry));
      }
      if (!source.existsSync()) {
        throw StateError('apiAssemblies entry was not found: $entry');
      }
      addFile(archivePath, source);
    }
    return build.contracts;
  }

  /// Manifest-only mods have no build step: the whole project tree ships,
  /// minus build/output/tool directories.
  void _stageProjectTree(
    Directory root,
    void Function(String archivePath, File source) addFile,
  ) {
    final projectFiles = _collectRegularPackFiles(
      root,
      excludedDirectories: _excludedTreeDirs.toSet(),
    );
    for (final file in projectFiles) {
      final relative = p.relative(file.path, from: root.path);
      final segments = p.split(relative);
      if (segments.any(_excludedTreeDirs.contains) ||
          p.posix.joinAll(segments) == 'topiaforge.mod.json') {
        continue;
      }
      addFile(relative, file);
    }
  }

  String _sanitizePackageToken(String value) =>
      value.replaceAll(RegExp('[^A-Za-z0-9_.-]'), '_');
}

List<File> _collectRegularPackFiles(
  Directory root, {
  Set<String> excludedDirectories = const {},
}) {
  if (FileSystemEntity.typeSync(root.path, followLinks: false) !=
      FileSystemEntityType.directory) {
    throw StateError(
      'Package content root is not a regular directory: ${root.path}',
    );
  }
  final files = <File>[];
  void visit(Directory directory) {
    final entries = directory.listSync(followLinks: false)
      ..sort((left, right) => left.path.compareTo(right.path));
    for (final entity in entries) {
      final type = FileSystemEntity.typeSync(entity.path, followLinks: false);
      if (type == FileSystemEntityType.directory) {
        if (!excludedDirectories.contains(p.basename(entity.path))) {
          visit(Directory(entity.path));
        }
      } else if (type == FileSystemEntityType.file) {
        files.add(File(entity.path));
      } else {
        throw StateError(
          'Package content contains a symlink or special entry: ${entity.path}',
        );
      }
    }
  }

  visit(root);
  files.sort((a, b) => a.path.compareTo(b.path));
  return files;
}
