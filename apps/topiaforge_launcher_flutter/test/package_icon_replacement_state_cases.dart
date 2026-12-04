part of 'package_icon_state_test.dart';

void _packageIconReplacementTests(PackageIconImage image) {
  for (final prior in ['image', 'miss', 'pending']) {
    test(
      'package root change discards $prior with the same archive identity',
      () async {
        final repository = _IconsRepository();
        final bloc = LauncherBloc(repository);
        addTearDown(bloc.close);
        await _refresh(bloc);
        final old = repository.calls.single;
        if (prior != 'pending') {
          final loaded = bloc.stream.firstWhere(
            (s) => s.packageIcons.isNotEmpty,
          );
          old.result.complete(prior == 'image' ? image : null);
          await loaded;
        }
        repository.mods = [_mod(packagePath: 'replacement-package')];
        await _refresh(bloc);
        expect(bloc.state.packageIcons, isEmpty);
        expect(repository.calls, hasLength(2));
        expect(repository.calls.last.mod.packagePath, 'replacement-package');
        final loaded = bloc.stream.firstWhere((s) => s.packageIcons.isNotEmpty);
        repository.calls.last.result.complete(prior == 'miss' ? image : null);
        await loaded;
        if (prior == 'pending') {
          old.result.complete(image);
          await Future<void>.delayed(Duration.zero);
          await _barrier(bloc);
        }
        expect(
          bloc.state.packageIcons['example.icon'],
          prior == 'miss' ? same(image) : isNull,
        );
      },
    );
  }
  for (final route in ['install', 'repair', 'inbox', 'developer']) {
    test(
      '$route failure refreshes rolled-back art and preserves its error',
      () async {
        final repository = _ReplacingIconsRepository()
          ..mods = [_mod(repairable: true), _mod(id: 'example.other')]
          ..failReplacement = true;
        final developer = _IconDeveloperRepository();
        final bloc = LauncherBloc(repository, developerRepository: developer);
        addTearDown(bloc.close);
        await _refresh(bloc);
        final old = repository.calls.first;
        repository.calls.last.result.complete(image);
        if (route == 'install') {
          bloc.add(const PackagePreviewRequested('same.topiaforgemod'));
          await _barrier(bloc);
          bloc.add(const PreviewedPackageInstalled());
        } else if (route == 'repair') {
          bloc.add(const SelectedModRepairRequested());
        } else if (route == 'developer') {
          bloc.add(const DeveloperWorkspaceRefreshed());
          await _barrier(bloc);
          bloc.add(const DeveloperProjectInstalledToGame());
        } else {
          bloc.add(const InboxPackagesInstalled());
        }
        await _barrier(bloc);
        expect(bloc.state.errorMessage, contains('package transaction failed'));
        expect(repository.calls, hasLength(3));
        expect(
          repository.calls.where((call) => call.mod.id == 'example.other'),
          hasLength(1),
        );
        final loaded = bloc.stream.firstWhere(
          (s) => s.packageIcons.length == 2,
        );
        repository.calls.last.result.complete(image);
        await loaded;
        old.result.complete(null);
        await Future<void>.delayed(Duration.zero);
        await _barrier(bloc);
        expect(bloc.state.packageIcons['example.icon'], same(image));
        expect(bloc.state.packageIcons['example.other'], same(image));
        expect(bloc.state.errorMessage, contains('package transaction failed'));
      },
    );
  }
  for (final route in ['install', 'repair', 'inbox', 'developer']) {
    for (final prior in ['image', 'miss', 'pending']) {
      test(
        '$route replaces $prior for the same package root and archive',
        () async {
          final repository = _ReplacingIconsRepository()
            ..mods = [_mod(repairable: true), _mod(id: 'example.other')];
          final developer = _IconDeveloperRepository();
          final bloc = LauncherBloc(repository, developerRepository: developer);
          addTearDown(bloc.close);
          await _refresh(bloc);
          final old = repository.calls.first;
          repository.calls.last.result.complete(image);
          if (prior != 'pending') {
            final loaded = bloc.stream.firstWhere(
              (s) => s.packageIcons.isNotEmpty,
            );
            old.result.complete(prior == 'image' ? image : null);
            await loaded;
          }
          if (route == 'install') {
            bloc.add(const PackagePreviewRequested('same.topiaforgemod'));
            await _barrier(bloc);
            expect(bloc.state.installPlan, isNotNull);
            bloc.add(const PreviewedPackageInstalled());
          } else if (route == 'developer') {
            bloc.add(const DeveloperWorkspaceRefreshed());
            await _barrier(bloc);
            expect(bloc.state.developerWorkspace?.hasProject, isTrue);
            bloc.add(const DeveloperProjectInstalledToGame());
          } else if (route == 'repair') {
            bloc.add(const SelectedModRepairRequested());
          } else {
            bloc.add(const InboxPackagesInstalled());
          }
          await _barrier(bloc);
          expect(repository.replacements, [
            route == 'developer' ? 'install' : route,
          ]);
          expect(developer.packs, route == 'developer' ? 1 : 0);
          expect(bloc.state.errorMessage, isNull);
          expect(
            bloc.state.packageIcons,
            prior == 'pending' ? isEmpty : {'example.other': same(image)},
          );
          expect(repository.calls, hasLength(3));
          expect(
            repository.calls.where((call) => call.mod.id == 'example.other'),
            hasLength(1),
          );
          final loaded = bloc.stream.firstWhere(
            (s) => s.packageIcons.length == 2,
          );
          repository.calls.last.result.complete(prior == 'miss' ? image : null);
          await loaded;
          if (prior == 'pending') {
            old.result.complete(image);
            await Future<void>.delayed(Duration.zero);
            await _barrier(bloc);
          }
          expect(
            bloc.state.packageIcons['example.icon'],
            prior == 'miss' ? same(image) : isNull,
          );
          expect(bloc.state.packageIcons['example.other'], same(image));
        },
      );
    }
  }
}

