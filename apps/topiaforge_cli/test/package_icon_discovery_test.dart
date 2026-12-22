import 'dart:async';
import 'dart:io';

import 'package:launcher_data/launcher_data.dart';
import 'package:launcher_domain/launcher_domain.dart';
import 'package:path/path.dart' as p;
import 'package:test/test.dart';
import 'package:topiaforge/src/package_icon_warning.dart';

/// A bounded in-process I/O stub observes directory discovery over real dummy
/// folders. It never follows an external target or changes access controls.
class _ObservedDirectory implements Directory {
  _ObservedDirectory(this.actual, this.flags, {this.unavailable = false});
  final Directory actual;
  final List<bool> flags;
  final bool unavailable;
  @override
  String get path => actual.path;
  @override
  Directory get absolute => actual.absolute;
  @override
  bool existsSync() => actual.existsSync();
  @override
  List<FileSystemEntity> listSync({
    bool recursive = false,
    bool followLinks = true,
  }) {
    flags.add(followLinks);
    if (unavailable) {
      throw const FileSystemException(
        'The build output is temporarily unavailable.',
      );
    }
    return actual.listSync(recursive: recursive, followLinks: followLinks);
  }

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

void main() {
  late Directory temp;
  late Directory root;
  final links = <Link>[];
  final fixtures = p.join('..', '..', 'tests', 'fixtures', 'package-icons');
  final art = File(p.join(fixtures, 'valid-128.png')).readAsBytesSync();
  final notSquare = File(
    p.join(fixtures, 'not-square-300x200.png'),
  ).readAsBytesSync();

  setUp(() {
    temp = Directory.systemTemp.createTempSync('icon-discovery-');
    root = Directory(p.join(temp.path, 'project'))..createSync();
  });
  tearDown(() {
    for (final link in links.reversed) {
      link.deleteSync();
    }
    links.clear();
    temp.deleteSync(recursive: true);
  });

  ModManifest manifest() => ModManifest.fromJson({
    'schemaVersion': 6,
    'name': 'sample.icon',
    'displayName': 'Sample',
    'version': '1.0.0',
    'author': {'name': 'Sam'},
    'entryAssembly': 'Sample.dll',
    'entryType': 'Sample.Entry',
    'supportedGameVersionRange': '*',
    'supportedLoaderVersionRange': '*',
    'supportedSdkVersionRange': '*',
    'icon': 'assets/icon.png',
  });
  void project() =>
      File(p.join(root.path, 'Sample.csproj')).writeAsStringSync('<Project />');
  void write(Directory base, String name, List<int> bytes) {
    File(p.joinAll([base.path, ...name.split('/')]))
      ..createSync(recursive: true)
      ..writeAsBytesSync(bytes);
  }

  LauncherIssue? observed(
    String path,
    List<bool> flags, {
    bool unavailable = false,
  }) => IOOverrides.runZoned(
    () => packageIconIssueInDirectory(root, manifest()),
    createDirectory: (name) {
      final actual = Zone.root.run(() => Directory(name));
      return p.equals(name, path)
          ? _ObservedDirectory(actual, flags, unavailable: unavailable)
          : actual;
    },
  );
  void junction(String name, Directory target) {
    Directory(p.dirname(name)).createSync(recursive: true);
    if (Platform.isWindows) {
      final result = Process.runSync('cmd.exe', [
        '/d',
        '/c',
        'mklink',
        '/J',
        name,
        target.path,
      ]);
      expect(result.exitCode, 0, reason: 'Temporary junction creation failed.');
    } else {
      Link(name).createSync(target.path);
    }
    links.add(Link(name));
  }

  for (final valid in [true, false]) {
    test(
      'an exact source is checked before inaccessible output: valid=$valid',
      () {
        project();
        write(root, 'assets/icon.png', valid ? art : notSquare);
        final release = Directory(p.join(root.path, 'bin', 'Release'))
          ..createSync(recursive: true);
        final flags = <bool>[];
        final issue = observed(release.path, flags, unavailable: true);
        expect(flags, isEmpty);
        expect(
          issue?.message,
          valid
              ? null
              : packageIconWarning('The icon must be square; it is 300 × 200.'),
        );
      },
    );
  }

  test('a blocked exact source does not trigger build discovery', () {
    project();
    write(root, 'assets', [1]);
    final release = Directory(p.join(root.path, 'bin', 'Release'))
      ..createSync(recursive: true);
    final flags = <bool>[];
    final issue = observed(release.path, flags, unavailable: true);
    expect(flags, isEmpty);
    expect(
      issue?.message,
      packageIconWarning(packageIconLinkMessage('assets/icon.png')),
    );
  });

  test('a non-project folder does not discover build output', () {
    final release = Directory(p.join(root.path, 'bin', 'Release'))
      ..createSync(recursive: true);
    final flags = <bool>[];
    final issue = observed(release.path, flags, unavailable: true);
    expect(flags, isEmpty);
    expect(
      issue?.message,
      packageIconWarning('The icon file assets/icon.png is missing.'),
    );
  });

  test(
    'needed but inaccessible ordinary output reports an unreadable icon',
    () {
      project();
      final release = Directory(p.join(root.path, 'bin', 'Release'))
        ..createSync(recursive: true);
      final flags = <bool>[];
      final issue = observed(release.path, flags, unavailable: true);
      expect(flags, [false]);
      expect(
        issue?.message,
        contains('The icon file assets/icon.png could not be read:'),
      );
    },
  );

  for (final location in ['bin', 'configuration', 'candidate']) {
    test('fallback refuses a $location junction before unsafe enumeration', () {
      project();
      final target = Directory(p.join(temp.path, 'dummy-output'))..createSync();
      late String watched;
      if (location == 'bin') {
        Directory(
          p.join(target.path, 'Release', 'net10.0'),
        ).createSync(recursive: true);
        junction(p.join(root.path, 'bin'), target);
        watched = p.join(root.path, 'bin', 'Release');
      } else if (location == 'configuration') {
        Directory(p.join(target.path, 'net10.0')).createSync();
        junction(p.join(root.path, 'bin', 'Release'), target);
        watched = p.join(root.path, 'bin', 'Release');
      } else {
        junction(p.join(root.path, 'bin', 'Release', 'net10.0'), target);
        watched = p.join(root.path, 'bin', 'Release');
      }
      final flags = <bool>[];
      final issue = observed(
        watched,
        flags,
        unavailable: location != 'candidate',
      );
      expect(flags, location == 'candidate' ? [false] : isEmpty);
      expect(
        issue?.message,
        packageIconWarning(packageIconLinkMessage('assets/icon.png')),
      );
    });
  }

  test('ordinary fallback lists candidates without following links', () {
    project();
    write(root, 'assets/Icon.png', notSquare);
    write(root, 'bin/Release/net10.0/assets/icon.png', art);
    final flags = <bool>[];
    final issue = observed(p.join(root.path, 'bin', 'Release'), flags);
    expect(flags, [false]);
    expect(issue, isNull);
  });

  for (final nearSource in [false, true]) {
    test(
      'a later unselected TFM junction does not veto the icon: near=$nearSource',
      () {
        project();
        if (nearSource) write(root, 'assets/Icon.png', notSquare);
        write(root, 'bin/Release/net10.0/assets/icon.png', art);
        final target = Directory(p.join(temp.path, 'unused-output'))
          ..createSync();
        junction(p.join(root.path, 'bin', 'Release', 'zzz-net99.0'), target);
        final flags = <bool>[];
        final issue = observed(p.join(root.path, 'bin', 'Release'), flags);
        expect(flags, [false]);
        expect(issue, isNull);
      },
    );
  }

  test(
    'a selected TFM junction is still refused before an ordinary sibling',
    () {
      project();
      write(root, 'bin/Release/net10.0/assets/icon.png', art);
      final target = Directory(p.join(temp.path, 'linked-output'))
        ..createSync();
      write(target, 'assets/icon.png', art);
      junction(p.join(root.path, 'bin', 'Release', 'aaa-net9.0'), target);
      final flags = <bool>[];
      final issue = observed(p.join(root.path, 'bin', 'Release'), flags);
      expect(flags, [false]);
      expect(
        issue?.message,
        packageIconWarning(packageIconLinkMessage('assets/icon.png')),
      );
    },
  );

  test('the selected ordinary output keeps its header diagnostic', () {
    project();
    write(root, 'bin/Release/net10.0/assets/icon.png', notSquare);
    final target = Directory(p.join(temp.path, 'unused-output'))..createSync();
    write(target, 'assets/icon.png', art);
    junction(p.join(root.path, 'bin', 'Release', 'zzz-net99.0'), target);
    final flags = <bool>[];
    final issue = observed(p.join(root.path, 'bin', 'Release'), flags);
    expect(flags, [false]);
    expect(
      issue?.message,
      packageIconWarning('The icon must be square; it is 300 × 200.'),
    );
  });
}
