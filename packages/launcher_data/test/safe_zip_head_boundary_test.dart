import 'dart:typed_data';

import 'package:archive/archive.dart';
import 'package:launcher_data/launcher_data.dart';
import 'package:test/test.dart';

import 'zip_entry_support.dart';

void main() {
  test('an ordinary ZIP prefix at exactly the input boundary is accepted', () {
    final body = Uint8List.fromList(List.generate(80000, (i) => i % 251));
    final zip = ZipEncoder().encodeBytes(
      Archive()..addFile(ArchiveFile.bytes('regular.txt', body)),
      level: 0,
    );
    final directory = ZipDirectory()..read(InputMemoryStream(zip));
    final raw = directory.fileHeaders.single.file!.getRawContent();
    final produced = OutputMemoryStream();
    ZLibDecoder().decodeStream(
      InputMemoryStream(
        Uint8List.sublistView(raw, 0, SafeZipEntry.maxHeadInputBytes),
      ),
      produced,
      raw: true,
      throwOnError: false,
    );
    final count = produced.length;
    expect(count, inInclusiveRange(2, SafeZipEntry.maxHeadBytes - 1));
    final entry = SafeZipArchive.decode(zip).entryNamed('regular.txt')!;
    expect(entry.readHead(count - 1), body.sublist(0, count - 1));
    expect(entry.readHead(count), body.sublist(0, count));
    expect(() => entry.readHead(count + 1), throwsA(isA<StateError>()));
    expect(entry.readBytes(maxBytes: body.length), body);
  });

  test(
    'an exact prefix never exempts a small entry from its declared size',
    () {
      final body = List<int>.generate(33, (i) => i);
      final zip = zipWithDeflateData('small.bin', [
        0,
        33,
        0,
        0xde,
        0xff,
        ...body,
        for (var block = 0; block < 14000; block++) ...[0, 0, 0, 0xff, 0xff],
        1,
        0,
        0,
        0xff,
        0xff,
      ], body);
      declareEntrySize(zip, 'small.bin', 15);
      final entry = SafeZipArchive.decode(zip).entryNamed('small.bin')!;
      expect(
        () => entry.readHead(33),
        throwsA(
          isA<StateError>().having(
            (error) => error.message,
            'message',
            contains('15 bytes it declared'),
          ),
        ),
      );
    },
  );

  test('stored data also keeps small declared-size validation', () {
    final body = Uint8List(80000);
    final zip = ZipEncoder().encodeBytes(
      Archive()
        ..addFile(ArchiveFile.noCompress('small.bin', body.length, body)),
    );
    declareEntrySize(zip, 'small.bin', 15);
    final entry = SafeZipArchive.decode(zip).entryNamed('small.bin')!;
    expect(
      () => entry.readHead(33),
      throwsA(
        isA<StateError>().having(
          (error) => error.message,
          'message',
          contains('15 bytes it declared'),
        ),
      ),
    );
  });
}
