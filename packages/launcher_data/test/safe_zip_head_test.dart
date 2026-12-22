import 'dart:io';
import 'dart:typed_data';

import 'package:archive/archive.dart';
import 'package:launcher_data/launcher_data.dart';
import 'package:path/path.dart' as p;
import 'package:test/test.dart';

import 'zip_entry_support.dart';

/// [SafeZipEntry.readHead] gives an entry's first bytes without expanding the
/// rest, so a reader that needs a header, such as the package icon check,
/// never holds a large entry in memory.
void main() {
  late Directory root;
  // A PNG header: signature, then a 256 x 256 IHDR chunk.
  final head = Uint8List.fromList(
    _hex(
      '89504e470d0a1a0a0000000d49484452000001000000010008020000'
      '00d3103f31',
    ),
  );

  setUp(() => root = Directory.systemTemp.createTempSync('safe-zip-head-'));
  tearDown(() => root.deleteSync(recursive: true));

  Uint8List padded(int size) => Uint8List(size)..setRange(0, head.length, head);

  SafeZipEntry entry(List<int> zip) =>
      SafeZipArchive.decode(zip, label: 'Package').entryNamed('icon.png')!;

  test('reads the head of a large deflated entry, which stays readable', () {
    const size = 64 << 20;
    final zip = ZipEncoder().encode(
      Archive()..addFile(ArchiveFile.bytes('icon.png', padded(size))),
    );
    final icon = entry(zip);
    expect(icon.size, size);

    expect(icon.readHead(head.length), head);

    final whole = icon.readBytes(maxBytes: size);
    expect(whole.length, size);
    expect(whole.sublist(0, head.length), head);
  });

  test('decodes nothing past the head, so an entry that lies about its size '
      'gives its head, and only a full read refuses it', () {
    final zip = ZipEncoder().encode(
      Archive()..addFile(ArchiveFile.bytes('icon.png', padded(1 << 20))),
    );
    // The largest size a package entry may declare, with data that ends long
    // before it: expanding it would hold a gigabyte to find the lie.
    declareEntrySize(
      zip,
      'icon.png',
      SafeArchivePolicy.topiaForgePackage.maxEntryBytes,
    );
    final archive = SafeZipArchive.decode(zip, label: 'Package');

    expect(archive.entryNamed('icon.png')!.readHead(head.length), head);
    expect(
      () => archive.extractTo(Directory(p.join(root.path, 'extracted'))),
      throwsA(isA<StateError>()),
    );
  });

  test('slices the head of a stored entry, which stays readable', () {
    final content = padded(1 << 20);
    final zip = ZipEncoder().encode(
      Archive()
        ..addFile(ArchiveFile.noCompress('icon.png', content.length, content)),
    );
    final icon = entry(zip);

    expect(icon.readHead(head.length), head);
    expect(icon.readBytes(maxBytes: content.length), content);
  });

  test('reads an entry no larger than the head whole, held to its size', () {
    final short = head.sublist(0, 20);
    final zip = ZipEncoder().encode(
      Archive()..addFile(ArchiveFile.bytes('icon.png', short)),
    );
    expect(entry(zip).readHead(head.length), short);

    declareEntrySize(zip, 'icon.png', 25);
    expect(() => entry(zip).readHead(head.length), throwsA(isA<StateError>()));
  });

  test('a small entry that fails to read can still be read from its start', () {
    final zip = ZipEncoder().encode(
      Archive()..addFile(ArchiveFile.bytes('icon.png', head.sublist(0, 20))),
    );
    declareEntrySize(zip, 'icon.png', 15);
    final archive = SafeZipArchive.decode(zip, label: 'Package');
    final declared = isA<StateError>().having(
      (error) => error.message,
      'message',
      allOf(contains('15 bytes it declared'), isNot(contains('damaged'))),
    );

    expect(
      () => archive.entryNamed('icon.png')!.readHead(head.length),
      throwsA(declared),
    );
    // Read again from where it was left, the data would look damaged.
    expect(
      () => archive.extractTo(Directory(p.join(root.path, 'extracted'))),
      throwsA(declared),
    );
  });

  test('a small entry stays readable after two successful header reads', () {
    final short = head.sublist(0, 20);
    final icon = entry(
      ZipEncoder().encode(
        Archive()..addFile(ArchiveFile.bytes('icon.png', short)),
      ),
    );
    expect(icon.readHead(head.length), short);
    expect(icon.readHead(head.length), short);
    expect(icon.readBytes(maxBytes: 20), short);
  });

  group('reads no more than 64 KiB of an entry\'s data', () {
    // Deflate data that spends its start on empty stored blocks, five bytes
    // each and expanding to nothing, before the block that holds the content.
    List<int> zipAfterEmptyBlocks(int blocks, [int bytes = 200]) {
      final content = padded(200).sublist(0, bytes);
      return zipWithDeflateData('icon.png', [
        for (var block = 0; block < blocks; block++) ...[0, 0, 0, 0xff, 0xff],
        ...[1, content.length, 0, ~content.length & 0xff, 0xff],
        ...content,
      ], content);
    }

    test('and stops there when the head has not come out', () {
      final archive = SafeZipArchive.decode(
        zipAfterEmptyBlocks(20000),
        label: 'Package',
      );
      expect(
        () => archive.entryNamed('icon.png')!.readHead(head.length),
        throwsA(
          isA<StateError>().having(
            (error) => error.message,
            'message',
            contains('first 33 bytes within the first 64 KiB of its data'),
          ),
        ),
      );
      // The entry itself is sound: a whole read gets through the blocks.
      expect(
        archive.entryNamed('icon.png')!.readBytes(maxBytes: 200),
        padded(200),
      );
    });

    test('and finds a head that comes out within them', () {
      final icon = entry(zipAfterEmptyBlocks(1000));
      expect(icon.readHead(head.length), head);
    });

    test('also bounds a small entry and restores it after refusal', () {
      final icon = entry(zipAfterEmptyBlocks(14000, 20));
      for (var read = 0; read < 2; read++) {
        expect(() => icon.readHead(head.length), throwsA(isA<StateError>()));
      }
      expect(icon.readBytes(maxBytes: 20), head.sublist(0, 20));
    });
  });

  test('keeps no more than a header', () {
    final zip = ZipEncoder().encode(
      Archive()..addFile(ArchiveFile.bytes('icon.png', padded(1 << 20))),
    );
    final icon = entry(zip);
    expect(() => icon.readHead(0), throwsRangeError);
    expect(
      () => icon.readHead(SafeZipEntry.maxHeadBytes + 1),
      throwsRangeError,
    );
  });
}

List<int> _hex(String text) => [
  for (var index = 0; index < text.length; index += 2)
    int.parse(text.substring(index, index + 2), radix: 16),
];
