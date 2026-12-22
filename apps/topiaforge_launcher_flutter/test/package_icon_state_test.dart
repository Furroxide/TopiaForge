import 'dart:async';
import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:launcher_domain/launcher_domain.dart';
import 'package:launcher_ui/launcher_ui.dart';
import 'package:topiaforge_launcher_flutter/src/launcher_bloc.dart';
import 'package:topiaforge_launcher_flutter/src/launcher_event.dart';
import 'package:topiaforge_launcher_flutter/src/launcher_section.dart';
import 'package:topiaforge_launcher_flutter/src/launcher_state.dart';
import 'package:topiaforge_launcher_flutter/src/package_icon_for.dart';

part 'package_icon_replacement_state_cases.dart';

void main() {
  final image = PackageIconImage.tryFrom(
    File('../../tests/fixtures/package-icons/valid-128.png').readAsBytesSync(),
  )!;
  _packageIconReplacementTests(image);
  test('optional capability is not required', () async {
    final repository = _Repository();
    final bloc = LauncherBloc(repository);
    addTearDown(bloc.close);
    await _refresh(bloc);
    expect(bloc.state.packageIcons, isEmpty);
    expect(bloc.state.errorMessage, isNull);
  });
  test('batches icons once without blocking unrelated events', () async {
    final repository = _IconsRepository()
      ..mods = [_mod(), _mod(id: 'example.other')];
    final bloc = LauncherBloc(repository);
    addTearDown(bloc.close);
    await _refresh(bloc);
    expect(repository.calls, hasLength(2));
    expect(bloc.state.isBusy, isFalse);
    expect(bloc.state.packageIcons, isEmpty);
    final emitted = <Map<String, PackageIconImage?>>[];
    final sub = bloc.stream.listen((state) => emitted.add(state.packageIcons));
    addTearDown(sub.cancel);
    final selected = bloc.stream.firstWhere(
      (s) => s.section == LauncherSection.mods,
    );
    bloc.add(const LauncherSectionSelected(LauncherSection.mods));
    await selected;
    repository.calls[0].result.complete(image);
    await Future<void>.delayed(Duration.zero);
    expect(bloc.state.packageIcons, isEmpty);
    final loaded = bloc.stream.firstWhere((s) => s.packageIcons.length == 2);
    repository.calls[1].result.complete(null);
    await loaded;
    expect(bloc.state.packageIcons['example.icon'], same(image));
    expect(bloc.state.packageIcons.containsKey('example.other'), isTrue);
    expect(bloc.state.packageIcons['example.other'], isNull);
    expect(emitted.where((icons) => icons.isNotEmpty), hasLength(1));
    expect(() => bloc.state.packageIcons.clear(), throwsUnsupportedError);
    await _refresh(bloc);
    expect(repository.calls, hasLength(2));
  });
  test(
    'source changes reload, removed keys drop, old batches cannot return',
    () async {
      final repository = _IconsRepository();
      final bloc = LauncherBloc(repository);
      addTearDown(bloc.close);
      await _refresh(bloc);
      final old = repository.calls.single;
      repository.mods = [_mod(sha: 'b')];
      await _refresh(bloc);
      expect(repository.calls, hasLength(2));
      final loaded = bloc.stream.firstWhere(
        (s) => s.packageIcons.containsKey('example.icon'),
      );
      repository.calls.last.result.complete(null);
      await loaded;
      old.result.complete(image);
      // Let the repository future, Future.wait and Bloc delivery drain before
      // queuing the barrier; otherwise it can overtake the stale icon batch.
      await Future<void>.delayed(Duration.zero);
      await _barrier(bloc);
      expect(bloc.state.packageIcons['example.icon'], isNull);
      repository.mods = [];
      await _refresh(bloc);
      expect(bloc.state.packageIcons, isEmpty);
    },
  );
  test(
    'another install cannot inherit or receive a previous install icon',
    () async {
      final repository = _IconsRepository();
      final bloc = LauncherBloc(repository);
      addTearDown(bloc.close);
      await _refresh(bloc);
      final old = repository.calls.single;
      repository.install = 'install-b';
      await _refresh(bloc);
      expect(bloc.state.packageIcons, isEmpty);
      expect(repository.calls, hasLength(2));
      old.result.complete(image);
      await _barrier(bloc);
      expect(bloc.state.packageIcons, isEmpty);
      final loaded = bloc.stream.firstWhere((s) => s.packageIcons.isNotEmpty);
      repository.calls.last.result.complete(null);
      await loaded;
      expect(bloc.state.packageIcons['example.icon'], isNull);
      expect(bloc.state.copyWith(clearGameInstall: true).packageIcons, isEmpty);
      repository.install = 'install-c';
      await _refresh(bloc);
      expect(bloc.state.packageIcons, isEmpty);
      expect(repository.calls, hasLength(3));
      final last = bloc.stream.firstWhere((s) => s.packageIcons.isNotEmpty);
      repository.calls.last.result.complete(null);
      await last;
    },
  );
  test(
    'throwing optional repository becomes a cached null without an error',
    () async {
      final repository = _IconsRepository();
      final bloc = LauncherBloc(repository);
      addTearDown(bloc.close);
      await _refresh(bloc);
      final loaded = bloc.stream.firstWhere((s) => s.packageIcons.isNotEmpty);
      repository.calls.single.result.completeError(
        StateError('private-file-marker'),
      );
      await loaded;
      expect(bloc.state.errorMessage, isNull);
      expect(bloc.state.packageIcons, {'example.icon': null});
      await _refresh(bloc);
      expect(repository.calls, hasLength(1));
    },
  );
  test('closing during a read ignores the late result', () async {
    final repository = _IconsRepository();
    final bloc = LauncherBloc(repository);
    await _refresh(bloc);
    await bloc.close();
    repository.calls.single.result.complete(image);
    await Future<void>.delayed(Duration.zero);
    expect(bloc.isClosed, isTrue);
    expect(bloc.state.packageIcons, isEmpty);
  });
  test(
    'loaded source changes reload and unchanged pending reads are shared',
    () async {
      final repository = _IconsRepository();
      final bloc = LauncherBloc(repository);
      addTearDown(bloc.close);
      await _refresh(bloc);
      await _refresh(bloc);
      expect(repository.calls, hasLength(1));
      final loaded = bloc.stream.firstWhere((s) => s.packageIcons.isNotEmpty);
      repository.calls.single.result.complete(image);
      await loaded;
      repository.mods = [_mod(sha: 'b')];
      await _refresh(bloc);
      expect(bloc.state.packageIcons, isEmpty);
      expect(repository.calls, hasLength(2));
      final replaced = bloc.stream.firstWhere((s) => s.packageIcons.isNotEmpty);
      repository.calls.last.result.complete(null);
      await replaced;
      expect(bloc.state.packageIcons['example.icon'], isNull);
    },
  );
  test('the mapping uses installed names and lowercase image keys', () {
    final state = LauncherState.initial().copyWith(
      installedMods: [_mod()],
      packageIcons: {'example.icon': image},
    );
    final tile =
        packageIconFor(
              state,
              packageId: 'EXAMPLE.ICON',
              displayName: 'Caller title',
              size: 24,
            )
            as PackageIconTile;
    expect(tile.letter, 'I');
    expect(tile.iconBytes, same(image.bytes));
    expect(
      tile.tileArgb,
      PackageMonogram.of(
        displayName: 'Installed name',
        packageId: 'example.icon',
      ).colors.tileArgb,
    );
    final missing =
        packageIconFor(
              state,
              packageId: 'example.missing',
              displayName: 'Caller title',
              size: 56,
            )
            as PackageIconTile;
    expect(missing.letter, 'C');
    expect(missing.iconBytes, isNull);
  });
}

