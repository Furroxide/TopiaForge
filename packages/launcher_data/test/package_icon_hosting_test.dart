import 'dart:io';

import 'package:launcher_data/launcher_data.dart';
import 'package:launcher_domain/launcher_domain.dart';
import 'package:path/path.dart' as p;
import 'package:test/test.dart';

void main() {
  late Directory temp;
  late Directory package;
  late LocalLauncherRepository repository;
  final links = <Link>[];
  setUp(() {
    temp = Directory.systemTemp.createTempSync('package-icon-host-');
    package = Directory(p.join(temp.path, 'package'))..createSync();
    repository = LocalLauncherRepository(
      dataRoot: p.join(temp.path, 'data'),
      repositoryRoot: temp.path,
    );
  });
  tearDown(() async {
    await repository.dispose();
    for (final link in links.reversed) {
      link.deleteSync();
    }
    links.clear();
    temp.deleteSync(recursive: true);
  });
  InstalledMod mod({
    String id = 'example.icon',
    String icon = 'assets/icon.png',
    String sha = 'a',
    String version = '1.0.0',
  }) => InstalledMod(
    id: id,
    name: 'Icon',
    version: version,
    enabled: true,
    restartRequired: false,
    uninstallPending: false,
    packagePath: package.path,
    sourceSha256: sha,
    manifest: ModManifest(
      schemaVersion: 6,
      id: id,
      name: 'Icon',
      version: version,
      icon: icon,
    ),
  );
  File write({
    String name = 'assets/icon.png',
    String fixture = 'valid-128.png',
  }) {
    final file = File(p.join(package.path, name))..createSync(recursive: true);
    file.writeAsBytesSync(
      File('../../tests/fixtures/package-icons/$fixture').readAsBytesSync(),
    );
    return file;
  }

  String log() {
    final file = File(repository.launcherLogPath);
    return file.existsSync() ? file.readAsStringSync() : '';
  }

  test('valid declared bytes load through the optional capability', () async {
    final file = write();
    expect(repository, isA<PackageIconRepository>());
    final icon = await repository.loadPackageIcon(mod());
    expect(icon?.side, 128);
    expect(icon?.bytes, file.readAsBytesSync());
    expect(log(), isEmpty);
  });
  test('undeclared is silent even when the package is missing', () async {
    package.deleteSync();
    expect(await repository.loadPackageIcon(mod(icon: '')), isNull);
    expect(log(), isEmpty);
  });
  test('missing is cached and logged once without a private path', () async {
    final first = repository.loadPackageIcon(mod());
    final second = repository.loadPackageIcon(mod(id: 'EXAMPLE.ICON'));
    await Future.wait([first, second]);
    expect(second, same(first));
    expect(await first, isNull);
    write();
    expect(await repository.loadPackageIcon(mod()), isNull);
    expect(log().split('Package icon for ').length - 1, 1);
    expect(
      log(),
      contains(
        'Package icon for example.icon not shown: The icon file assets/icon.png is missing.',
      ),
    );
    expect(log(), isNot(contains(temp.path)));
  });
  for (final fixture in ['jpeg.jpg', 'too-many-bytes.png']) {
    test('$fixture is refused', () async {
      write(fixture: fixture);
      expect(await repository.loadPackageIcon(mod()), isNull);
      expect(log(), contains('not shown:'));
      expect(log(), isNot(contains(temp.path)));
    });
  }
  test('case and Unicode form variants are refused', () async {
    write(name: 'assets/Icon.png');
    expect(await repository.loadPackageIcon(mod()), isNull);
    expect(log(), contains('names must match exactly'));
    write(name: 'assets/cafe\u0301.png');
    expect(
      await repository.loadPackageIcon(
        mod(icon: 'assets/caf\u00e9.png', sha: 'b'),
      ),
      isNull,
    );
    expect(log().split('names must match exactly').length - 1, 2);
  });
  test('a directory link is refused', () async {
    final outside = Directory(p.join(temp.path, 'outside'))..createSync();
    File(p.join(outside.path, 'icon.png')).writeAsBytesSync(
      File(
        '../../tests/fixtures/package-icons/valid-128.png',
      ).readAsBytesSync(),
    );
    final path = p.join(package.path, 'assets');
    if (Platform.isWindows) {
      final result = Process.runSync('cmd.exe', [
        '/d',
        '/c',
        'mklink',
        '/J',
        path,
        outside.path,
      ]);
      expect(result.exitCode, 0, reason: 'Temporary junction creation failed.');
    } else {
      Link(path).createSync(outside.path);
    }
    links.add(Link(path));
    expect(await repository.loadPackageIcon(mod()), isNull);
    expect(log(), contains('not reached through one: assets/icon.png'));
    expect(log(), isNot(contains(outside.path)));
  });
  test(
    'unsafe declarations and unreadable folders never leak exceptions',
    () async {
      final outside = File(p.join(temp.path, 'private-icon.png'))
        ..writeAsStringSync('private');
      expect(await repository.loadPackageIcon(mod(icon: outside.path)), isNull);
      expect(log(), contains('The icon file could not be read.'));
      expect(log(), isNot(contains(outside.path)));
      package.deleteSync();
      expect(await repository.loadPackageIcon(mod(sha: 'b')), isNull);
    },
  );
  test(
    'cache shares a future and changes with version or source hash',
    () async {
      final file = write();
      final first = repository.loadPackageIcon(mod());
      final second = repository.loadPackageIcon(mod());
      await Future.wait([first, second]);
      expect(second, same(first));
      expect(await first, isNotNull);
      file.deleteSync();
      expect(await repository.loadPackageIcon(mod()), isNotNull);
      expect(await repository.loadPackageIcon(mod(sha: 'b')), isNull);
      write();
      expect(
        await repository.loadPackageIcon(mod(sha: 'b', version: '2.0.0')),
        isNotNull,
      );
    },
  );
  test('cache evicts the oldest at 256 and never logs its key twice', () async {
    expect(await repository.loadPackageIcon(mod()), isNull);
    for (var index = 0; index < 255; index++) {
      await repository.loadPackageIcon(mod(id: 'example.item$index', icon: ''));
    }
    write();
    expect(
      await repository.loadPackageIcon(mod()),
      isNull,
      reason: '256 is still cached',
    );
    await repository.loadPackageIcon(mod(id: 'example.extra', icon: ''));
    expect(
      await repository.loadPackageIcon(mod()),
      isNotNull,
      reason: 'oldest was evicted',
    );
    File(p.join(package.path, 'assets', 'icon.png')).deleteSync();
    for (var index = 0; index < 256; index++) {
      await repository.loadPackageIcon(mod(id: 'example.next$index', icon: ''));
    }
    expect(await repository.loadPackageIcon(mod()), isNull);
    expect(log().split('Package icon for example.icon ').length - 1, 1);
  });
}
