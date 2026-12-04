part of 'installed_package_repair_test.dart';

void _packageIconReplacementTests() {
  test('rollback of an uncommitted stage preserves its pending icon', () async {
    final harness = await _RepairHarness.create();
    addTearDown(harness.dispose);
    harness.package(
      'staged.dependency',
      '1.0.0',
      directory: harness.dist,
      withIcon: true,
    );
    final archive = harness.package(
      'staged.root',
      '1.0.0',
      directory: harness.dist,
      withIcon: true,
      dependencies: {'staged.dependency': '*'},
    );
    await harness.install(archive);
    harness.tamper('staged.dependency', '1.0.0', 'needs-repair');
    harness.tamper('staged.root', '1.0.0', 'needs-repair');
    final failing = harness.repositoryWith(
      packageInstallCommitHook: (_) =>
          throw StateError('stop after first commit'),
    );
    addTearDown(failing.dispose);
    final root = (await failing.loadSnapshot()).installedMods.singleWhere(
      (mod) => mod.id == 'staged.root',
    );
    final opened = Completer<void>();
    final release = Completer<RandomAccessFile>();
    final pending = IOOverrides.runZoned(
      () => failing.loadPackageIcon(root),
      fseGetType: (path, followLinks) => Zone.root.run(
        () => FileSystemEntity.type(path, followLinks: followLinks),
      ),
      createFile: (path) => path == p.join(root.packagePath, 'icon.png')
          ? _HeldIconFile(path, opened, release)
          : Zone.root.run(() => File(path)),
    );
    await opened.future;
    await expectLater(
      failing.repairInstalledMod(harness.installation, root),
      throwsA(
        isA<StateError>().having(
          (e) => e.message,
          'message',
          'stop after first commit',
        ),
      ),
    );
    final unchanged = (await failing.loadSnapshot()).installedMods.singleWhere(
      (mod) => mod.id == root.id,
    );
    expect(unchanged.contentRevision, root.contentRevision);
    expect(failing.loadPackageIcon(unchanged), same(pending));
    release.complete(
      _IconMemoryInput(
        File(
          '../../tests/fixtures/package-icons/valid-128.png',
        ).readAsBytesSync(),
      ),
    );
    expect((await pending)?.side, 128);
  });
  test('cache capacity eviction does not cancel an active read', () async {
    final harness = await _RepairHarness.create(localSourceEnabled: false);
    addTearDown(harness.dispose);
    await harness.install(
      harness.package('capacity.icon', '1.0.0', withIcon: true),
    );
    final mod = (await harness.repository.loadSnapshot()).installedMods.single;
    final opened = Completer<void>();
    final release = Completer<RandomAccessFile>();
    final pending = IOOverrides.runZoned(
      () => harness.repository.loadPackageIcon(mod),
      fseGetType: (path, followLinks) => Zone.root.run(
        () => FileSystemEntity.type(path, followLinks: followLinks),
      ),
      createFile: (path) => path == p.join(mod.packagePath, 'icon.png')
          ? _HeldIconFile(path, opened, release)
          : Zone.root.run(() => File(path)),
    );
    await opened.future;
    for (var index = 0; index < 256; index++) {
      await harness.repository.loadPackageIcon(
        InstalledMod(
          id: 'other.item$index',
          name: 'Other',
          version: '1.0.0',
          enabled: true,
          restartRequired: false,
          uninstallPending: false,
          packagePath: 'unused',
          sourceSha256: 'other',
        ),
      );
    }
    release.complete(
      _IconMemoryInput(
        File(
          '../../tests/fixtures/package-icons/valid-128.png',
        ).readAsBytesSync(),
      ),
    );
    expect((await pending)?.side, 128);
    expect((await harness.repository.loadPackageIcon(mod))?.side, 128);
  });
  for (final held in [false, true]) {
    test(
      'repair preserves unrelated ${held ? 'pending' : 'cached'} icon and revision',
      () async {
        final harness = await _RepairHarness.create(localSourceEnabled: false);
        addTearDown(harness.dispose);
        await harness.install(
          harness.package('changed.icon', '1.0.0', withIcon: true),
        );
        await harness.install(
          harness.package('unrelated.icon', '1.0.0', withIcon: true),
        );
        harness.tamper('changed.icon', '1.0.0', 'needs-repair');
        final mods = (await harness.repository.loadSnapshot()).installedMods;
        final changed = mods.singleWhere((mod) => mod.id == 'changed.icon');
        final other = mods.singleWhere((mod) => mod.id == 'unrelated.icon');
        final opened = Completer<void>();
        final release = Completer<RandomAccessFile>();
        final pending = held
            ? IOOverrides.runZoned(
                () => harness.repository.loadPackageIcon(other),
                fseGetType: (path, followLinks) => Zone.root.run(
                  () => FileSystemEntity.type(path, followLinks: followLinks),
                ),
                createFile: (path) =>
                    path == p.join(other.packagePath, 'icon.png')
                    ? _HeldIconFile(path, opened, release)
                    : Zone.root.run(() => File(path)),
              )
            : harness.repository.loadPackageIcon(other);
        if (held) {
          await opened.future;
        } else {
          expect((await pending)?.side, 128);
        }
        final repaired = await harness.repository.repairInstalledMod(
          harness.installation,
          changed,
        );
        final next = repaired.singleWhere((mod) => mod.id == 'unrelated.icon');
        expect(next.contentRevision, other.contentRevision);
        expect(harness.repository.loadPackageIcon(next), same(pending));
        if (held) {
          release.complete(
            _IconMemoryInput(
              File(
                '../../tests/fixtures/package-icons/valid-128.png',
              ).readAsBytesSync(),
            ),
          );
        }
        expect((await pending)?.side, 128);
      },
    );
  }
  test(
    'rollback discards art observed during the reverted replacement',
    () async {
      final harness = await _RepairHarness.create(localSourceEnabled: false);
      addTearDown(harness.dispose);
      final archive = harness.package('rollback.icon', '1.0.0', withIcon: true);
      await harness.install(archive);
      harness.tamper('rollback.icon', '1.0.0', 'needs-repair');
      final before =
          (await harness.repository.loadSnapshot()).installedMods.single;
      final icon = File(p.join(before.packagePath, 'icon.png'));
      icon.writeAsBytesSync(
        File(
          '../../tests/fixtures/package-icons/valid-512.png',
        ).readAsBytesSync(),
      );
      late LocalLauncherRepository failing;
      failing = harness.repositoryWith(
        packageInstallCommitHook: (_) async {
          expect((await failing.loadPackageIcon(before))?.side, 128);
          throw StateError('rollback after icon read');
        },
      );
      addTearDown(failing.dispose);
      expect((await failing.loadPackageIcon(before))?.side, 512);
      await expectLater(
        failing.repairInstalledMod(harness.installation, before),
        throwsA(
          isA<StateError>().having(
            (e) => e.message,
            'message',
            'rollback after icon read',
          ),
        ),
      );
      expect((await failing.loadPackageIcon(before))?.side, 512);
    },
  );
  for (final route in ['install', 'repair']) {
    for (final prior in ['image', 'miss', 'pending']) {
      test(
        '$route invalidates cached $prior for the same installed archive',
        () async {
          final harness = await _RepairHarness.create(
            localSourceEnabled: false,
          );
          addTearDown(harness.dispose);
          final archive = harness.package(
            'replacement.icon',
            '1.0.0',
            withIcon: true,
          );
          await harness.install(archive);
          harness.tamper('replacement.icon', '1.0.0', 'needs-repair');
          final before =
              (await harness.repository.loadSnapshot()).installedMods.single;
          expect(before.repairableVersion, '1.0.0');
          expect(
            before.copyWith(enabled: false).contentRevision,
            before.contentRevision,
          );
          final iconFile = File(p.join(before.packagePath, 'icon.png'));
          final stale = File(
            '../../tests/fixtures/package-icons/valid-512.png',
          ).readAsBytesSync();
          final opened = Completer<void>();
          final release = Completer<RandomAccessFile>();
          Future<PackageIconImage?>? pending;
          if (prior == 'pending') {
            pending = IOOverrides.runZoned(
              () => harness.repository.loadPackageIcon(before),
              fseGetType: (path, followLinks) => Zone.root.run(
                () => FileSystemEntity.type(path, followLinks: followLinks),
              ),
              createFile: (path) => path == iconFile.path
                  ? _HeldIconFile(path, opened, release)
                  : Zone.root.run(() => File(path)),
            );
            await opened.future;
          } else if (prior == 'miss') {
            iconFile.deleteSync();
            expect(await harness.repository.loadPackageIcon(before), isNull);
          } else {
            iconFile.writeAsBytesSync(stale);
            expect(
              (await harness.repository.loadPackageIcon(before))?.side,
              512,
            );
          }
          final after = route == 'install'
              ? (await harness.repository.installPackage(
                  archive.path,
                  harness.installation,
                  expectedSha256: _sha(archive),
                )).single
              : (await harness.repository.repairInstalledMod(
                  harness.installation,
                  before,
                )).single;
          expect(after.packagePath, before.packagePath);
          expect(after.sourceSha256, before.sourceSha256);
          expect(after.version, before.version);
          expect(after.contentRevision, greaterThan(before.contentRevision));
          final fresh = harness.repository.loadPackageIcon(after);
          if (pending != null) {
            expect(identical(fresh, pending), isFalse);
            final input = _IconMemoryInput(stale);
            release.complete(input);
            expect(
              await pending,
              isNull,
              reason: 'replacement invalidates the old read token',
            );
            expect(input.closed, isTrue);
          }
          expect((await fresh)?.side, 128);
          expect((await harness.repository.loadPackageIcon(after))?.side, 128);
        },
      );
    }
  }
}

class _HeldIconFile implements File {
  _HeldIconFile(this.path, this.opened, this.release);
  @override
  final String path;
  final Completer<void> opened;
  final Completer<RandomAccessFile> release;
  @override
  Future<RandomAccessFile> open({FileMode mode = FileMode.read}) {
    opened.complete();
    return release.future;
  }

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

class _IconMemoryInput implements RandomAccessFile {
  _IconMemoryInput(this.bytes);
  final Uint8List bytes;
  var offset = 0;
  var closed = false;
  @override
  Future<int> length() async => bytes.length;
  @override
  Future<Uint8List> read(int count) async {
    final result = Uint8List.sublistView(bytes, offset, offset + count);
    offset += count;
    return result;
  }

  @override
  Future<void> close() async {
    closed = true;
  }

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}
