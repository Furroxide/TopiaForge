import 'dart:ui';

import 'kit.dart';

/// Sandbox: props being placed on a building board.
///
/// A cream block stands on the board, a teal block hangs above it where the
/// spawn menu has just put it, and a ball rests beside them. The teal block's
/// footprint shadow on the cream block is what says it has not landed yet.
/// The board's grid is the creator tools' snapping grid.
class SandboxIcon extends PackageIconPainter {
  const SandboxIcon();

  static const Offset _origin = Offset(256, 300);
  static const double _cos30 = 0.8660254;

  /// A point on the isometric board: x runs to the lower right, y to the
  /// lower left, z up.
  static Offset _iso(double x, double y, double z) =>
      _origin + Offset((x - y) * _cos30, (x + y) / 2 - z);

  @override
  Color get tile => Kit.launch;

  @override
  void paintBackdrop(Canvas canvas) {
    const reach = 210.0;
    final board = polygon([
      _iso(-reach, -reach, 0),
      _iso(reach, -reach, 0),
      _iso(reach, reach, 0),
      _iso(-reach, reach, 0),
    ]);
    fill(canvas, board, Kit.launchDark);
    canvas.save();
    canvas.clipPath(board);
    final gridLine = Paint()
      ..color = Kit.launch
      ..style = PaintingStyle.stroke
      ..strokeWidth = 4;
    for (var k = -reach + 70; k < reach; k += 70) {
      canvas.drawLine(_iso(k, -reach, 0), _iso(k, reach, 0), gridLine);
      canvas.drawLine(_iso(-reach, k, 0), _iso(reach, k, 0), gridLine);
    }
    canvas.restore();
  }

  @override
  void paintSubject(Canvas canvas) {
    final ball = disc(const Offset(374, 356), 56);
    final standing = _block(-30, 30, 0, 130);
    final hanging = _block(-11, 49, 182, 92);

    castShadow(canvas, [standing.silhouette, ball]);
    sticker(
      canvas,
      ball,
      base: Kit.magenta,
      shade: Kit.magentaDark,
      shadeDepth: 1.6,
      light: Kit.surface,
      lightDepth: 0.8,
      casts: false,
    );
    _paintBlock(
      canvas,
      standing,
      top: Kit.surface,
      right: Kit.surfaceTint,
      left: Kit.border,
    );

    // Where the hanging block will land: its footprint on the cream block's top.
    canvas.save();
    canvas.clipPath(standing.top);
    fill(
      canvas,
      polygon([
        _iso(-11, 49, 130),
        _iso(81, 49, 130),
        _iso(81, 141, 130),
        _iso(-11, 141, 130),
      ]).shift(cast),
      Kit.shadow,
    );
    canvas.restore();

    castShadow(canvas, [hanging.silhouette]);
    _paintBlock(
      canvas,
      hanging,
      top: Kit.accent,
      right: Kit.accentDark,
      left: Kit.accentDeep,
    );
  }

  _Block _block(double x0, double y0, double z0, double edge) {
    final x1 = x0 + edge;
    final y1 = y0 + edge;
    final z1 = z0 + edge;
    return _Block(
      top: polygon([
        _iso(x0, y0, z1),
        _iso(x1, y0, z1),
        _iso(x1, y1, z1),
        _iso(x0, y1, z1),
      ]),
      right: polygon([
        _iso(x1, y0, z1),
        _iso(x1, y1, z1),
        _iso(x1, y1, z0),
        _iso(x1, y0, z0),
      ]),
      left: polygon([
        _iso(x0, y1, z1),
        _iso(x1, y1, z1),
        _iso(x1, y1, z0),
        _iso(x0, y1, z0),
      ]),
      silhouette: polygon([
        _iso(x0, y0, z1),
        _iso(x1, y0, z1),
        _iso(x1, y0, z0),
        _iso(x1, y1, z0),
        _iso(x0, y1, z0),
        _iso(x0, y1, z1),
      ]),
      inner: Path()
        ..moveTo(_iso(x0, y1, z1).dx, _iso(x0, y1, z1).dy)
        ..lineTo(_iso(x1, y1, z1).dx, _iso(x1, y1, z1).dy)
        ..lineTo(_iso(x1, y0, z1).dx, _iso(x1, y0, z1).dy)
        ..moveTo(_iso(x1, y1, z1).dx, _iso(x1, y1, z1).dy)
        ..lineTo(_iso(x1, y1, z0).dx, _iso(x1, y1, z0).dy),
    );
  }

  void _paintBlock(
    Canvas canvas,
    _Block block, {
    required Color top,
    required Color right,
    required Color left,
  }) {
    fill(canvas, block.top, top);
    fill(canvas, block.right, right);
    fill(canvas, block.left, left);
    stroke(canvas, block.inner, Kit.ink, innerLine);
    outline(canvas, block.silhouette);
  }
}

class _Block {
  const _Block({
    required this.top,
    required this.right,
    required this.left,
    required this.silhouette,
    required this.inner,
  });

  final Path top;
  final Path right;
  final Path left;
  final Path silhouette;
  final Path inner;
}
