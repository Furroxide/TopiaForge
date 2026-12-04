import 'dart:math' as math;
import 'dart:ui';

import 'kit.dart';

/// Worlds: a small world to explore, and another beyond it.
///
/// A path winds up the planet from its shaded side to a flag on its lit
/// shoulder: free play has no rules, only somewhere to go. The shade side of
/// the planet turns cool, toward the tile's teal, the way a painter lets
/// shadow take the colour of the sky.
class WorldsIcon extends PackageIconPainter {
  const WorldsIcon();

  static const Offset _centre = Offset(244, 286);
  static const double _radius = 150;

  /// A point on the planet's surface, [degrees] clockwise from straight up,
  /// lifted [height] above it.
  static Offset _surface(double degrees, [double height = 0]) {
    final radians = degrees * math.pi / 180;
    return _centre +
        Offset(math.sin(radians), -math.cos(radians)) * (_radius + height);
  }

  @override
  Color get tile => Kit.accentDark;

  @override
  void paintBackdrop(Canvas canvas) {
    // Specks of other worlds, placed by eye where the sky is open.
    final speck = Paint()..color = Kit.surface.withValues(alpha: 0.55);
    for (final (at, size) in const [
      (Offset(430, 236), 6.0),
      (Offset(462, 380), 4.0),
      (Offset(70, 250), 5.0),
      (Offset(402, 446), 3.5),
      (Offset(212, 70), 4.0),
    ]) {
      canvas.drawCircle(at, size, speck);
    }
  }

  @override
  void paintSubject(Canvas canvas) {
    // The second world, small and far, in the upper left.
    final moon = disc(const Offset(104, 112), 34);
    sticker(
      canvas,
      moon,
      base: Kit.border,
      shade: Kit.launchDark.withValues(alpha: 0.45),
      shadeDepth: 0.7,
      light: Kit.surfaceTint,
      lightDepth: 0.6,
    );

    final planet = disc(_centre, _radius);
    final flagFoot = _surface(30);
    final flagTop = _surface(30, 96);
    final pole = Path()
      ..moveTo(flagFoot.dx, flagFoot.dy)
      ..lineTo(flagTop.dx, flagTop.dy);
    final flag = _pennant(flagTop);

    castShadow(canvas, [planet, flag], strokes: [pole]);

    sticker(
      canvas,
      planet,
      base: Kit.hudGood,
      shade: Kit.accentDeep,
      shadeDepth: 2.4,
      light: Kit.surface.withValues(alpha: 0.45),
      lightDepth: 1.2,
      casts: false,
      details: _land,
    );

    stroke(canvas, pole, Kit.ink, innerLine + 2);
    sticker(
      canvas,
      flag,
      base: Kit.launch,
      shade: Kit.launchDark,
      shadeDepth: 0.5,
      casts: false,
    );
  }

  /// The ground: a lake in the shade, and the path up to the flag.
  void _land(Canvas canvas) {
    final lake = Path()
      ..moveTo(286, 372)
      ..cubicTo(304, 346, 352, 348, 364, 372)
      ..cubicTo(374, 394, 338, 414, 308, 406)
      ..cubicTo(284, 400, 274, 388, 286, 372)
      ..close();
    fill(canvas, lake, Kit.accentDark);
    outline(canvas, lake, width: innerLine);

    final start = _surface(238);
    final flagFoot = _surface(30);
    final path = Path()
      ..moveTo(start.dx, start.dy)
      ..cubicTo(170, 318, 212, 330, 246, 306)
      ..cubicTo(284, 280, 288, 240, 258, 220)
      ..cubicTo(232, 202, 252, 166, 286, 160)
      ..quadraticBezierTo(306, 156, flagFoot.dx, flagFoot.dy);
    stroke(canvas, path, Kit.ink, 34);
    stroke(canvas, path, Kit.paper, 18);
  }

  /// A pennant flying from the top of the pole, away from the planet.
  Path _pennant(Offset top) {
    return Path()
      ..moveTo(top.dx, top.dy)
      ..quadraticBezierTo(top.dx + 40, top.dy - 2, top.dx + 82, top.dy + 18)
      ..quadraticBezierTo(top.dx + 44, top.dy + 30, top.dx + 10, top.dy + 50)
      ..close();
  }
}
