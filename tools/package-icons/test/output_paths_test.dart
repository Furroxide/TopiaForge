import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:package_icons/package_icons.dart';
import 'package:package_icons/src/output_paths.dart';

void main() {
  late Directory root;
  late List<File> files;

  setUp(() {
    root = Directory.systemTemp.createTempSync('package-icons-paths-');
    files = [
      for (final icon in packageIcons)
        File('${root.path}/${icon.repositoryPath}')
          ..parent.createSync(recursive: true)
          ..writeAsBytesSync([1, 2, 3]),
    ];
  });
  tearDown(() => root.deleteSync(recursive: true));

  test('rejects every package output by absolute and dotted paths', () {
    for (final file in files) {
      for (final sheet in [
        file.absolute,
        File('${file.parent.path}/./unused/../icon.png'),
      ]) {
        expect(() => checkContactSheetPath(sheet, files), throwsArgumentError);
      }
    }
  });

  test('rejects a package output relative to the working directory', () {
    final previous = Directory.current;
    try {
      Directory.current = root;
      for (final icon in packageIcons) {
        expect(
          () => checkContactSheetPath(File(icon.repositoryPath), files),
          throwsArgumentError,
        );
      }
    } finally {
      Directory.current = previous;
    }
  });

  test('keeps new and existing distinct absolute destinations available', () {
    for (final sheet in [
      File('${root.path}/new/nested/sheet.png'),
      File('${root.path}/preview.png')..writeAsBytesSync([4]),
      File('${files.first.parent.path}/sheet.png'),
    ]) {
      checkContactSheetPath(sheet, files);
    }
    expect(Directory('${root.path}/new').existsSync(), isFalse);
    expect(File('${root.path}/preview.png').readAsBytesSync(), [4]);
    for (final file in files) {
      expect(file.readAsBytesSync(), [1, 2, 3]);
    }
  });

  test('keeps distinct relative destinations available', () {
    final previous = Directory.current;
    try {
      Directory.current = root;
      checkContactSheetPath(File('new/nested/sheet.png'), files);
      expect(Directory('new').existsSync(), isFalse);
    } finally {
      Directory.current = previous;
    }
  });

  test('rejects an alias through a linked directory, including a new icon', () {
    final alias = '${root.path}/alias';
    if (Platform.isWindows) {
      _windowsLink('/J', alias, files.first.parent.path);
    } else {
      Link(alias).createSync(files.first.parent.path);
    }
    try {
      expect(
        () => checkContactSheetPath(File('$alias/icon.png'), files),
        throwsArgumentError,
      );
      files.first.deleteSync();
      expect(
        () => checkContactSheetPath(File('$alias/icon.png'), files),
        throwsArgumentError,
      );
      checkContactSheetPath(File('$alias/sheet.png'), files);
    } finally {
      Link(alias).deleteSync();
    }
  });

  test('rejects a linked file', () {
    final alias = Link('${root.path}/alias.png');
    // Windows directory junctions and hard links are covered without requiring
    // symbolic-link privileges. File symbolic links use the same identity check.
    alias.createSync(files.first.path);
    expect(
      () => checkContactSheetPath(File(alias.path), files),
      throwsArgumentError,
    );
  }, skip: Platform.isWindows);

  test('rejects a Windows hard-link alias', () {
    final alias = File('${root.path}/alias.png');
    _windowsLink('/H', alias.path, files.last.path);
    expect(FileSystemEntity.identicalSync(alias.path, files.last.path), isTrue);
    expect(() => checkContactSheetPath(alias, files), throwsArgumentError);
  }, skip: !Platform.isWindows);

  test('rejects Windows case aliases', () {
    for (final file in files) {
      expect(
        () => checkContactSheetPath(File(file.path.toUpperCase()), files),
        throwsArgumentError,
      );
    }
  }, skip: !Platform.isWindows);
}

void _windowsLink(String kind, String alias, String target) {
  final result = Process.runSync('cmd.exe', [
    '/d',
    '/c',
    'mklink',
    kind,
    File(alias).absolute.uri.toFilePath(),
    File(target).absolute.uri.toFilePath(),
  ]);
  expect(
    result.exitCode,
    0,
    reason: 'The filesystem alias fixture must exist.',
  );
}
