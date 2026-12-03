import 'dart:ui';

import 'kit.dart';

/// Zombies: the project's own robot, infected.
///
/// The head keeps the construction of the launcher's pixel robot (a wide
/// head, square eyes, an orange antenna ball, an orange chest core and arm
/// seams), so the figure is TopiaForge's and nobody else's. The infection is
/// told by causes: one eye has gone green, the crack that reaches the other
/// eye has left it dim and drooping, the antenna is bent, and the jaw hangs
/// and has lost a tooth. Two dim heads behind it are the next wave.
class ZombiesIcon extends PackageIconPainter {
  const ZombiesIcon();

  static const Offset _headAt = Offset(258, 246);
  static const double _tilt = -8;

  @override
  Color get tile => Kit.good;

  @override
  void paintBackdrop(Canvas canvas) {
    // The wave behind: two heads in the tile's own shadow, no outline, only
    // their eyes catching the light of the same infection.
    final wave = Paint()..color = Kit.shadow;
    for (final (at, width, height, turn, antenna, eyes) in const [
      (
        Offset(62, 368),
        128.0,
        96.0,
        7.0,
        Offset(18, -84),
        [Offset(-26, -6), Offset(16, -8)],
      ),
      (
        Offset(456, 350),
        116.0,
        88.0,
        -5.0,
        Offset(-10, -78),
        [Offset(-20, -4), Offset(18, -2)],
      ),
    ]) {
      final head = rounded(
        Rect.fromCenter(center: Offset.zero, width: width, height: height),
        corner,
      );
      canvas.drawPath(placed(head, at, turn), wave);
      final stem = Path()
        ..moveTo(0, -height / 2)
        ..lineTo(antenna.dx * 0.4, antenna.dy * 0.8);
      canvas.drawPath(
        placed(stem, at, turn),
        Paint()
          ..color = Kit.shadow
          ..style = PaintingStyle.stroke
          ..strokeWidth = line
          ..strokeCap = StrokeCap.round,
      );
      canvas.drawPath(
        placed(
          disc(Offset(antenna.dx * 0.4, antenna.dy * 0.8 - 12), 15),
          at,
          turn,
        ),
        wave,
      );
      for (final eye in eyes) {
        fill(canvas, disc(placedPoint(eye, at, turn), 7), Kit.hudGood);
      }
    }
  }

  @override
  void paintSubject(Canvas canvas) {
    final shoulders = rounded(const Rect.fromLTRB(92, 400, 420, 620), 64);
    final neck = rounded(const Rect.fromLTRB(210, 340, 306, 420), smallCorner);
    castShadow(canvas, [shoulders, neck]);
    // The body sits lower and further from the light than the face, so it
    // takes the darker cream and leaves the face the brightest form.
    sticker(
      canvas,
      shoulders,
      base: Kit.surfaceTint,
      shade: Kit.border,
      shadeDepth: 1.4,
      casts: false,
      details: (canvas) {
        // The arm seams of the pixel robot's body.
        stroke(
          canvas,
          Path()
            ..moveTo(160, 404)
            ..lineTo(150, 520),
          Kit.ink,
          innerLine,
        );
        stroke(
          canvas,
          Path()
            ..moveTo(352, 404)
            ..lineTo(364, 520),
          Kit.ink,
          innerLine,
        );
      },
    );
    sticker(
      canvas,
      neck,
      base: Kit.surfaceTint,
      shade: Kit.border,
      casts: false,
    );
    // The chest core still glows the brand's orange: the infection is in the head.
    sticker(
      canvas,
      rounded(
        Rect.fromCenter(center: const Offset(258, 470), width: 44, height: 44),
        smallCorner,
      ),
      base: Kit.launch,
      shade: Kit.launchDark,
      shadeDepth: 0.5,
      casts: false,
    );

    final head = placed(
      rounded(
        Rect.fromCenter(center: Offset.zero, width: 300, height: 216),
        corner,
      ),
      _headAt,
      _tilt,
    );
    final stem = placed(
      Path()
        ..moveTo(-8, -108)
        ..lineTo(-2, -146)
        ..lineTo(-40, -174),
      _headAt,
      _tilt,
    );
    final ball = placed(disc(const Offset(-50, -184), 21), _headAt, _tilt);
    castShadow(canvas, [head, ball], strokes: [stem]);
    stroke(canvas, stem, Kit.ink, line);
    sticker(
      canvas,
      ball,
      base: Kit.launch,
      shade: Kit.launchDark,
      shadeDepth: 0.45,
      light: Kit.surfaceTint,
      lightDepth: 0.7,
      casts: false,
    );
    sticker(
      canvas,
      head,
      base: Kit.surface,
      shade: Kit.surfaceTint,
      shadeDepth: 1.3,
      casts: false,
      details: _face,
    );
  }

