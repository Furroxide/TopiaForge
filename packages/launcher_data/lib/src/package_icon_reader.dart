import 'dart:io';
import 'dart:typed_data';

import 'package:launcher_domain/launcher_domain.dart';

typedef PackageIconRead = ({PackageIconImage? image, String? problem});

const packageIconUnreadable = 'The icon file could not be read.';

/// Reads only the header until the advertised size and dimensions pass.
/// [open] lets tests count reads and change the file between them.
Future<PackageIconRead> readPackageIcon(
  File file, {
  Future<RandomAccessFile> Function()? open,
}) async {
  RandomAccessFile? input;
  try {
    input = await (open == null ? file.open() : open());
    final length = await input.length();
    final head = await input.read(PackageIcon.headerLength);
    if (await input.length() != length) {
      return (image: null, problem: packageIconUnreadable);
    }
    final header = PackageIcon.checkHeader(length, head);
    if (!header.isValid) return (image: null, problem: header.message);
    final tail = await input.read(length - head.length);
    if (head.length + tail.length != length || await input.length() != length) {
      return (image: null, problem: packageIconUnreadable);
    }
    final bytes = Uint8List(length)
      ..setRange(0, head.length, head)
      ..setRange(head.length, length, tail);
    final image = PackageIconImage.tryFrom(bytes);
    return (
      image: image,
      problem: image == null ? packageIconUnreadable : null,
    );
  } on Object {
    return (image: null, problem: packageIconUnreadable);
  } finally {
    try {
      await input?.close();
    } on Object {
      // Closing a read-only handle must not escape to the caller.
    }
  }
}
