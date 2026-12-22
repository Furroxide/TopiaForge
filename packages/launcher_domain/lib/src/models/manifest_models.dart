part of '../models.dart';

class ModManifest {
  const ModManifest({
    required this.schemaVersion,
    required this.id,
    required this.name,
    required this.version,
    this.schemaUrl = '',
    this.author = const ModAuthor(),
    this.authorIsObject = true,
    this.description = '',
    this.entryAssembly = '',
    this.entryType = '',
    this.dependencies = const [],
    this.optionalDependencies = const [],
    this.conflicts = const [],
    this.loadAfter = const [],
    this.loadBefore = const [],
    this.gameVersionRange = const VersionRange.any(),
    this.loaderVersionRange = const VersionRange.any(),
    this.sdkVersionRange = const VersionRange.any(),
    this.gameVersionRangeIsPresent = true,
    this.loaderVersionRangeIsPresent = true,
    this.sdkVersionRangeIsPresent = true,
    this.category = '',
    this.tags = const [],
    this.icon = '',
    this.screenshots = const [],
    this.homepage = '',
    this.source = '',
    this.license = '',
    this.licenseFiles = const [],
    this.hashes = const {},
    this.capabilities = const [],
    this.platforms = const [],
    this.architectures = const [],
    this.contentTargets = const [],
    this.builtWith,
    this.contributions,
    this.apiAssemblies = const [],
    this.multiplayer,
    this.nativeModes = '',
    this.ui,
    bool? multiplayerIsPresent,
    bool? nativeModesIsPresent,
    this.extraFields = const {},
    List<String> structuralIssues = const [],
  }) : multiplayerIsPresent = multiplayerIsPresent ?? multiplayer != null,
       nativeModesIsPresent = nativeModesIsPresent ?? nativeModes != '',
       _structuralIssues = structuralIssues;

  /// Canonical URL for the manifest JSON schema, used by editors for
  /// autocomplete and validation of `topiaforge.mod.json`.
  static const canonicalSchemaUrl =
      'https://raw.githubusercontent.com/furroxide/TopiaForge/main/schemas/topiaforge.mod.schema.json';
  static const manifestV5SchemaVersion = 5;

  /// The schema that declares `contributions`: worlds, gamemodes and launch
  /// targets as separate things, each with an implementation owner, rather than
  /// V5's display-only `worldGamemodes` list.
  static const manifestV6SchemaVersion = 6;
  static const currentSchemaVersion = manifestV6SchemaVersion;

  /// Whether a version has a reader at all. Every version gate routes through
  /// here, so admitting a new schema cannot leave one of them behind still
  /// testing for a single version. A gate that silently stops applying is worse
  /// than one that rejects.
  static bool isSupportedSchemaVersion(int schemaVersion) =>
      schemaVersion == manifestV6SchemaVersion;

  static bool isValidId(String id) {
    if (!_modIdPattern.hasMatch(id)) {
      return false;
    }
    final normalized = id.toLowerCase();
    return !_retiredEcosystemIdPrefixes.any(normalized.startsWith);
  }

  final int schemaVersion;
  final String schemaUrl;
  final String id;
  final String name;
  final String version;
  final ModAuthor author;
  final bool authorIsObject;
  final String description;
  final String entryAssembly;
  final String entryType;
  final List<ModDependency> dependencies;
  final List<ModDependency> optionalDependencies;
  final List<ModConflict> conflicts;
  final List<String> loadAfter;
  final List<String> loadBefore;
  final VersionRange gameVersionRange;
  final VersionRange loaderVersionRange;
  final VersionRange sdkVersionRange;
  final bool gameVersionRangeIsPresent;
  final bool loaderVersionRangeIsPresent;
  final bool sdkVersionRangeIsPresent;
  final String category;
  final List<String> tags;
  final String icon;
  final List<String> screenshots;
  final String homepage;
  final String source;
  final String license;
  final List<String> licenseFiles;
  final Map<String, String> hashes;
  final List<String> capabilities;
  final List<String> platforms;
  final List<String> architectures;
  final List<String> contentTargets;
  final ModBuildMetadata? builtWith;

  /// The worlds, gamemodes and launch targets this package declares.
  final ModContributions? contributions;
  final List<String> apiAssemblies;

  /// Optional multiplayer admission metadata. Its absence means the mod is
  /// shared implicitly: every peer must enable the identical package.
  final ModMultiplayerMetadata? multiplayer;

