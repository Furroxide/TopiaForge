import 'dart:math' as math;
import 'dart:ui';

import 'kit.dart';

/// Opposite Day: an instruction that turns back on itself.
///
/// The faint arrow is what the robot was told: straight up. The solid arrow
/// is what it does: it sets off the same way, turns over, and comes back
/// down. The U-turn is the subject; the ghost is quiet so the turn reads first.
class OppositeDayIcon extends PackageIconPainter {
  const OppositeDayIcon();

  static const double _leftX = 170;
  static const double _rightX = 354;
  static const double _bendY = 268;
  static const double _half = 35;

  @override
  Color get tile => Kit.magenta;

  @override
  void paintBackdrop(Canvas canvas) {
    final told = Path()
      ..moveTo(_leftX - _half, 300)
      ..lineTo(_leftX - _half, 128)
      ..lineTo(_leftX - 78, 128)
      ..lineTo(_leftX, 54)
      ..lineTo(_leftX + 78, 128)
      ..lineTo(_leftX + _half, 128)
      ..lineTo(_leftX + _half, 300)
      ..close();
    fill(canvas, told, Kit.surface.withValues(alpha: 0.3));
  }

  @override
  void paintSubject(Canvas canvas) {
    const centre = Offset((_leftX + _rightX) / 2, _bendY);
    const bend = (_rightX - _leftX) / 2;
    const tailY = 448.0;
    const headBaseY = 336.0;
    const headHalf = 80.0;
    const tipY = 446.0;

    final arrow = Path()
      ..moveTo(_leftX - _half, tailY)
      ..lineTo(_leftX - _half, _bendY)
      ..arcTo(
        Rect.fromCircle(center: centre, radius: bend + _half),
        math.pi,
        math.pi,
        false,
      )
      ..lineTo(_rightX + _half, headBaseY)
      ..lineTo(_rightX + headHalf, headBaseY)
      ..lineTo(_rightX, tipY)
      ..lineTo(_rightX - headHalf, headBaseY)
      ..lineTo(_rightX - _half, headBaseY)
      ..lineTo(_rightX - _half, _bendY)
      ..arcTo(
        Rect.fromCircle(center: centre, radius: bend - _half),
        0,
        -math.pi,
        false,
      )
      ..lineTo(_leftX + _half, tailY)
      ..arcToPoint(
        const Offset(_leftX - _half, tailY),
        radius: const Radius.circular(_half),
      )
      ..close();

    sticker(
      canvas,
      arrow,
      base: Kit.surface,
      shade: Kit.surfaceTint,
      shadeDepth: 1.1,
    );
  }
}
