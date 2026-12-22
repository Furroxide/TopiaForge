part of '../local_launcher_repository.dart';

extension _ManagerStateHelpers on LocalLauncherRepository {
  Future<List<InstalledMod>> _loadInstalledMods(
    GameInstall install, {
    bool reconcileRestartRequirements = true,
  }) async {
    if (reconcileRestartRequirements) {
      await _reconcileRestartRequirements(install);
    }
    final packages = <InstalledMod>[];
    final state = await _readManagerState(install);
    final stateById = _stateByModId(state);
    // The player's view: what joins installed for their own mods stays out.
    final catalog = await _loadInstalledVersionCatalog(
      install,
      stateById: stateById,
      hiding: await _hiddenServerVersions(install, stateById),
    );
    for (final entry in catalog.entries) {
      final versions = entry.value;
      if (versions.isEmpty) {
        continue;
      }
      packages.add(_pickCurrentVersion(versions, stateById[entry.key]));
    }

    packages.sort((left, right) {
      final name = left.name.toLowerCase().compareTo(right.name.toLowerCase());
      if (name != 0) return name;
      final id = left.id.toLowerCase().compareTo(right.id.toLowerCase());
      if (id != 0) return id;
      final version = _compareVersionText(left.version, right.version);
      return version != 0
          ? version
          : left.packagePath.compareTo(right.packagePath);
    });
    return packages;
  }

  /// Drops restart requirements that nothing is waiting on.
  ///
  /// `restartRequired` means "a running loader holds older state than disk".
  /// With no process alive that is vacuous: the next launch reads this state
  /// anyway, so the change is already applied and the launcher must stop
  /// claiming a restart is owed.
  ///
  /// Mirrors ManagerState.ClearAppliedRestartRequirements on the runtime side,
  /// including its exclusion of uninstall-pending mods. Those genuinely do
  /// defer file removal to the next game start, and carry their own pill.
  Future<void> _reconcileRestartRequirements(GameInstall install) async {
    final state = await _readManagerState(install);
    final stale = (state['mods'] as List)
        .whereType<Map>()
        .where(
          (item) =>
              item['restartRequired'] == true &&
              item['uninstallPending'] != true,
        )
        .toList();
    if (stale.isEmpty) {
      // Nothing is staged, so the common path never pays for a process probe.
      return;
    }
    bool running;
    try {
      running = await _gameRunningProbe(install);
    } on Object {
      // The probe contract is fail-closed; enforce it here too, so a
      // faulty probe degrades to keeping the warning rather than
      // breaking the whole mod load.
      running = true;
    }
    if (running) {
      return;
    }
    for (final item in stale) {
      item['restartRequired'] = false;
    }
    await _saveManagerState(install, state);
    await _appendLauncherLogBestEffort(
      'Cleared ${stale.length} pending restart requirement(s); no running '
      'Robotopia process found.',
    );
  }

  /// Every installed version of every mod, by lowercase id, less what
  /// [hiding] hides, each read with what [hiding] says starts disabled.
  Future<Map<String, List<InstalledMod>>> _loadInstalledVersionCatalog(
    GameInstall install, {
    Map<String, Map<dynamic, dynamic>>? stateById,
    _HiddenServerVersions? hiding,
  }) async {
    final records =
        stateById ?? _stateByModId(await _readManagerState(install));
    final effectiveState = hiding?.records(records) ?? records;
    final catalog = <String, List<InstalledMod>>{};
    final root = _packagesRoot(install);
    if (!root.existsSync()) {
      return catalog;
    }

    for (final idDir
        in root.listSync(followLinks: false).whereType<Directory>()) {
      final key = p.basename(idDir.path).toLowerCase();
      final versions = catalog.putIfAbsent(key, () => <InstalledMod>[]);
      for (final versionDir
          in idDir.listSync(followLinks: false).whereType<Directory>()) {
        if (await hiding?.hides(idDir, versionDir) ?? false) continue;
        versions.add(
          await _readInstalledVersion(
            install,
            idDir,
            versionDir,
            effectiveState,
          ),
        );
      }
      versions.sort((left, right) {
        final leftVersion = SemanticVersion.tryParse(left.version);
        final rightVersion = SemanticVersion.tryParse(right.version);
        if (leftVersion == null || rightVersion == null) {
          return left.version.compareTo(right.version);
        }
        return leftVersion.compareTo(rightVersion);
      });
    }
    return catalog;
  }

