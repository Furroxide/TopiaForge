part of 'topiaforge.dart';

/// Bridges the Dart package reader to the shared, non-executing C# metadata
/// validator carried by source builds and extracted releases.
extension _TopiaForgeManagedPackageValidation on _TopiaForgeCli {
  /// Validates the package at [packagePath], or the [archive] already read
  /// from it, so a caller that has read the package does not read it again.
  Future<List<String>> _managedPackageValidationErrors(
    String packagePath, {
    SafeZipArchive? archive,
    String? dotnetExecutable,
    String? dotnetRoot,
  }) async {
    final bundled = const GameCompatExecutableLocator().findPackaged(
      resolvedExecutable: Platform.resolvedExecutable,
    );
    final sourceRoot = _findRepoRoot();
    final executableDirectory = File(
      Platform.resolvedExecutable,
    ).absolute.parent;

    archive ??= _readPackageArchive(packagePath);
    final extracted = Directory.systemTemp.createTempSync(
      'topiaforge-package-validation-',
    );
    try {
      archive.extractTo(extracted);
      return await runManagedPackageValidator(
        extracted,
        repositoryRoot: sourceRoot == null ? null : Directory(sourceRoot),
        searchRoots: _managedValidatorSeeds(executableDirectory),
        bundledRoot: bundled == null ? null : File(bundled).parent,
        dotnetExecutable: dotnetExecutable,
        dotnetRoot: dotnetRoot == null
            ? null
            : Directory(p.normalize(p.absolute(dotnetRoot))),
      );
    } finally {
      if (extracted.existsSync()) extracted.deleteSync(recursive: true);
    }
  }

  /// The package at [path], read within the package size limit.
  SafeZipArchive _readPackageArchive(String path) => SafeZipArchive.decode(
    readBoundedRegularFileSync(File(path), maxBytes: CliFileLimits.package),
    label: 'Package',
  );

  File _managedPackageValidator() {
    final override = Platform.environment['TOPIAFORGE_PACKAGE_VALIDATOR_PATH'];
    final candidates = <File>[
      if (override != null && override.trim().isNotEmpty)
        File(p.normalize(p.absolute(override))),
    ];
    final sourceRoot = _findRepoRoot();
    if (sourceRoot != null) {
      candidates.add(
        File(
          p.join(
            sourceRoot,
            'src',
            'TopiaForge.ModPackageValidator',
            'bin',
            'Release',
            'net10.0',
            'TopiaForge.ModPackageValidator.dll',
          ),
        ),
      );
    }

    final executableDirectory = File(
      Platform.resolvedExecutable,
    ).absolute.parent;
    for (final seed in _managedValidatorSeeds(executableDirectory)) {
      var current = seed.absolute;
      for (var depth = 0; depth < 8; depth++) {
        candidates.add(
          File(
            p.join(
              current.path,
              'tools',
              'package-validator',
              'TopiaForge.ModPackageValidator.dll',
            ),
          ),
        );
        final parent = current.parent;
        if (parent.path == current.path) break;
        current = parent;
      }
    }

    for (final candidate in candidates) {
      if (FileSystemEntity.typeSync(candidate.path, followLinks: false) ==
          FileSystemEntityType.file) {
        return candidate.absolute;
      }
    }
    throw StateError(
      'TFPKG150: the managed package validator is missing. Repair the '
      'TopiaForge release, or build TopiaForge.ModPackageValidator in Release.',
    );
  }

  Iterable<Directory> _managedValidatorSeeds(
    Directory executableDirectory,
  ) sync* {
    yield executableDirectory;
    if (p.basename(executableDirectory.path) == 'MacOS' &&
        p.basename(executableDirectory.parent.path) == 'Contents') {
      yield Directory(
        p.join(executableDirectory.parent.path, 'Resources', 'TopiaForge'),
      );
    }
  }

  Directory _findPinnedDotnetRoot(File validator) {
    var current = validator.parent.absolute;
    while (true) {
      if (File(p.join(current.path, 'global.json')).existsSync()) {
        return current;
      }
      final parent = current.parent;
      if (parent.path == current.path) {
        throw StateError(
          'TFPKG151: global.json is missing beside the package validator. '
          'Repair the TopiaForge release.',
        );
      }
      current = parent;
    }
  }
}