Future<void> _refresh(LauncherBloc bloc) async {
  final done = bloc.stream.firstWhere((s) => s.snapshotLoaded && !s.isBusy);
  bloc.add(const LauncherRefreshRequested());
  await done;
  await _barrier(bloc);
}

Future<void> _barrier(LauncherBloc bloc) async {
  final value = '${bloc.state.modSearch}x';
  final done = bloc.stream.firstWhere((s) => s.modSearch == value);
  bloc.add(ModSearchChanged(value));
  await done;
}

InstalledMod _mod({
  String id = 'Example.Icon',
  String sha = 'a',
  String packagePath = 'package',
  bool repairable = false,
}) => InstalledMod(
  id: id,
  name: 'Installed name',
  version: '1.0.0',
  enabled: true,
  restartRequired: false,
  uninstallPending: false,
  packagePath: packagePath,
  sourceSha256: sha,
  repairable: repairable,
);

class _Repository implements LauncherRepository {
  List<InstalledMod> mods = [_mod()];
  String install = 'install-a';
  @override
  Stream<LaunchActivity> get launchActivities => const Stream.empty();
  @override
  String get dataRoot => 'data';
  @override
  Future<LauncherSnapshot> loadSnapshot() async => LauncherSnapshot(
    gameInstall: GameInstall(
      path: install,
      executablePath: '$install/game.exe',
      bepInExStatus: ComponentState.ready,
      loaderStatus: ComponentState.ready,
    ),
    profiles: const [],
    selectedProfileId: 'default',
    installedMods: mods,
    registryMods: const [],
    packageSources: const [],
    recentLog: '',
    launcherUpdates: const LauncherUpdateSettings(enabled: false),
  );
  @override
  Future<void> dispose() async {}
  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

class _IconsRepository extends _Repository implements PackageIconRepository {
  final calls = <({InstalledMod mod, Completer<PackageIconImage?> result})>[];
  @override
  Future<PackageIconImage?> loadPackageIcon(InstalledMod mod) {
    final result = Completer<PackageIconImage?>();
    calls.add((mod: mod, result: result));
    return result.future;
  }
}