  /// The declared `nativeModes` value, or empty when the manifest declares
  /// none and TopiaForge infers the effect instead; see [NativeModesEffect].
  final String nativeModes;

  /// Whether the manifest has a `nativeModes` key at all. An empty or
  /// non-string value is still a declaration, so it is never inferred past.
  final bool nativeModesIsPresent;

  /// The declared effect on Robotopia's own modes, or null when the manifest
  /// declares none. An unknown value is also null; validation reports it.
  NativeModesEffect? get declaredNativeModes =>
      NativeModesEffect.tryParse(nativeModes);

  /// Package-local theme declarations, when present.
  final ModUiCatalogue? ui;

  /// Distinguishes a missing value from a malformed non-object value so the
  /// validator can report the correct version-specific contract error.
  final bool multiplayerIsPresent;

  /// Whether the manifest has no multiplayer block and is therefore shared
  /// implicitly as the identical package on every peer.
  bool get isImplicitlyShared =>
      isSupportedSchemaVersion(schemaVersion) && !multiplayerIsPresent;

  /// Whether the manifest explicitly refuses every multiplayer session.
  bool get isStandaloneOnly =>
      effectiveMultiplayerMode == ModMultiplayerEffectiveMode.standalone;

  /// How this mod takes part in multiplayer sessions, or null when the schema
  /// is unsupported or the declared block or mode is invalid.
  ModMultiplayerEffectiveMode? get effectiveMultiplayerMode {
    if (!isSupportedSchemaVersion(schemaVersion)) return null;
    if (!multiplayerIsPresent) {
      return ModMultiplayerEffectiveMode.implicitShared;
    }
    return switch (multiplayer?.mode) {
      ModMultiplayerMode.session => ModMultiplayerEffectiveMode.session,
      ModMultiplayerMode.clientLocal => ModMultiplayerEffectiveMode.clientLocal,
      ModMultiplayerMode.serverOnly => ModMultiplayerEffectiveMode.serverOnly,
      ModMultiplayerMode.standalone => ModMultiplayerEffectiveMode.standalone,
      null => null,
    };
  }

  /// Namespaced `x-*` extension fields survive a read/edit/write cycle.
  /// Retired aliases and invalid unknown fields remain visible so validation
  /// can reject them explicitly.
  final Map<String, Object?> extraFields;
  final List<String> _structuralIssues;

  List<ModDependency> get allDependencies => [
    ...dependencies,
    ...optionalDependencies,
  ];

  /// Decodes a V6 manifest after rejecting retired schema versions before any
  /// version-specific fields are interpreted.
  factory ModManifest.fromJson(Map<String, Object?> json) {
    switch (_dispatchManifestSchema(json)) {
      case _ManifestSchemaContract.v6:
        return _readV6Manifest(json);
    }
  }

  Map<String, Object?> toJson() => {
    ...extraFields,
    if (schemaUrl.isNotEmpty) r'$schema': schemaUrl,
    'schemaVersion': schemaVersion,
    'name': id,
    'displayName': name,
    'version': version,
    if (!author.isEmpty) 'author': author.toJson(),
    if (description.isNotEmpty) 'description': description,
    if (entryAssembly.isNotEmpty) 'entryAssembly': entryAssembly,
    if (entryType.isNotEmpty) 'entryType': entryType,
    if (dependencies.isNotEmpty)
      'dependencies': {
        for (final item in dependencies) item.id: item.versionRange.toString(),
      },
    if (optionalDependencies.isNotEmpty)
      'optionalDependencies': {
        for (final item in optionalDependencies)
          item.id: item.versionRange.toString(),
      },
    if (conflicts.isNotEmpty)
      'conflicts': conflicts.map((item) => item.toJson()).toList(),
    if (loadAfter.isNotEmpty) 'loadAfter': loadAfter,
    if (loadBefore.isNotEmpty) 'loadBefore': loadBefore,
    'supportedGameVersionRange': gameVersionRange.toString(),
    'supportedLoaderVersionRange': loaderVersionRange.toString(),
    'supportedSdkVersionRange': sdkVersionRange.toString(),
    if (category.isNotEmpty) 'category': category,
    if (tags.isNotEmpty) 'tags': tags,
    if (icon.isNotEmpty) 'icon': icon,
    if (screenshots.isNotEmpty) 'screenshots': screenshots,
    if (homepage.isNotEmpty) 'homepage': homepage,
    if (source.isNotEmpty) 'source': source,
    if (license.isNotEmpty) 'license': license,
    if (licenseFiles.isNotEmpty) 'licenseFiles': licenseFiles,
    if (hashes.isNotEmpty) 'hashes': hashes,
    if (capabilities.isNotEmpty) 'capabilities': capabilities,
    if (platforms.isNotEmpty) 'platforms': platforms,
    if (architectures.isNotEmpty) 'architectures': architectures,
    if (contentTargets.isNotEmpty) 'contentTargets': contentTargets,
    if (builtWith != null) 'builtWith': builtWith!.toJson(),
    if (contributions != null && !contributions!.isEmpty)
      'contributions': contributions!.toJson(),
    if (apiAssemblies.isNotEmpty) 'apiAssemblies': apiAssemblies,
    if (multiplayerIsPresent && multiplayer != null)
      'multiplayer': multiplayer!.toJson(),
    if (nativeModesIsPresent) 'nativeModes': nativeModes,
    if (ui != null) 'ui': ui!.toJson(),
  };

