import 'dart:convert';

final class PackageMonogramColors {
  const PackageMonogramColors(this.tileArgb, this.letterArgb);
  final int tileArgb;
  final int letterArgb;
}

/// A font-independent fallback shared by the launcher and the game.
final class PackageMonogram {
  const PackageMonogram._(this.letter, this.paletteIndex);

  static const List<PackageMonogramColors> palette = [
    PackageMonogramColors(0xFFFF7A11, 0xFF2D3748),
    PackageMonogramColors(0xFF0F6A70, 0xFFFFFFFF),
    PackageMonogramColors(0xFFB9446C, 0xFFFFFFFF),
    PackageMonogramColors(0xFF2D3748, 0xFFF5F1E8),
  ];

  factory PackageMonogram.of({
    required String displayName,
    required String packageId,
  }) {
    String? letter;
    for (final point in displayName.runes) {
      if (_whiteSpace(point)) continue;
      if (point > 0x7F) break;
      letter = _letter(point);
      if (letter != null) break;
    }
    if (letter == null) {
      for (final segment in packageId.split('.').reversed) {
        for (final point in segment.runes) {
          letter = _letter(point);
          if (letter != null) break;
        }
        if (letter != null) break;
      }
    }
    final folded = String.fromCharCodes([
      for (final point in packageId.runes)
        point >= 0x41 && point <= 0x5A ? point + 0x20 : point,
    ]);
    var hash = 0x811C9DC5;
    for (final byte in utf8.encode(folded)) {
      hash = ((hash ^ byte) * 0x01000193) & 0xFFFFFFFF;
    }
    return PackageMonogram._(letter ?? '?', hash % palette.length);
  }

  final String letter;
  final int paletteIndex;
  PackageMonogramColors get colors => palette[paletteIndex];
}

String? _letter(int point) {
  if (point >= 0x61 && point <= 0x7A) point -= 0x20;
  return (point >= 0x41 && point <= 0x5A) || (point >= 0x30 && point <= 0x39)
      ? String.fromCharCode(point)
      : null;
}

bool _whiteSpace(int point) =>
    (point >= 0x09 && point <= 0x0D) ||
    (point >= 0x2000 && point <= 0x200A) ||
    const {
      0x20,
      0x85,
      0xA0,
      0x1680,
      0x2028,
      0x2029,
      0x202F,
      0x205F,
      0x3000,
      0xFEFF,
    }.contains(point);
