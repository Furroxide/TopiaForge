import 'dart:typed_data';
import 'dart:ui' as ui;

import 'kit.dart';
import 'png.dart';

const double _margin = 32;
const double _gap = 32;

/// The host clip used for previews: a rounded square whose radius is 22 % of
/// the side, close to the launcher application icon's own corner. The hosts
/// choose their own radius; the art keeps its key shapes clear of any
/// reasonable one.
const double previewCornerFraction = 0.22;

/// The surfaces the sheet shows the icons on: the kit's paper surface, the
/// HUD backdrop and the dark panel.
const List<ui.Color> sheetBackgrounds = [Kit.surface, Kit.hudBackdrop, Kit.ink];

/// Lays out [icons] (512 PNG files) at 512, 96 and 40 pixels on each of
/// [sheetBackgrounds], scaled the way a host scales them, and returns the
/// sheet as PNG. A final strip puts the small sizes side by side.
Future<Uint8List> buildContactSheet(List<Uint8List> icons) async {
  final large = [for (final bytes in icons) await _decode(bytes, 512)];
  final medium = [for (final bytes in icons) await _decode(bytes, 96)];
  final small = [for (final bytes in icons) await _decode(bytes, 40)];

  const column = 512 + _gap;
  final width = (_margin * 2 + icons.length * column - _gap).round();
  const bandHeight = _margin * 2 + 512 + _gap + 96;
  const stripHeight = _margin * 2 + 96 + _gap + 40;
  final height = (bandHeight * sheetBackgrounds.length + stripHeight).round();

  try {
    return await encodePng(
      (canvas) {
        var top = 0.0;
        for (final background in sheetBackgrounds) {
          canvas.drawRect(
            ui.Rect.fromLTWH(0, top, width.toDouble(), bandHeight),
            ui.Paint()..color = background,
          );
          for (var i = 0; i < icons.length; i++) {
            final left = _margin + i * column;
            _drawClipped(canvas, large[i], ui.Offset(left, top + _margin));
            final below = top + _margin + 512 + _gap;
            _drawClipped(canvas, medium[i], ui.Offset(left, below));
            _drawClipped(
              canvas,
              small[i],
              ui.Offset(left + 96 + _gap, below + 28),
            );
          }
          top += bandHeight;
        }
        _drawStrip(canvas, top, width.toDouble(), medium, small);
      },
      width,
      height: height,
    );
  } finally {
    for (final image in [...large, ...medium, ...small]) {
      image.dispose();
    }
  }
}

/// The small sizes in tight rows, as a list shows them, on light and dark.
void _drawStrip(
  ui.Canvas canvas,
  double top,
  double width,
  List<ui.Image> medium,
  List<ui.Image> small,
) {
  final half = width / 2;
  for (final (index, background) in [Kit.surface, Kit.hudBackdrop].indexed) {
    final left = index * half;
    canvas.drawRect(
      ui.Rect.fromLTWH(left, top, half, _margin * 2 + 96 + _gap + 40),
      ui.Paint()..color = background,
    );
    for (var i = 0; i < medium.length; i++) {
      _drawClipped(
        canvas,
        medium[i],
        ui.Offset(left + _margin + i * (96 + 24), top + _margin),
      );
      _drawClipped(
        canvas,
        small[i],
        ui.Offset(left + _margin + i * (40 + 12), top + _margin + 96 + _gap),
      );
    }
  }
}

void _drawClipped(ui.Canvas canvas, ui.Image image, ui.Offset at) {
  final side = image.width.toDouble();
  final rect = ui.Rect.fromLTWH(at.dx, at.dy, side, side);
  canvas.save();
  canvas.clipRRect(
    ui.RRect.fromRectAndRadius(
      rect,
      ui.Radius.circular(side * previewCornerFraction),
    ),
  );
  canvas.drawImage(
    image,
    at,
    ui.Paint()..filterQuality = ui.FilterQuality.none,
  );
  canvas.restore();
}

/// Decodes [bytes] straight to [side] pixels, as `cacheWidth` does in a host.
Future<ui.Image> _decode(Uint8List bytes, int side) async {
  final codec = await ui.instantiateImageCodec(
    bytes,
    targetWidth: side,
    targetHeight: side,
  );
  try {
    final frame = await codec.getNextFrame();
    return frame.image;
  } finally {
    codec.dispose();
  }
}