  void _face(Canvas canvas) {
    Path at(Path local) => placed(local, _headAt, _tilt);
    Offset point(Offset local) => placedPoint(local, _headAt, _tilt);

    // The infected eye: a hard-edged halo on the face, then the socket and
    // the glow inside it, brightest at the centre.
    fill(
      canvas,
      at(disc(const Offset(-68, -16), 60)),
      Kit.hudGood.withValues(alpha: 0.3),
    );
    final leftSocket = at(
      rounded(
        Rect.fromCenter(center: const Offset(-68, -16), width: 78, height: 78),
        smallCorner,
      ),
    );
    fill(canvas, leftSocket, Kit.ink);
    fill(canvas, disc(point(const Offset(-68, -16)), 26), Kit.hudGood);
    fill(canvas, disc(point(const Offset(-66, -18)), 11), Kit.surface);

    // The cracked eye: smaller, its lid dropped, a dim pupil looking away.
    final rightSocket = at(
      rounded(
        Rect.fromCenter(center: const Offset(70, -20), width: 66, height: 60),
        smallCorner,
      ),
    );
    fill(canvas, rightSocket, Kit.ink);
    fill(canvas, disc(point(const Offset(80, -6)), 9), Kit.good);
    final lid = at(
      polygon(const [
        Offset(30, -56),
        Offset(110, -56),
        Offset(110, -24),
        Offset(30, -34),
      ]),
    );
    canvas.save();
    canvas.clipPath(rightSocket);
    fill(canvas, lid, Kit.surface);
    canvas.restore();
    stroke(
      canvas,
      at(
        Path()
          ..moveTo(38, -33)
          ..lineTo(102, -25),
      ),
      Kit.ink,
      innerLine,
    );
    outline(canvas, rightSocket, width: innerLine);
    outline(canvas, leftSocket, width: innerLine);

    // The crack runs from the crown to the dim eye, green showing through.
    final crack = at(
      Path()
        ..moveTo(30, -112)
        ..lineTo(44, -86)
        ..lineTo(26, -70)
        ..lineTo(48, -52),
    );
    stroke(canvas, crack, Kit.ink, innerLine + 2);
    stroke(canvas, crack, Kit.hudGood, 3);

    // The jaw hangs a little further than the head leans.
    const jawAt = Offset(4, 58);
    Path jaw(Path local) => at(placed(local, jawAt, 6));
    final mouth = jaw(
      rounded(Rect.fromCenter(center: Offset.zero, width: 150, height: 50), 14),
    );
    fill(canvas, mouth, Kit.ink);
    canvas.save();
    canvas.clipPath(mouth);
    // What is left of the grille: one tooth sound, one knocked loose, a gap
    // where one is gone, and a broken stub.
    for (final (x, length, lean) in const [
      (-50.0, 22.0, 0.0),
      (-19.0, 19.0, 9.0),
      (45.0, 10.0, -4.0),
    ]) {
      fill(
        canvas,
        jaw(
          placed(
            rounded(Rect.fromLTWH(-10, 0, 20, length + 4), 4),
            Offset(x, -25),
            lean,
          ),
        ),
        Kit.surface,
      );
    }
    canvas.restore();
    outline(canvas, mouth, width: innerLine);
  }
}
