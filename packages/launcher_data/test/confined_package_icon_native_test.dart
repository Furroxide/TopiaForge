import 'dart:io';
import 'dart:ffi';

import 'package:launcher_data/src/confined_package_icon.dart';
import 'package:launcher_data/src/package_icon_file.dart';
import 'package:launcher_domain/launcher_domain.dart';
import 'package:path/path.dart' as p;
import 'package:test/test.dart';

void main() {
  late Directory root;
  setUp(() {
    root = Directory.systemTemp.createTempSync('confined-icon-');
    Directory(p.join(root.path, 'assets')).createSync();
    File(
      '../../tests/fixtures/package-icons/valid-128.png',
    ).copySync(p.join(root.path, 'assets', 'icon.png'));
  });
  tearDown(() => root.deleteSync(recursive: true));

  test(
    'Windows icon handles permit ordinary rename access',
    () {
      final library = DynamicLibrary.open('kernel32.dll');
      final create = library
          .lookupFunction<
            Pointer<Void> Function(
              Pointer<Uint16>,
              Uint32,
              Uint32,
              Pointer<Void>,
              Uint32,
              Uint32,
              Pointer<Void>,
            ),
            Pointer<Void> Function(
              Pointer<Uint16>,
              int,
              int,
              Pointer<Void>,
              int,
              int,
              Pointer<Void>,
            )
          >('CreateFileW');
      final close = library
          .lookupFunction<
            Int32 Function(Pointer<Void>),
            int Function(Pointer<Void>)
          >('CloseHandle');
      final getError = library
          .lookupFunction<Uint32 Function(), int Function()>('GetLastError');
      final heap = library
          .lookupFunction<Pointer<Void> Function(), Pointer<Void> Function()>(
            'GetProcessHeap',
          )();
      final alloc = library
          .lookupFunction<
            Pointer<Void> Function(Pointer<Void>, Uint32, UintPtr),
            Pointer<Void> Function(Pointer<Void>, int, int)
          >('HeapAlloc');
      final free = library
          .lookupFunction<
            Int32 Function(Pointer<Void>, Uint32, Pointer<Void>),
            int Function(Pointer<Void>, int, Pointer<Void>)
          >('HeapFree');
      final paths = [
        root.path,
        p.join(root.path, 'assets'),
        p.join(root.path, 'assets', 'icon.png'),
      ];
      void requestRenameAccess(String path) {
        final text = alloc(heap, 8, (path.length + 1) * 2).cast<Uint16>();
        expect(text, isNot(nullptr));
        text.asTypedList(path.length).setAll(0, path.codeUnits);
        try {
          // Request DELETE access only; no rename or deletion is performed.
          final handle = create(
            text,
            0x10000,
            7,
            nullptr,
            3,
            0x02200000,
            nullptr,
          );
          final error = getError();
          expect(
            handle.address,
            isNot(-1),
            reason: 'rename access error $error',
          );
          expect(handle.address, isNot(0xffffffffffffffff));
          if (handle.address != -1 && handle.address != 0xffffffffffffffff) {
            close(handle);
          }
        } finally {
          free(heap, 0, text.cast());
        }
      }

      for (final path in paths) {
        requestRenameAccess(path);
      }
      var visited = 0;
      final result = readConfinedPackageIcon(
        root.path,
        'assets/icon.png',
        onOpened: (_) {
          requestRenameAccess(paths[visited++]);
        },
      );
      expect(result.image?.side, 128);
      expect(visited, 3);
      for (final path in paths) {
        requestRenameAccess(path);
      }
    },
    skip: !Platform.isWindows,
  );
  test('native capability reads an ordinary nested icon in a worker', () async {
    final future = readInstalledPackageIcon(root.path, 'assets/icon.png');
    var completed = false;
    future.then((_) => completed = true);
    expect(completed, isFalse);
    expect((await future).image?.side, 128);
    // On Windows a leaked read capability prevents deletion/renaming.
    Directory(
      p.join(root.path, 'assets'),
    ).renameSync(p.join(root.path, 'moved'));
  });
  test(
    'native enumeration preserves ordinal case and unicode spelling',
    () async {
      expect(
        (await readInstalledPackageIcon(root.path, 'Assets/icon.png')).problem,
        packageIconNameMessage('Assets/icon.png', 'assets/icon.png'),
      );
      File(
        p.join(root.path, 'assets', 'icon.png'),
      ).renameSync(p.join(root.path, 'assets', 'café.png'));
      final actual = p.basename(
        Directory(p.join(root.path, 'assets')).listSync().single.path,
      );
      final near = actual == 'café.png' ? 'cafe\u0301.png' : 'café.png';
      expect(
        (await readInstalledPackageIcon(
          root.path,
          'assets/$actual',
        )).image?.side,
        128,
      );
      expect(
        (await readInstalledPackageIcon(root.path, 'assets/$near')).image,
        isNull,
      );
    },
  );
  test('native reader handles missing and non-file entries', () async {
    expect(
      (await readInstalledPackageIcon(root.path, 'missing.png')).problem,
      PackageIcon.missingMessage('missing.png'),
    );
    expect((await readInstalledPackageIcon(root.path, 'assets')).image, isNull);
    expect(
      (await readInstalledPackageIcon(
        p.join(root.path, 'missing'),
        'icon.png',
      )).problem,
      PackageIcon.missingMessage('icon.png'),
    );
    expect(
      (await readInstalledPackageIcon(
        p.join(root.path, 'assets', 'icon.png'),
        'icon.png',
      )).image,
      isNull,
    );
  });
  test(
    'fresh workers consistently classify a missing package root',
    () async {
      for (var round = 0; round < 8; round++) {
        final results = await Future.wait([
          for (var index = 0; index < 8; index++)
            readInstalledPackageIcon(
              p.join(root.path, 'missing-$round-$index'),
              'icon.png',
            ),
        ]);
        for (final result in results) {
          expect(result.image, isNull);
          expect(result.problem, PackageIcon.missingMessage('icon.png'));
        }
      }
    },
    skip: !Platform.isWindows,
  );
  test('Windows root admission is case insensitive', () async {
    expect(
      (await readInstalledPackageIcon(
        root.path.toUpperCase(),
        'assets/icon.png',
      )).image?.side,
      128,
    );
  }, skip: !Platform.isWindows);
  test(
    'trusted ancestors above the admitted root may be ordinary links',
    () async {
      final package = Directory(p.join(root.path, 'assets', 'package'))
        ..createSync();
      File(
        p.join(root.path, 'assets', 'icon.png'),
      ).copySync(p.join(package.path, 'icon.png'));
      final alias = Link(p.join(root.path, 'ancestor'));
      try {
        alias.createSync(p.join(root.path, 'assets'));
      } on FileSystemException catch (error) {
        markTestSkipped(
          'Symbolic link creation is unavailable (${error.osError?.errorCode}).',
        );
        return;
      }
      expect(
        (await readInstalledPackageIcon(
          p.join(alias.path, 'package'),
          'icon.png',
        )).image?.side,
        128,
      );
    },
    skip: !Platform.isWindows,
  );
  for (final fixture in [
    'too-many-bytes.png',
    'too-large-1024.png',
    'jpeg.jpg',
  ]) {
    test('native reader rejects $fixture', () async {
      final file = File('../../tests/fixtures/package-icons/$fixture');
      if (!file.existsSync()) fail('Missing shared fixture $fixture');
      file.copySync(p.join(root.path, 'assets', 'icon.png'));
      expect(
        (await readInstalledPackageIcon(root.path, 'assets/icon.png')).image,
        isNull,
      );
    });
  }
  for (final target in ['root', 'directory', 'file']) {
    test('native reader rejects an ordinary $target symbolic link', () async {
      final link = Link(p.join(root.path, 'alias'));
      final destination = target == 'file'
          ? p.join(root.path, 'assets', 'icon.png')
          : p.join(root.path, 'assets');
      // Fixtures only reference ordinary content in this temporary directory.
      // CI enables symbolic links; lack of support is a visible skip locally.
      try {
        link.createSync(destination);
      } on FileSystemException catch (error) {
        markTestSkipped(
          'Symbolic link creation is unavailable (${error.osError?.errorCode}).',
        );
        return;
      }
      final result = target == 'root'
          ? await readInstalledPackageIcon(link.path, 'icon.png')
          : await readInstalledPackageIcon(
              root.path,
              target == 'file' ? 'alias' : 'alias/icon.png',
            );
      expect(result.image, isNull);
      expect(result.problem, contains('link'));
    });
  }
  test(
    'Windows extended local root keeps the native capability route',
    () async {
      expect(
        (await readInstalledPackageIcon(
          '\\\\?\\${root.path}',
          'assets/icon.png',
        )).image?.side,
        128,
      );
    },
    skip: !Platform.isWindows,
  );
}
