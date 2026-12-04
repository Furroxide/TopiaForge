import 'dart:typed_data';
import 'dart:ui' as ui;

import 'kit.dart';

/// The largest icon file the package icon contract accepts, 256 KiB.
const int iconByteLimit = 262144;

/// The side every first-party icon is rendered at.
const int iconSide = 512;

const List<int> _signature = [137, 80, 78, 71, 13, 10, 26, 10];

/// Draws [painter] at [side] pixels and encodes it as PNG.
Future<Uint8List> renderPng(PackageIconPainter painter, {int side = iconSide}) {
  return encodePng((canvas) => painter.paint(canvas, side.toDouble()), side);
}

/// Records [draw] on a [side] by [side] canvas and encodes the result as PNG.
Future<Uint8List> encodePng(
  void Function(ui.Canvas canvas) draw,
  int side, {
  int? height,
}) async {
  final recorder = ui.PictureRecorder();
  draw(ui.Canvas(recorder));
  final picture = recorder.endRecording();
  final image = await picture.toImage(side, height ?? side);
  picture.dispose();
  try {
    final data = await image.toByteData(format: ui.ImageByteFormat.png);
    if (data == null) throw StateError('The engine returned no PNG bytes.');
    return data.buffer.asUint8List(data.offsetInBytes, data.lengthInBytes);
  } finally {
    image.dispose();
  }
}

/// The header facts the package icon contract checks before any decode.
class PngHeader {
  const PngHeader(this.width, this.height, this.byteCount);

  final int width;
  final int height;
  final int byteCount;
}

/// Reads [bytes] the way the contract does, from the header alone, and
/// returns the header or throws a [FormatException] naming the first rule
/// the file breaks: the PNG signature, a complete header, an `IHDR` of length 13 as the
/// first chunk, a square of 128 to 512 pixels, and at most 256 KiB.
PngHeader checkIconContract(Uint8List bytes) {
  for (var i = 0; i < _signature.length; i++) {
    if (i >= bytes.length || bytes[i] != _signature[i]) {
      throw const FormatException(
        'The file does not start with the PNG signature.',
      );
    }
  }
  if (bytes.length < 33) {
    throw const FormatException('The file is shorter than a PNG header.');
  }
  final view = ByteData.sublistView(bytes);
  final firstChunkLength = view.getUint32(8);
  final firstChunkType = String.fromCharCodes(bytes.sublist(12, 16));
  if (firstChunkType != 'IHDR' || firstChunkLength != 13) {
    throw const FormatException('The first chunk is not an IHDR of length 13.');
  }
  final width = view.getUint32(16);
  final height = view.getUint32(20);
  if (width != height) {
    throw FormatException('The image is $width by $height, not square.');
  }
  if (width < 128 || width > 512) {
    throw FormatException(
      'The image is $width pixels wide, outside 128 to 512.',
    );
  }
  if (bytes.length > iconByteLimit) {
    throw FormatException(
      'The file is ${bytes.length} bytes, over the $iconByteLimit limit.',
    );
  }
  return PngHeader(width, height, bytes.length);
}