  List<LauncherIssue> validate() {
    if (schemaVersion == 4 || schemaVersion == 5) {
      return [
        LauncherIssue(
          severity: IssueSeverity.error,
          message:
              'schemaVersion $schemaVersion was retired before TopiaForge 1.0; run `topiaforge migrate-manifest` to migrate to schemaVersion 6.',
        ),
      ];
    }
    if (!isSupportedSchemaVersion(schemaVersion)) {
      return const [
        LauncherIssue(
          severity: IssueSeverity.error,
          message: 'schemaVersion must be 6.',
        ),
      ];
    }

    final issues = <LauncherIssue>[];
    _validateRequiredFields(issues);
    _validateDependencies(issues);
    _validateConflicts(issues);
    _validateOrderHints(issues);
    _validateApiAssemblies(issues);
    _validateManifestContributions(this, issues);
    _validateUnsupportedAliases(issues);
    _validateUnknownFields(issues);
    for (final message in _structuralIssues) {
      issues.add(
        LauncherIssue(
          severity: IssueSeverity.error,
          subjectId: id,
          message: message,
        ),
      );
    }
    _validateManifestConstraints(this, issues);
    _validateManifestMultiplayer(this, issues);
    _validateLicense(issues);
    _validateManifestLicenseFiles(this, issues);
    _validateScaffoldPlaceholders(this, issues);
    return issues;
  }

  void _validateRequiredFields(List<LauncherIssue> issues) {
    if (!ModManifest.isValidId(id)) {
      issues.add(
        const LauncherIssue(
          severity: IssueSeverity.error,
          message:
              'name must be 2-64 characters and use letters, numbers, underscore, dot, or dash.',
        ),
      );
    }
    if (name.trim().isEmpty) {
      issues.add(
        const LauncherIssue(
          severity: IssueSeverity.error,
          message: 'displayName is required.',
        ),
      );
    }
    if (!authorIsObject) {
      issues.add(
        const LauncherIssue(
          severity: IssueSeverity.error,
          message: 'author must be an object with a name field.',
        ),
      );
    }
    if (author.name.trim().isEmpty) {
      issues.add(
        const LauncherIssue(
          severity: IssueSeverity.error,
          message: 'author.name is required.',
        ),
      );
    }
    if (SemanticVersion.tryParse(version) == null) {
      issues.add(
        const LauncherIssue(
          severity: IssueSeverity.error,
          message: 'version must be a valid SemVer 2.0.0 string.',
        ),
      );
    }
    if (entryAssembly.trim().isEmpty) {
      issues.add(
        const LauncherIssue(
          severity: IssueSeverity.error,
          message: 'entryAssembly is required for C# mods.',
        ),
      );
    } else if (_portableManifestPathCollisionKey(entryAssembly) == null ||
        !entryAssembly.toLowerCase().endsWith('.dll')) {
      issues.add(
        const LauncherIssue(
          severity: IssueSeverity.error,
          message:
              'entryAssembly must be a relative file path in the package and name a safe portable .dll.',
        ),
      );
    }
    if (entryType.trim().isEmpty) {
      issues.add(
        const LauncherIssue(
          severity: IssueSeverity.error,
          message: 'entryType is required for C# mods.',
        ),
      );
    }
    for (final requirement in <(bool, String)>[
      (gameVersionRangeIsPresent, 'supportedGameVersionRange'),
      (loaderVersionRangeIsPresent, 'supportedLoaderVersionRange'),
      (sdkVersionRangeIsPresent, 'supportedSdkVersionRange'),
    ]) {
      if (!requirement.$1) {
        issues.add(
          LauncherIssue(
            severity: IssueSeverity.error,
            message: '${requirement.$2} is required for publishable manifests.',
          ),
        );
      }
    }
  }

