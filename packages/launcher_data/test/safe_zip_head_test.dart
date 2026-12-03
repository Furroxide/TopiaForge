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
