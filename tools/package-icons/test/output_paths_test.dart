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

  test('rejects dangling file links to missing package icons', () {
    final missing = files.last..deleteSync();
    final relativeTarget = packageIcons.last.repositoryPath;
    for (final target in [missing.path, relativeTarget]) {
      final alias = Link('${root.path}/preview.png');
      if (!_createFileLink(alias, target)) return;
      try {
        expect(alias.existsSync(), isTrue);
        expect(File(alias.path).existsSync(), isFalse);
        expect(
          () => checkContactSheetPath(File(alias.path), files),
          throwsArgumentError,
        );
        expect(missing.existsSync(), isFalse);
        for (final file in files.take(files.length - 1)) {
          expect(file.readAsBytesSync(), [1, 2, 3]);
        }
      } finally {
        alias.deleteSync();
      }
    }
  });

  test('rejects a dangling preview link whose target parent is missing', () {
    final alias = Link('${root.path}/preview.png');
    if (!_createFileLink(alias, 'new/nested/sheet.png')) return;
    expect(
      () => checkContactSheetPath(File(alias.path), files),
      throwsArgumentError,
    );
    expect(Directory('${root.path}/new').existsSync(), isFalse);
    expect(alias.existsSync(), isTrue);
    for (final file in files) {
      expect(file.readAsBytesSync(), [1, 2, 3]);
    }
  });

  test('writes a dangling preview link when its target parent exists', () {
    final target = File('${root.path}/preview-output/sheet.png');
    target.parent.createSync();
    final alias = Link('${root.path}/preview.png');
    if (!_createFileLink(alias, 'preview-output/sheet.png')) return;
    checkContactSheetPath(File(alias.path), files);
    File(alias.path)
      ..parent.createSync(recursive: true)
      ..writeAsBytesSync([4]);
    expect(target.readAsBytesSync(), [4]);
    expect(
      File(alias.path).resolveSymbolicLinksSync(),
      target.resolveSymbolicLinksSync(),
    );
  });

  test('preserves Unicode spelling for a dangling preview target parent', () {
    for (final name in ['\u0130konlar', '\u212Adraw', '\u03f4umbnails']) {
      final target = File('${root.path}/$name/sheet.png');
      target.parent.createSync();
      final alias = Link('${root.path}/preview-$name.png');
      if (!_createFileLink(alias, target.path)) return;
      checkContactSheetPath(File(alias.path), files);
      File(alias.path)
        ..parent.createSync(recursive: true)
        ..writeAsBytesSync([4]);
      expect(target.readAsBytesSync(), [4]);
      expect(
        File(alias.path).resolveSymbolicLinksSync(),
        target.resolveSymbolicLinksSync(),
      );
    }
    for (final file in files) {
      expect(file.readAsBytesSync(), [1, 2, 3]);
    }
  });

  test('bounds a file link loop before any output is written', () {
    final a = Link('${root.path}/a.png');
    if (!_createFileLink(a, 'b.png')) return;
    if (!_createFileLink(Link('${root.path}/b.png'), 'a.png')) return;
    expect(
      () => checkContactSheetPath(File(a.path), files),
      throwsA(isA<FileSystemException>()),
    );
    for (final file in files) {
      expect(file.readAsBytesSync(), [1, 2, 3]);
    }
  });

  test(
    'rejects missing Windows outputs with trailing dots or spaces',
    () {
      for (final file in files) {
        file.deleteSync();
        for (final suffix in ['.', ' ', '. ', ' .', '...  ']) {
          expect(
            () => checkContactSheetPath(File('${file.path}$suffix'), files),
            throwsArgumentError,
          );
        }
        checkContactSheetPath(File('${file.path}.preview. '), files);
        expect(file.existsSync(), isFalse);
      }
    },
    skip: !Platform.isWindows,
  );

  test(
    'rejects a Windows namespace spelling of a missing package output',
    () {
      final missing = files.last..deleteSync();
      final verbatim = File('\\\\?\\${missing.absolute.uri.toFilePath()}.');
      expect(() => checkContactSheetPath(verbatim, files), throwsArgumentError);
      expect(missing.existsSync(), isFalse);
    },
    skip: !Platform.isWindows,
  );

  test(
    'keeps non-Windows trailing-dot and space filenames distinct',
    () {
      final missing = files.last..deleteSync();
      checkContactSheetPath(File('${missing.path}.'), files);
      checkContactSheetPath(File('${missing.path} '), files);
      expect(missing.existsSync(), isFalse);
    },
    skip: Platform.isWindows,
  );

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

  test(
    'follows a linked directory before POSIX parent traversal',
    () {
      final missing = files.last..deleteSync();
      final nested = Directory('${missing.parent.path}/nested')..createSync();
      final view = Directory('${root.path}/view')..createSync();
      final link = Link('${view.path}/link')..createSync(nested.path);
      final sheet = File('${link.path}/../icon.png');
      // Prove the native path reaches the physical parent, then restore absence.
      sheet.writeAsBytesSync([4]);
      expect(missing.readAsBytesSync(), [4]);
      expect(File('${view.path}/icon.png').existsSync(), isFalse);
      missing.deleteSync();
      expect(() => checkContactSheetPath(sheet, files), throwsArgumentError);
      expect(missing.existsSync(), isFalse);
      for (final file in files.take(files.length - 1)) {
        expect(file.readAsBytesSync(), [1, 2, 3]);
      }
    },
    skip: Platform.isWindows,
  );

  test(
    'keeps lexical Windows parent traversal through a junction distinct',
    () {
      final missing = files.last..deleteSync();
      final nested = Directory('${missing.parent.path}/nested')..createSync();
      final view = Directory('${root.path}/view')..createSync();
      final link = '${view.path}/link';
      _windowsLink('/J', link, nested.path);
      try {
        final sheet = File('$link/../icon.png');
        checkContactSheetPath(sheet, files);
        sheet.writeAsBytesSync([4]);
        expect(File('${view.path}/icon.png').readAsBytesSync(), [4]);
        expect(missing.existsSync(), isFalse);
      } finally {
        Link(link).deleteSync();
      }
    },
    skip: !Platform.isWindows,
  );
}

bool _createFileLink(Link alias, String target) {
  try {
    alias.createSync(_nativeLinkTarget(target));
    return true;
  } on FileSystemException catch (error) {
    final code = error.osError?.errorCode;
    if (Platform.isWindows && (code == 1314 || code == 50)) {
      markTestSkipped(
        'File symbolic links are not available on this filesystem.',
      );
      return false;
    }
    rethrow;
  }
}

String _nativeLinkTarget(String target) =>
    Platform.isWindows ? target.replaceAll('/', r'\') : target;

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
