import 'dart:io';

import 'package:launcher_data/launcher_data.dart';
import 'package:path/path.dart' as p;
import 'package:test/test.dart';

void main() {
  late Directory temp;
  late Directory root;
  late Directory output;
  final links = <Link>[];

  setUp(() {
    temp = Directory.systemTemp.createTempSync('icon-lookup-');
    root = Directory(p.join(temp.path, 'project'))..createSync();
    output = Directory(p.join(root.path, 'bin', 'Release', 'net10.0'));
  });
  tearDown(() {
    for (final link in links.reversed) {
      link.deleteSync();
    }
    links.clear();
    temp.deleteSync(recursive: true);
  });

  File write(Directory base, String name) => File(p.join(base.path, name))
    ..createSync(recursive: true)
    ..writeAsStringSync('dummy');

  void junction(String path, Directory target) {
    Directory(p.dirname(path)).createSync(recursive: true);
    if (Platform.isWindows) {
      final result = Process.runSync('cmd.exe', [
        '/d',
        '/c',
        'mklink',
        '/J',
        path,
        target.path,
      ]);
      expect(result.exitCode, 0, reason: 'Temporary junction creation failed.');
    } else {
      Link(path).createSync(target.path);
    }
    links.add(Link(path));
  }

  PackageIconFile find() =>
      PackageIconFile.inProject(root, 'icon.png', buildOutput: output);

  test('an exact source name wins over a near build-output name', () {
    final exact = write(root, 'icon.png');
    write(output, 'Icon.png');
    expect(find().file?.path, exact.path);
  });

  test('an exact build-output name wins over a near source name', () {
    write(root, 'Icon.png');
    final exact = write(output, 'icon.png');
    expect(find().file?.path, exact.path);
  });

  test(
    'a variant is reported only when neither location has an exact name',
    () {
      write(root, 'Icon.png');
      output.createSync(recursive: true);
      expect(find().nearPath, 'Icon.png');
    },
  );

  test('ordinary build-output ancestors inside the project are accepted', () {
    final exact = write(output, 'icon.png');
    expect(find().file?.path, exact.path);
    expect(find().blocked, isFalse);
  });

  test('a bin junction outside the project is refused before icon lookup', () {
    final target = Directory(p.join(temp.path, 'dummy-output'))..createSync();
    write(target, p.join('Release', 'net10.0', 'icon.png'));
    junction(p.join(root.path, 'bin'), target);
    expect(find().blocked, isTrue);
    expect(find().file, isNull);
  });

  test('a junction inside the project is refused even without an escape', () {
    final target = Directory(p.join(root.path, 'dummy-output'))..createSync();
    write(target, p.join('Release', 'net10.0', 'icon.png'));
    junction(p.join(root.path, 'bin'), target);
    expect(find().blocked, isTrue);
  });

  test('a junction at the output directory itself is refused', () {
    final target = Directory(p.join(temp.path, 'dummy-output'))..createSync();
    write(target, 'icon.png');
    junction(output.path, target);
    expect(find().blocked, isTrue);
  });

  test('a junction between bin and the output directory is refused', () {
    final target = Directory(p.join(temp.path, 'dummy-output'))..createSync();
    write(target, p.join('net10.0', 'icon.png'));
    junction(p.join(root.path, 'bin', 'Release'), target);
    expect(find().blocked, isTrue);
  });

  test('a lexical build-output escape is refused', () {
    output = Directory(p.join(root.path, '..', 'dummy-output'));
    write(output, 'icon.png');
    expect(find().blocked, isTrue);
  });

  test(
    'a non-directory on the exact source path remains a separate problem',
    () {
      write(root, 'art');
      write(output, p.join('art', 'icon.png'));
      expect(
        PackageIconFile.inProject(
          root,
          'art/icon.png',
          buildOutput: output,
        ).blocked,
        isTrue,
      );
    },
  );
}