  Map<String, Map<dynamic, dynamic>> _stateByModId(Map<String, Object?> state) {
    final result = <String, Map<dynamic, dynamic>>{};
    for (final item in (state['mods'] as List).whereType<Map>()) {
      final id = item['id'];
      if (id is String && ModManifest.isValidId(id)) {
        // Scanning remains usable when state is malformed; launch preflight
        // retains and reports the original fields before using this view.
        result[id.toLowerCase()] = {
          ...item,
          for (final key in [
            'enabled',
            'versionPinned',
            'uninstallPending',
            'restartRequired',
          ])
            if (item.containsKey(key) && item[key] is! bool) key: false,
          for (final key in [
            'version',
            'name',
            'installedAtUtc',
            'updatedAtUtc',
          ])
            if (item.containsKey(key) && item[key] is! String) key: '',
        };
      }
    }
    return result;
  }

  Future<InstalledMod> _readInstalledVersion(
    GameInstall install,
    Directory idDir,
    Directory versionDir,
    Map<String, Map<dynamic, dynamic>> stateById,
  ) async {
    final manifestFile = File(p.join(versionDir.path, 'topiaforge.mod.json'));
    if (!manifestFile.existsSync()) {
      return InstalledMod(
        id: p.basename(idDir.path),
        name: p.basename(idDir.path),
        version: p.basename(versionDir.path),
        enabled:
            stateById[p.basename(idDir.path).toLowerCase()]?['enabled'] !=
            false,
        restartRequired: false,
        uninstallPending: false,
        packagePath: versionDir.path,
        errors: const ['Missing topiaforge.mod.json.'],
        repairable: true,
      );
    }

    try {
      final manifest = ModManifest.fromJson(
        jsonDecode(
              utf8.decode(
                await _readLauncherFileBounded(
                  manifestFile,
                  _maxLauncherManifestBytes,
                ),
              ),
            )
            as Map<String, Object?>,
      );
      final stateItem = stateById[manifest.id.toLowerCase()];
      final structuralErrors = <String>[
        ...manifest
            .validate()
            .where((issue) => issue.isBlocking)
            .map((issue) => issue.message),
        if (p.basename(idDir.path) != manifest.id)
          'Package directory id does not match manifest id ${manifest.id}.',
        if (p.basename(versionDir.path) != manifest.version)
          'Package directory version does not match manifest version '
              '${manifest.version}.',
      ];
      final compatibilityErrors = _dependencyPlanner
          .runtimeCompatibilityIssues(
            manifest,
            gameVersion: install.gameVersion,
            requireKnownGameVersion: true,
            loaderVersion: _loaderVersion,
            sdkVersion: _sdkVersion,
            platform: _gamePlatform(install),
            architecture: _gameArchitecture(install),
            contentTargets: _gameContentTargets(install),
          )
          .map((issue) => issue.message)
          .toList(growable: false);
      final errors = <String>[...structuralErrors, ...compatibilityErrors];
      final packageValidation = errors.isEmpty
          ? await _validateInstalledPackage(versionDir, manifest)
          : const _InstalledPackageValidation(
              errors: [],
              sourceSha256: '',
              trust: '',
            );
      errors.addAll(packageValidation.errors);
      return InstalledMod(
        id: manifest.id,
        name: manifest.name,
        version: manifest.version,
        enabled:
            (stateItem?['enabled'] as bool?) ?? _isEnabledByDefault(manifest),
        restartRequired: (stateItem?['restartRequired'] as bool?) ?? false,
        uninstallPending: (stateItem?['uninstallPending'] as bool?) ?? false,
        installedAtUtc: (stateItem?['installedAtUtc'] as String?) ?? '',
        updatedAtUtc: (stateItem?['updatedAtUtc'] as String?) ?? '',
        packagePath: versionDir.path,
        manifest: manifest,
        errors: errors,
        versionPinned: (stateItem?['versionPinned'] as bool?) ?? false,
        requestedVersion: (stateItem?['version'] as String?) ?? '',
        sourceSha256: packageValidation.sourceSha256,
        trust: packageValidation.trust,
        repairable:
            structuralErrors.isNotEmpty || packageValidation.errors.isNotEmpty,
      );
    } on Object catch (error) {
      return InstalledMod(
        id: p.basename(idDir.path),
        name: p.basename(idDir.path),
        version: p.basename(versionDir.path),
        enabled:
            stateById[p.basename(idDir.path).toLowerCase()]?['enabled'] !=
            false,
        restartRequired: false,
        uninstallPending: false,
        packagePath: versionDir.path,
        errors: ['Failed to read manifest: $error'],
        repairable: true,
      );
    }
  }

