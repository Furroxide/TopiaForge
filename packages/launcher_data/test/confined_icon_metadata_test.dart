import 'dart:typed_data';

import 'package:launcher_data/src/confined_package_icon.dart';
import 'package:test/test.dart';

void main() {
  test('DOS roots convert only to their corresponding NT device path', () {
    final cases = {
      r'C:\Packages\Kit': r'\??\C:\Packages\Kit',
      'C:/Packages/Kit': r'\??\C:\Packages\Kit',
      r'\\?\C:\Packages\Kit': r'\??\C:\Packages\Kit',
      r'\\server\share\Kit': r'\??\UNC\server\share\Kit',
      r'\\?\UNC\server\share\Kit': r'\??\UNC\server\share\Kit',
      r'\\?\unc\server\share\Kit': r'\??\UNC\server\share\Kit',
    };
    for (final entry in cases.entries) {
      expect(windowsIconNtRoot(entry.key), entry.value);
    }
    for (final path in [
      r'C:Kit',
      r'\Kit',
      r'\\server',
      r'\\server\',
      r'\\.\C:\Kit',
      r'\??\C:\Kit',
      r'\\?\GLOBALROOT\Device\Kit',
      'C:\\bad\x00',
    ]) {
      expect(() => windowsIconNtRoot(path), throwsA(isA<IconOpenFailure>()));
    }
  });
  test('ReFS and unidentified volumes cannot supply a legacy identity', () {
    for (final name in ['', 'ReFS']) {
      expect(
        () => windowsIconLegacyIdentity(7, 42, name),
        throwsA(isA<IconOpenFailure>()),
      );
    }
    for (final name in ['NTFS', 'FAT32', 'exFAT']) {
      expect(
        windowsIconLegacyIdentity(7, 42, name),
        const WindowsIconIdentity.legacy(7, 42),
      );
    }
  });
  test('extended identity retains all bits and needs no fallback', () {
    var fallback = 0;
    const extended = WindowsIconIdentity.extended(7, 42, 99);
    final actual = windowsIconIdentityWithFallback(() => extended, () {
      fallback++;
      return const WindowsIconIdentity.legacy(7, 42);
    });
    expect(actual, extended);
    expect(fallback, 0);
    expect(actual, isNot(const WindowsIconIdentity.extended(7, 42, 98)));
    expect(actual, isNot(const WindowsIconIdentity.extended(8, 42, 99)));
    expect(actual, isNot(const WindowsIconIdentity.legacy(7, 42)));
  });
  test('explicit unsupported query admits only genuine legacy identity', () {
    for (final id in [42, 0, -1]) {
      var fallbacks = 0;
      WindowsIconIdentity read() => windowsIconIdentityWithFallback(
        () => throw const WindowsIconIdentityUnsupported(),
        () {
          fallbacks++;
          return WindowsIconIdentity.legacy(7, id);
        },
      );
      if (id == 42) {
        expect(read(), const WindowsIconIdentity.legacy(7, 42));
      } else {
        expect(read, throwsA(isA<IconOpenFailure>()));
      }
      expect(fallbacks, 1);
    }
  });
  test('sentinel extended IDs cannot trigger a legacy fallback', () {
    for (final id in [0, -1]) {
      var fallbacks = 0;
      expect(
        () => windowsIconIdentityWithFallback(
          () => WindowsIconIdentity.extended(7, id, id),
          () {
            fallbacks++;
            return const WindowsIconIdentity.legacy(7, 42);
          },
        ),
        throwsA(isA<IconOpenFailure>()),
      );
      expect(fallbacks, 0);
    }
  });
  test('access failures cannot trigger a legacy fallback', () {
    var fallbacks = 0;
    expect(
      () => windowsIconIdentityWithFallback(
        () => throw const IconOpenFailure(IconOpenProblem.unreadable),
        () {
          fallbacks++;
          return const WindowsIconIdentity.legacy(7, 42);
        },
      ),
      throwsA(isA<IconOpenFailure>()),
    );
    expect(fallbacks, 0);
    for (final code in [0, 0xc0000022, 0xc0000008, 0xc0000043, 0xc0000054]) {
      expect(windowsIconExtendedIdentityUnsupported(code), isFalse);
    }
    for (final code in [0, 0xc0000022, 0xc000000d, 0xc0000034]) {
      expect(windowsIconExtendedQueryUnsupported(code), isFalse);
    }
    for (final code in [
      0xc0000002,
      0xc0000003,
      0xc000000d,
      0xc0000010,
      0xc00000bb,
    ]) {
      expect(windowsIconExtendedIdentityUnsupported(code), isTrue);
    }
    for (final code in [0xc0000002, 0xc0000003, 0xc00000bb]) {
      expect(windowsIconExtendedQueryUnsupported(code), isTrue);
    }
  });
  for (final mac in [false, true]) {
    for (final names in [
      <int>[97, 98, 99],
      <int>[255, 254, 99],
      <int>[46, 46, 99],
    ]) {
      test(
        'every ${mac ? 'Darwin' : 'Linux'} record consumes budget: $names',
        () {
          var observed = 0;
          expect(
            () => readPosixIconEntries(
              mac: mac,
              parent: Object(),
              limit: 2,
              next: () => observed == names.length
                  ? null
                  : _record(names[observed++], mac),
            ),
            throwsA(isA<IconOpenFailure>()),
          );
          expect(observed, 3);
        },
      );
    }
    test(
      '${mac ? 'Darwin' : 'Linux'} records preserve a valid name after an undecodable entry',
      () {
        var observed = 0;
        final parent = Object();
        final entries = readPosixIconEntries(
          mac: mac,
          parent: parent,
          limit: 2,
          next: () =>
              observed == 2 ? null : _record(observed++ == 0 ? 255 : 97, mac),
        );
        expect(entries.single.name, 'a');
        expect(entries.single.identity, 42);
        expect(entries.single.parent, same(parent));
      },
    );
  }
}

Uint8List _record(int firstByte, bool mac) {
  final bytes = Uint8List(24);
  final data = ByteData.sublistView(bytes);
  data.setUint64(0, 42, Endian.host);
  data.setUint16(16, 24, Endian.host);
  if (mac) data.setUint16(18, 1, Endian.host);
  bytes[mac ? 21 : 19] = firstByte;
  return bytes;
}
