import 'dart:io';
import 'dart:typed_data';

import 'package:launcher_data/src/package_icon_reader.dart';
import 'package:launcher_domain/launcher_domain.dart';
import 'package:test/test.dart';

void main() {
  final valid = File(
    '../../tests/fixtures/package-icons/valid-128.png',
  ).readAsBytesSync();
  Future<PackageIconRead> read(_Input input) =>
      readPackageIcon(File('unused'), open: () async => input);
  test('oversize never reads past the header and closes the handle', () async {
    final input = _Input(valid, length: PackageIcon.maxBytes + 1);
    final result = await read(input);
    expect(result.image, isNull);
    expect(result.problem, contains('262,144'));
    expect(input.readCounts, [33]);
    expect(input.closed, isTrue);
  });
  test('bad header never reads a body', () async {
    final input = _Input(Uint8List(100));
    expect((await read(input)).image, isNull);
    expect(input.readCounts, [33]);
  });
  test('valid input reads exactly its bounded body', () async {
    final input = _Input(valid);
    expect((await read(input)).image?.bytes, valid);
    expect(input.readCounts, [33, valid.length - 33]);
    expect(input.closed, isTrue);
  });
  for (final change in [-1, 1]) {
    test('a length change of $change is unreadable', () async {
      final input = _Input(valid, finalLength: valid.length + change);
      final result = await read(input);
      expect(result.image, isNull);
      expect(result.problem, packageIconUnreadable);
      expect(input.readCounts, [33]);
      expect(input.closed, isTrue);
    });
  }
  test('a short body is unreadable even if its header passes', () async {
    final result = await read(
      _Input(valid.sublist(0, 33), length: valid.length),
    );
    expect(result.image, isNull);
    expect(result.problem, packageIconUnreadable);
  });
  test('a length change after the body is unreadable', () async {
    final input = _Input(
      valid,
      finalLength: valid.length + 1,
      changeAfterReads: 2,
    );
    final result = await read(input);
    expect(result.image, isNull);
    expect(result.problem, packageIconUnreadable);
    expect(input.readCounts, hasLength(2));
  });
  test(
    'open and read failures never escape or include exception text',
    () async {
      final result = await readPackageIcon(
        File('unused'),
        open: () async {
          throw const FileSystemException('private-file-marker');
        },
      );
      expect(result.problem, packageIconUnreadable);
      final input = _Input(valid, failRead: true);
      expect((await read(input)).problem, packageIconUnreadable);
      expect(input.closed, isTrue);
    },
  );
}

class _Input implements RandomAccessFile {
  _Input(
    this.bytes, {
    int? length,
    this.finalLength,
    this.failRead = false,
    this.changeAfterReads = 1,
  }) : initialLength = length ?? bytes.length;
  final Uint8List bytes;
  final int initialLength;
  final int? finalLength;
  final bool failRead;
  final int changeAfterReads;
  final readCounts = <int>[];
  var closed = false;
  var offset = 0;

  @override
  Future<int> length() async => readCounts.length < changeAfterReads
      ? initialLength
      : finalLength ?? initialLength;
  @override
  Future<Uint8List> read(int count) async {
    readCounts.add(count);
    if (failRead) throw const FileSystemException('private-file-marker');
    final end = (offset + count).clamp(0, bytes.length);
    final result = bytes.sublist(offset, end);
    offset = end;
    return result;
  }

  @override
  Future<void> close() async {
    closed = true;
  }

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}