  InstalledMod _pickCurrentVersion(
    List<InstalledMod> versions,
    Map<dynamic, dynamic>? stateItem,
  ) {
    final requestedVersion = (stateItem?['version'] as String?) ?? '';
    final pinned = (stateItem?['versionPinned'] as bool?) ?? false;
    InstalledMod selected;
    String selectionReason;
    if (pinned) {
      final pinnedSelection = versions
          .where((candidate) => candidate.version == requestedVersion)
          .firstOrNull;
      if (pinnedSelection == null) {
        final first = versions.first;
        selected = InstalledMod(
          id: (stateItem?['id'] as String?) ?? first.id,
          name: (stateItem?['name'] as String?) ?? first.name,
          version: requestedVersion,
          enabled:
              (stateItem?['enabled'] as bool?) ??
              (first.manifest == null
                  ? true
                  : _isEnabledByDefault(first.manifest!)),
          restartRequired: (stateItem?['restartRequired'] as bool?) ?? false,
          uninstallPending: (stateItem?['uninstallPending'] as bool?) ?? false,
          packagePath: p.join(p.dirname(first.packagePath), requestedVersion),
          installedAtUtc: (stateItem?['installedAtUtc'] as String?) ?? '',
          updatedAtUtc: (stateItem?['updatedAtUtc'] as String?) ?? '',
          errors: [
            "Pinned version '$requestedVersion' is not installed; refusing to fall back. Repair or change the profile pin.",
          ],
          versionPinned: true,
          requestedVersion: requestedVersion,
          repairable: true,
        );
      } else {
        selected = pinnedSelection;
      }
      selectionReason = "exact profile pin '$requestedVersion'";
    } else {
      final valid = versions.where((candidate) => candidate.isValid).toList()
        ..sort(_compareInstalledVersionsDescending);
      if (valid.isNotEmpty) {
        selected = valid.first;
        selectionReason = requestedVersion.isEmpty
            ? "highest compatible version '${selected.version}' selected for an unpinned profile"
            : requestedVersion == selected.version
            ? "highest compatible unpinned version '${selected.version}' retained"
            : "recovered unpinned selection from '$requestedVersion' to highest compatible version '${selected.version}'";
      } else {
        final deterministic = [...versions]
          ..sort(_compareInstalledVersionsDescending);
        selected = deterministic.first;
        selectionReason =
            "no compatible installed version is available; '${selected.version}' is shown for repair and launch remains blocked";
      }
    }

    final statuses = <InstalledModVersionStatus>[
      for (final version in versions)
        InstalledModVersionStatus(
          version: version.version,
          packagePath: version.packagePath,
          errors: version.errors,
          selected: version.packagePath == selected.packagePath,
          sourceSha256: version.sourceSha256,
          trust: version.trust,
          repairable: version.repairable,
        ),
    ];
    if (!statuses.any((status) => status.selected)) {
      statuses.add(
        InstalledModVersionStatus(
          version: selected.version,
          packagePath: selected.packagePath,
          errors: selected.errors,
          selected: true,
          repairable: selected.repairable,
        ),
      );
    }
    statuses.sort((left, right) {
      final comparison = _compareVersionText(left.version, right.version);
      return comparison != 0
          ? comparison
          : left.packagePath.compareTo(right.packagePath);
    });
    return InstalledMod(
      id: selected.id,
      name: selected.name,
      version: selected.version,
      enabled: selected.enabled,
      restartRequired: selected.restartRequired,
      uninstallPending: selected.uninstallPending,
      packagePath: selected.packagePath,
      contentRevision: _packageContentRevision(selected.packagePath),
      manifest: selected.manifest,
      installedAtUtc: selected.installedAtUtc,
      updatedAtUtc: selected.updatedAtUtc,
      errors: selected.errors,
      versionPinned: pinned,
      requestedVersion: requestedVersion,
      selectionReason: selectionReason,
      installedVersions: statuses,
      sourceSha256: selected.sourceSha256,
      trust: selected.trust,
      repairable: selected.repairable,
    );
  }

