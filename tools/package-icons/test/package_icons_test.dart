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
        final committed = await _checkedPixels(shipped.readAsBytesSync());
        expect(
          _differingPixels(drawn, committed),
          lessThan(iconSide * iconSide ~/ 1000),
          reason:
              '${icon.repositoryPath} is out of date. Run '
              '`flutter test tool/render_icons_test.dart` and commit the result.',
        );
      });
    }

    test('rejects oversized shipped bytes even when pixels match', () async {
      final original = File(
        '${_repositoryRoot().path}/${packageIcons.last.repositoryPath}',
      ).readAsBytesSync();
      final oversized = _withPaddingChunk(original, iconByteLimit + 1);
      expect(oversized, hasLength(iconByteLimit + 1));
      expect(await _pixels(oversized), orderedEquals(await _pixels(original)));
      expect(
        () => _checkedPixels(oversized),
        throwsA(
          isA<FormatException>().having(
            (e) => e.message,
            'message',
            'The file is 262145 bytes, over the 262144 limit.',
          ),
        ),
      );
    });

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
      for (final bytes in [
        Uint8List(0),
        Uint8List(7),
        Uint8List(10),
        Uint8List.fromList(header().take(7).toList()),
        Uint8List.fromList([0, ...header().skip(1).take(7)]),
      ]) {
        expect(
          () => checkIconContract(bytes),
          throwsA(
            isA<FormatException>().having(
              (e) => e.message,
              'message',
              'The file does not start with the PNG signature.',
            ),
          ),
        );
      }
      for (final length in [8, 10, 32]) {
        expect(
          () => checkIconContract(Uint8List.sublistView(header(), 0, length)),
          throwsA(
            isA<FormatException>().having(
              (e) => e.message,
              'message',
              'The file is shorter than a PNG header.',
            ),
          ),
        );
      }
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

Future<Uint8List> _checkedPixels(Uint8List png) {
  checkIconContract(png);
  return _pixels(png);
}

/// Adds a CRC-valid ancillary chunk before IEND without touching image data.
Uint8List _withPaddingChunk(Uint8List png, int byteCount) {
  final dataLength = byteCount - png.length - 12;
  if (dataLength < 8) throw ArgumentError('The padding chunk needs a keyword.');
  final chunk = Uint8List(dataLength + 12);
  final view = ByteData.sublistView(chunk)..setUint32(0, dataLength);
  chunk.setAll(4, 'tEXt'.codeUnits);
  chunk.setAll(8, 'padding'.codeUnits);
  chunk.fillRange(16, 8 + dataLength, 32);
  var crc = 0xffffffff;
  for (var i = 4; i < 8 + dataLength; i++) {
    crc ^= chunk[i];
    for (var bit = 0; bit < 8; bit++) {
      crc = (crc >>> 1) ^ ((crc & 1) == 1 ? 0xedb88320 : 0);
    }
  }
  view.setUint32(8 + dataLength, crc ^ 0xffffffff);
  return Uint8List.fromList([
    ...png.take(png.length - 12),
    ...chunk,
    ...png.skip(png.length - 12),
  ]);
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
