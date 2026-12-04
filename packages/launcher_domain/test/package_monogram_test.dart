import 'dart:convert';
import 'dart:io';

import 'package:launcher_domain/launcher_domain.dart';
import 'package:test/test.dart';

void main() {
  final document =
      jsonDecode(
            File(
              '../../tests/fixtures/package-icons/monograms.json',
            ).readAsStringSync(),
          )
          as Map<String, dynamic>;
  test('the shared palette and all 18 cases remain versioned', () {
    expect(document['schemaVersion'], 1);
    expect(document['cases'], hasLength(18));
    final palette = document['palette'] as List;
    expect(PackageMonogram.palette, hasLength(palette.length));
    for (final (index, pair) in palette.indexed) {
      int argb(String value) => int.parse('FF${value.substring(1)}', radix: 16);
      expect(PackageMonogram.palette[index].tileArgb, argb(pair['tile']));
      expect(PackageMonogram.palette[index].letterArgb, argb(pair['letter']));
    }
  });
  for (final item in document['cases'] as List) {
    test('shared monogram ${item['id']}', () {
      final monogram = PackageMonogram.of(
        displayName: item['displayName'] as String,
        packageId: item['packageId'] as String,
      );
      expect(monogram.letter, item['letter']);
      expect(monogram.paletteIndex, item['paletteIndex']);
      expect(
        monogram.colors,
        same(PackageMonogram.palette[monogram.paletteIndex]),
      );
    });
  }
  test('every specified whitespace code point is skipped', () {
    for (final point in [
      for (var i = 9; i <= 13; i++) i,
      0x20,
      0x85,
      0xA0,
      0x1680,
      for (var i = 0x2000; i <= 0x200A; i++) i,
      0x2028,
      0x2029,
      0x202F,
      0x205F,
      0x3000,
      0xFEFF,
    ]) {
      expect(
        PackageMonogram.of(
          displayName: '${String.fromCharCode(point)}!a',
          packageId: 'example.z',
        ).letter,
        'A',
        reason: point.toRadixString(16),
      );
    }
  });
  test('ASCII punctuation is skipped but a non-ASCII point stops the name', () {
    expect(
      PackageMonogram.of(displayName: '🧟 Z', packageId: 'example.9').letter,
      '9',
    );
    expect(PackageMonogram.of(displayName: '', packageId: '.---.').letter, '?');
    expect(
      PackageMonogram.of(
        displayName: '\u200B Z',
        packageId: 'example.9',
      ).letter,
      '9',
    );
  });
}