  Future<Map<String, Object?>> _readManagerState(
    GameInstall install, {
    bool allowMalformedRecords = false,
  }) async {
    final file = _managerStateFile(install);
    // The game cannot see the backups the launcher's own saves leave.
    await recoverAtomicBackupIfMissing(file, label: 'Manager state');
    final type = FileSystemEntity.typeSync(file.path, followLinks: false);
    if (type == FileSystemEntityType.notFound) {
      if (File('${file.path}.bak').existsSync()) {
        throw const _ManagerStateContentException(
          'Manager state is missing but a backup exists. Restore it explicitly before saving.',
        );
      }
      return {'mods': <Object?>[]};
    }
    if (type != FileSystemEntityType.file) {
      throw FileSystemException(
        'Manager state must be an ordinary file.',
        file.path,
      );
    }

    if (file.lengthSync() > _maxManagerStateBytes) {
      throw const _ManagerStateContentException(
        'Manager state exceeds the runtime 4 MiB byte limit. Repair the original file before ordinary launch.',
      );
    }

    final Object? decoded;
    try {
      final text = utf8.decode(
        await _readLauncherFileBounded(file, _maxManagerStateBytes),
      );
      decoded = decodeJsonPreservingValues(
        text,
        label: 'Manager state at ${file.path}',
      );
    } on FormatException catch (error) {
      throw _ManagerStateContentException(
        'Manager state at ${file.path} cannot be read without losing original content. Repair the original file. $error',
      );
    }
    final state = _validateManagerStateEnvelope(decoded);
    if (!allowMalformedRecords) {
      final issues = _managerStateRecordIssues(state).toList();
      if (issues.isNotEmpty) {
        throw _ManagerStateContentException(
          issues.map((issue) => issue.$2).join(' '),
        );
      }
    }
    return state;
  }

  Future<void> _saveManagerState(
    GameInstall install,
    Map<String, Object?> state,
  ) async {
    final file = _managerStateFile(install);
    await _writeJsonFileAtomic(file, state);
  }

  void _upsertState(
    Map<String, Object?> state,
    ModManifest manifest, {
    required bool enabled,
    required bool restartRequired,
    bool preserveExistingEnabled = false,
  }) {
    final mods = (state['mods'] as List).whereType<Map>().toList();
    Map<dynamic, dynamic>? item;
    for (final candidate in mods) {
      if ((candidate['id'] as String?)?.toLowerCase() ==
          manifest.id.toLowerCase()) {
        item = candidate;
        break;
      }
    }

    final now = DateTime.now().toUtc().toIso8601String();
    final isNew = item == null;
    if (item == null) {
      item = {'id': manifest.id, 'installedAtUtc': now};
      mods.add(item);
    }

    final existingEnabled = item['enabled'] as bool?;
    item['name'] = manifest.name;
    item['version'] = manifest.version;
    item['enabled'] = preserveExistingEnabled
        ? existingEnabled ??
              (isNew && !_isEnabledByDefault(manifest) ? false : enabled)
        : enabled;
    item['restartRequired'] = restartRequired;
    item['uninstallPending'] = false;
    item['updatedAtUtc'] = now;
    state['mods'] = mods;
  }
}

bool _isEnabledByDefault(ModManifest manifest) =>
    manifest.category.toLowerCase() != 'devtool';

const _maxLauncherManifestBytes = 1024 * 1024;

const _maxManagerStateBytes = 4 * 1024 * 1024;

int _compareInstalledVersionsDescending(InstalledMod left, InstalledMod right) {
  final version = _compareVersionText(right.version, left.version);
  return version != 0 ? version : left.packagePath.compareTo(right.packagePath);
}

int _compareVersionText(String left, String right) {
  final leftVersion = SemanticVersion.tryParse(left);
  final rightVersion = SemanticVersion.tryParse(right);
  if (leftVersion == null || rightVersion == null) {
    return left.compareTo(right);
  }
  return leftVersion.compareTo(rightVersion);
}

final class _ManagerStateContentException extends FormatException {
  const _ManagerStateContentException(super.message);
}
