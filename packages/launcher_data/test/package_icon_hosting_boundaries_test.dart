import 'dart:async';
import 'dart:io';

import 'package:launcher_data/launcher_data.dart';
import 'package:launcher_domain/launcher_domain.dart';
import 'package:path/path.dart' as p;
import 'package:test/test.dart';

void main() {
  late Directory temp;
  late LocalLauncherRepository repository;
  setUp(() {
    temp = Directory.systemTemp.createTempSync('launcher-icon-boundaries-');
    repository = LocalLauncherRepository(
      dataRoot: p.join(temp.path, 'data'),
      repositoryRoot: temp.path,
    );
  });
  tearDown(() async {
    await repository.dispose();
    temp.deleteSync(recursive: true);
  });

  InstalledMod installed(String install, {bool hasIcon = false}) {
    final folder = Directory(
      p.join(temp.path, install, 'example.icon', '1.0.0'),
    )..createSync(recursive: true);
    if (hasIcon) {
      File(
        '../../tests/fixtures/package-icons/valid-128.png',
      ).copySync(p.join(folder.path, 'icon.png'));
    }
    return InstalledMod(
      id: 'example.icon',
      name: 'Installed',
      version: '1.0.0',
      enabled: true,
      restartRequired: false,
      uninstallPending: false,
      packagePath: folder.path,
      sourceSha256: 'a' * 64,
      manifest: const ModManifest(
        schemaVersion: 6,
        id: 'example.icon',
        name: 'Installed',
        version: '1.0.0',
        icon: 'icon.png',
      ),
    );
  }

  test(
    'distinct ordinary Unicode roots never share retained art',
    () async {
      final first = installed('Kit', hasIcon: true);
      final second = installed('\u212ait', hasIcon: true);
      File(
        '../../tests/fixtures/package-icons/valid-512.png',
      ).copySync(p.join(second.packagePath, 'icon.png'));
      // Both names are ordinary NTFS entries, not aliases or links.
      expect(
        File(p.join(first.packagePath, 'icon.png')).readAsBytesSync(),
        isNot(File(p.join(second.packagePath, 'icon.png')).readAsBytesSync()),
      );
      expect((await repository.loadPackageIcon(first))?.side, 128);
      expect((await repository.loadPackageIcon(second))?.side, 512);
    },
    skip: !Platform.isWindows,
  );
  test(
    'a different install must read its own valid icon after a miss',
    () async {
      final broken = installed('damaged-copy');
      final healthy = installed('intact-copy', hasIcon: true);
      expect(await repository.loadPackageIcon(broken), isNull);
      expect((await repository.loadPackageIcon(healthy))?.side, 128);
    },
  );
  test(
    'a different install must show a monogram for its missing icon',
    () async {
      final healthy = installed('intact-copy', hasIcon: true);
      final broken = installed('damaged-copy');
      expect((await repository.loadPackageIcon(healthy))?.side, 128);
      expect(await repository.loadPackageIcon(broken), isNull);
    },
  );

  test(
    'directory discovery does not block the caller of loadPackageIcon',
    () async {
      final mod = installed('intact-copy', hasIcon: true);
      final folder = Directory(mod.packagePath);
      var listedBeforeReturn = false;
      var synchronousLists = 0;
      var returned = false;
      final image = await IOOverrides.runZoned(
        () async {
          final future = repository.loadPackageIcon(mod);
          returned = true;
          return await future;
        },
        fseGetType: (path, followLinks) => Zone.root.run(
          () => FileSystemEntity.type(path, followLinks: followLinks),
        ),
        createDirectory: (name) {
          if (name == folder.path) {
            return _ObservedDirectory(folder, () {
              synchronousLists++;
              if (!returned) listedBeforeReturn = true;
            });
          }
          return Zone.root.run(() => Directory(name));
        },
      );
      expect(image?.side, 128);
      expect(
        listedBeforeReturn,
        isFalse,
        reason: 'synchronous directory enumeration held up snapshot emission',
      );
      expect(
        synchronousLists,
        0,
        reason: 'lookup must use asynchronous I/O throughout',
      );
    },
  );
}

class _ObservedDirectory implements Directory {
  _ObservedDirectory(this.original, this.onList);
  final Directory original;
  final void Function() onList;
  @override
  String get path => original.path;
  @override
  List<FileSystemEntity> listSync({
    bool recursive = false,
    bool followLinks = true,
  }) {
    onList();
    return original.listSync(recursive: recursive, followLinks: followLinks);
  }

  @override
  Stream<FileSystemEntity> list({
    bool recursive = false,
    bool followLinks = true,
  }) => original.list(recursive: recursive, followLinks: followLinks);
  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}
