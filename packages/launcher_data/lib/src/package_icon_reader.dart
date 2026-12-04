import 'dart:typed_data';

import 'package:launcher_domain/launcher_domain.dart';

typedef PackageIconRead = ({PackageIconImage? image, String? problem});

const packageIconUnreadable = 'The icon file could not be read.';

abstract interface class PackageIconInput {
  int get length;
  Uint8List read(int count);
}

/// Reads an already-admitted handle. Its caller owns and closes it.
PackageIconRead readPackageIconInput(PackageIconInput input) {
  final length = input.length;
  final head = input.read(PackageIcon.headerLength);
  if (input.length != length) {
    return (image: null, problem: packageIconUnreadable);
  }
  final header = PackageIcon.checkHeader(length, head);
  if (!header.isValid) return (image: null, problem: header.message);
  final tail = input.read(length - head.length);
  if (head.length + tail.length != length || input.length != length) {
    return (image: null, problem: packageIconUnreadable);
  }
  final bytes = Uint8List(length)
    ..setRange(0, head.length, head)
    ..setRange(head.length, length, tail);
  final image = PackageIconImage.tryFrom(bytes);
  return (image: image, problem: image == null ? packageIconUnreadable : null);
}
