import 'dart:io';
import 'dart:typed_data';
import 'dart:ui' as ui;

import 'package:flutter_test/flutter_test.dart';
import 'package:package_icons/package_icons.dart';

/// Normal runs render in memory and write nothing. `tool/render_icons_test.dart`
/// is the entry point that writes the PNG files.
void main() {
  group('every first-party icon', () {
    for (final icon in packageIcons) {
      test(
        '${icon.package} renders within the package icon contract',
        () async {
          final bytes = await renderPng(icon.painter);
          final header = checkIconContract(bytes);
          expect(header.width, iconSide);
          expect(header.height, iconSide);
          expect(header.byteCount, lessThanOrEqualTo(iconByteLimit));
        },
      );

      test('${icon.package} ships what its painter draws', () async {
        final shipped = File(
          '${_repositoryRoot().path}/${icon.repositoryPath}',
        );
        expect(
          shipped.existsSync(),
          isTrue,
          reason: 'Run `flutter test tool/render_icons_test.dart` to write it.',
        );
        final drawn = await _pixels(await renderPng(icon.painter));
        final committed = await _pixels(shipped.readAsBytesSync());
        expect(
          _differingPixels(drawn, committed),
          lessThan(iconSide * iconSide ~/ 1000),
          reason:
              '${icon.repositoryPath} is out of date. Run '
              '`flutter test tool/render_icons_test.dart` and commit the result.',
        );
      });
    }

    test('each lives at its own assets/icon.png', () {
      final paths = {for (final icon in packageIcons) icon.repositoryPath};
      expect(paths, hasLength(packageIcons.length));
      for (final path in paths) {
        expect(
          path,
          matches(RegExp(r'^mods/TopiaForge\.[A-Za-z]+/assets/icon\.png$')),
        );
      }
    });
  });

  group('the contract check', () {
    Uint8List header({
      int width = 256,
      int height = 256,
      String type = 'IHDR',
      int length = 13,
    }) {
      final bytes = Uint8List(64);
      bytes.setAll(0, [137, 80, 78, 71, 13, 10, 26, 10]);
      final view = ByteData.sublistView(bytes);
      view.setUint32(8, length);
      bytes.setAll(12, type.codeUnits);
      view.setUint32(16, width);
      view.setUint32(20, height);
      return bytes;
    }

    test('accepts a square header from 128 to 512', () {
      expect(checkIconContract(header(width: 128, height: 128)).width, 128);
      expect(checkIconContract(header(width: 512, height: 512)).width, 512);
    });

    test('names the first rule a file breaks', () {
      expect(() => checkIconContract(Uint8List(10)), throwsFormatException);
      expect(
        () => checkIconContract(Uint8List.fromList([0, ...header().skip(1)])),
        throwsA(
          isA<FormatException>().having(
            (e) => e.message,
            'message',
            contains('signature'),
          ),
        ),
      );
      expect(
        () => checkIconContract(header(type: 'tEXt')),
        throwsA(
          isA<FormatException>().having(
            (e) => e.message,
            'message',
            contains('IHDR'),
          ),
        ),
      );
      expect(
        () => checkIconContract(header(width: 256, height: 255)),
        throwsA(
          isA<FormatException>().having(
            (e) => e.message,
            'message',
            contains('square'),
          ),
        ),
      );
      expect(
        () => checkIconContract(header(width: 1024, height: 1024)),
        throwsA(
          isA<FormatException>().having(
            (e) => e.message,
            'message',
            contains('512'),
          ),
        ),
      );
      expect(
        () => checkIconContract(header(width: 64, height: 64)),
        throwsA(
          isA<FormatException>().having(
            (e) => e.message,
            'message',
            contains('128'),
          ),
        ),
      );
      final heavy = Uint8List(iconByteLimit + 1)..setAll(0, header());
      expect(
        () => checkIconContract(heavy),
        throwsA(
          isA<FormatException>().having(
            (e) => e.message,
            'message',
            contains('bytes'),
          ),
        ),
      );
    });
  });
}

/// The repository root, found from this package's folder.
Directory _repositoryRoot() {
  var directory = Directory.current.absolute;
  while (!File('${directory.path}/TopiaForge.slnx').existsSync()) {
    final parent = directory.parent;
    if (parent.path == directory.path) {
      throw StateError('Run the tests from inside the TopiaForge repository.');
    }
    directory = parent;
  }
  return directory;
}

Future<Uint8List> _pixels(Uint8List png) async {
  final codec = await ui.instantiateImageCodec(png);
  final frame = await codec.getNextFrame();
  codec.dispose();
  final data = await frame.image.toByteData();
  frame.image.dispose();
  return data!.buffer.asUint8List();
}

/// Pixels whose channels differ by more than a rounding step. Anti-aliasing
/// can move by one step between engines; a changed drawing moves far more.
int _differingPixels(Uint8List a, Uint8List b) {
  if (a.length != b.length) return a.length;
  var count = 0;
  for (var i = 0; i < a.length; i += 4) {
    for (var c = 0; c < 4; c++) {
      if ((a[i + c] - b[i + c]).abs() > 2) {
        count++;
        break;
      }
    }
  }
  return count;
}
