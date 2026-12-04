import 'dart:io';
import 'dart:typed_data';

import 'package:launcher_domain/launcher_domain.dart';
import 'package:test/test.dart';

void main() {
  Uint8List fixture(String name) =>
      File('../../tests/fixtures/package-icons/$name').readAsBytesSync();
  test('valid bytes are owned and unmodifiable', () {
    final bytes = fixture('valid-128.png');
    final image = PackageIconImage.tryFrom(bytes)!;
    expect(image.side, 128);
    expect(image.bytes, bytes);
    bytes[0] = 0;
    expect(image.bytes[0], 0x89);
    expect(() => image.bytes[0] = 0, throwsUnsupportedError);
    expect(
      () => image.bytes.buffer.asUint8List()[0] = 0,
      throwsUnsupportedError,
    );
  });
  for (final name in [
    'jpeg.jpg',
    'truncated-header.png',
    'first-chunk-text.png',
    'not-square-300x200.png',
    'too-small-64.png',
    'too-large-1024.png',
    'too-many-bytes.png',
  ]) {
    test(
      'rejects $name',
      () => expect(PackageIconImage.tryFrom(fixture(name)), isNull),
    );
  }
  test('a valid header still leaves decoding to the host', () {
    expect(
      PackageIconImage.tryFrom(fixture('valid-512.png').sublist(0, 33))?.side,
      512,
    );
  });
}
