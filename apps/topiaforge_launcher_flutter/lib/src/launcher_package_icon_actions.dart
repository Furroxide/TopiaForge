part of 'launcher_bloc.dart';

extension LauncherPackageIconActions on LauncherBloc {
  Map<String, PackageIconImage?> _iconsForSnapshot(LauncherSnapshot snapshot) {
    if (snapshot.gameInstall == null ||
        state.gameInstall?.path != snapshot.gameInstall?.path) {
      return const {};
    }
    final old = {
      for (final mod in state.installedMods) mod.id.toLowerCase(): mod,
    };
    return Map.unmodifiable({
      for (final mod in snapshot.installedMods)
        if (state.packageIcons.containsKey(mod.id.toLowerCase()) &&
            old[mod.id.toLowerCase()]?.sourceSha256 == mod.sourceSha256 &&
            old[mod.id.toLowerCase()]?.version == mod.version)
          mod.id.toLowerCase(): state.packageIcons[mod.id.toLowerCase()],
    });
  }

  void _packageIconsChanged(LauncherState previous, LauncherState next) {
    if (identical(previous.installedMods, next.installedMods) &&
        previous.gameInstall?.path == next.gameInstall?.path) {
      return;
    }
    final generation = ++_packageIconGeneration;
    final repository = _repository;
    if (repository is! PackageIconRepository || next.gameInstall == null) {
      _packageIconLoads.clear();
      return;
    }
    final icons = repository as PackageIconRepository;
    final install = next.gameInstall!.path;
    (String, String, String, String) key(InstalledMod mod) =>
        (install, mod.id.toLowerCase(), mod.version, mod.sourceSha256);
    final wanted = {for (final mod in next.installedMods) key(mod)};
    _packageIconLoads.removeWhere((key, _) => !wanted.contains(key));
    final pending = <String, Future<PackageIconImage?>>{
      for (final mod in next.installedMods)
        if (!next.packageIcons.containsKey(mod.id.toLowerCase()))
          mod.id.toLowerCase(): _packageIconLoads.putIfAbsent(
            key(mod),
            () async {
              try {
                return await icons.loadPackageIcon(mod);
              } on Object {
                // Optional capabilities must never fail unrelated state.
                return null;
              }
            },
          ),
    };
    if (pending.isEmpty) return;
    unawaited(() async {
      final values = await Future.wait(pending.values);
      if (isClosed || generation != _packageIconGeneration) return;
      add(
        PackageIconsLoaded(
          generation: generation,
          installIdentity: install,
          icons: Map.unmodifiable(Map.fromIterables(pending.keys, values)),
        ),
      );
    }());
  }

  Future<void> _onPackageIconsLoaded(
    PackageIconsLoaded event,
    Emitter<LauncherState> emit,
  ) async {
    if (event.generation != _packageIconGeneration ||
        event.installIdentity != state.gameInstall?.path) {
      return;
    }
    emit(
      state.copyWith(
        packageIcons: Map.unmodifiable({...state.packageIcons, ...event.icons}),
      ),
    );
  }
}