  void _validateDependencies(List<LauncherIssue> issues) {
    final seenDependencies = <String>{};
    for (final dependency in allDependencies) {
      if (!ModManifest.isValidId(dependency.id)) {
        issues.add(
          LauncherIssue(
            severity: IssueSeverity.error,
            subjectId: dependency.id,
            message:
                'dependencies id ${dependency.id} must use the safe mod id format.',
          ),
        );
      } else if (!seenDependencies.add(dependency.id.toLowerCase())) {
        issues.add(
          LauncherIssue(
            severity: IssueSeverity.error,
            subjectId: dependency.id,
            message: 'dependencies contains duplicate id ${dependency.id}.',
          ),
        );
      }
    }
  }

  void _validateConflicts(List<LauncherIssue> issues) {
    for (final conflict in conflicts) {
      if (!ModManifest.isValidId(conflict.id)) {
        issues.add(
          LauncherIssue(
            severity: IssueSeverity.error,
            subjectId: conflict.id,
            message:
                'conflicts id ${conflict.id} must use the safe mod id format.',
          ),
        );
      }
    }
  }

  void _validateOrderHints(List<LauncherIssue> issues) {
    for (final hint in <(String, List<String>)>[
      ('loadAfter', loadAfter),
      ('loadBefore', loadBefore),
    ]) {
      for (final dependencyId in hint.$2) {
        if (!ModManifest.isValidId(dependencyId)) {
          issues.add(
            LauncherIssue(
              severity: IssueSeverity.error,
              subjectId: dependencyId,
              message:
                  '${hint.$1} id $dependencyId must use the safe mod id format.',
            ),
          );
        }
      }
    }
  }

  void _validateApiAssemblies(List<LauncherIssue> issues) {
    final seen = <String>{};
    for (final assembly in apiAssemblies) {
      if (_portableManifestPathCollisionKey(assembly) == null ||
          !assembly.toLowerCase().endsWith('.dll')) {
        issues.add(
          const LauncherIssue(
            severity: IssueSeverity.error,
            message: 'apiAssemblies entries must be safe portable .dll paths.',
          ),
        );
      } else if (!seen.add(assembly.toLowerCase())) {
        issues.add(
          LauncherIssue(
            severity: IssueSeverity.error,
            message: 'apiAssemblies contains duplicate path $assembly.',
          ),
        );
      }
    }
  }

  void _validateUnsupportedAliases(List<LauncherIssue> issues) {
    for (final field in _unsupportedManifestFields) {
      if (extraFields.containsKey(field)) {
        issues.add(
          LauncherIssue(
            severity: IssueSeverity.error,
            subjectId: id,
            message:
                '$field is not supported by the TopiaForge manifest contract.',
          ),
        );
      }
    }
  }

  void _validateLicense(List<LauncherIssue> issues) {
    if (license.trim().isEmpty) {
      return;
    }
    final spdxLike = RegExp(
      r'^[A-Za-z0-9][A-Za-z0-9-.+]*(\s+(AND|OR|WITH)\s+[A-Za-z0-9][A-Za-z0-9-.+]*)*$',
    );
    if (!spdxLike.hasMatch(license.trim())) {
      issues.add(
        LauncherIssue(
          severity: IssueSeverity.warning,
          subjectId: id,
          message: 'license should use an SPDX-style identifier when possible.',
        ),
      );
    }
  }

  void _validateUnknownFields(List<LauncherIssue> issues) {
    for (final field in extraFields.keys) {
      if (!_unsupportedManifestFields.contains(field) &&
          !RegExp(r'^x-[A-Za-z0-9_.-]{1,64}$').hasMatch(field)) {
        issues.add(
          LauncherIssue(
            severity: IssueSeverity.error,
            subjectId: id,
            message: 'Unknown manifest field $field; extensions must use x-*.',
          ),
        );
      }
    }
  }
}