class _ReplacingIconsRepository extends _IconsRepository {
  final replacements = <String>[];
  bool failReplacement = false;
  void replace() {
    mods = [
      for (final mod in mods)
        mod.id == 'Example.Icon'
            ? mod.copyWith(contentRevision: mod.contentRevision + 1)
            : mod,
    ];
    if (failReplacement) throw StateError('package transaction failed');
  }

  @override
  Future<PackageInstallPlan> previewPackage(
    String path,
    GameInstall install, {
    String expectedSha256 = '',
    String sourceId = '',
    String sourceName = '',
  }) async => const PackageInstallPlan(
    manifest: ModManifest(
      schemaVersion: 6,
      id: 'Example.Icon',
      name: 'Installed name',
      version: '1.0.0',
    ),
    issues: [],
    dependenciesToInstall: [],
    optionalDependenciesMissing: [],
    conflictingMods: [],
    packageSha256: 'a',
  );
  @override
  Future<List<InstalledMod>> installPackage(
    String path,
    GameInstall install, {
    String expectedSha256 = '',
    String sourceId = '',
  }) async {
    replacements.add('install');
    replace();
    return mods;
  }

  @override
  Future<List<InstalledMod>> repairInstalledMod(
    GameInstall install,
    InstalledMod mod,
  ) async {
    replacements.add('repair');
    replace();
    return mods;
  }

  @override
  Future<PackageInboxInstallOutcome> installInboxPackages(
    GameInstall install,
  ) async {
    replacements.add('inbox');
    replace();
    return PackageInboxInstallOutcome(
      candidateCount: 1,
      installedCount: 1,
      supersededCount: 0,
      consumedCount: 1,
      invalidCount: 0,
      installFailureCount: 0,
      consumptionFailureCount: 0,
    );
  }
}

class _IconDeveloperRepository implements DeveloperRepository {
  var packs = 0;
  @override
  Future<DeveloperWorkspace> loadDeveloperWorkspace({
    String? projectPath,
  }) async => const DeveloperWorkspace(
    projectRoot: 'project',
    project: DeveloperProject(
      schemaVersion: 2,
      id: 'Example.Icon',
      name: 'Installed name',
    ),
  );
  @override
  Future<String> packProject(
    String projectPath, {
    String outputDir = '',
    String configuration = 'Release',
  }) async {
    packs++;
    return 'same.topiaforgemod';
  }

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}
