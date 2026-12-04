import 'dart:math' as math;
import 'dart:ui';

import 'kit.dart';

/// Gravity Gun: an emitter holding a crate in its beam.
///
/// The emitter is a tool you aim, not a firearm, and it has no claws: a raked
/// grip, a cream body with the brand's orange band and fin, two coils, a teal
/// bell, and the lens where the beam starts. The crate is caught mid-turn with
/// two splinters riding the beam behind it. The faint rings are the field the
/// beam pulls through, centred on what it holds.
class GravityGunIcon extends PackageIconPainter {
  const GravityGunIcon();

  static const Offset _gunAt = Offset(170, 340);
  static const double _aim = -31;
  static const double _gunScale = 1.12;
  static const Offset _crateAt = Offset(370, 152);
  static const double _crateTurn = 14;

  @override
  Color get tile => Kit.hudTint;

  @override
  void paintBackdrop(Canvas canvas) {
    final ring = Paint()
      ..color = Kit.accent.withValues(alpha: 0.14)
      ..style = PaintingStyle.stroke
      ..strokeWidth = 6;
    for (final radius in const [118.0, 176.0, 246.0]) {
      canvas.drawCircle(_crateAt, radius, ring);
    }
  }

  @override
  void paintSubject(Canvas canvas) {
    _paintBeam(canvas);

    Path gun(Path local) => placed(scaled(local, _gunScale), _gunAt, _aim);
    // A pistol grip raked back under the body, a fin on its back, and a bell
    // that flares toward the lens: the outline says "tool you aim" at 40 px.
    final grip = gun(
      placed(
        rounded(const Rect.fromLTRB(-23, 0, 23, 80), 14),
        const Offset(-36, 22),
        20,
      ),
    );
    final fin = gun(
      polygon(const [
        Offset(-88, -30),
        Offset(-40, -30),
        Offset(-54, -68),
        Offset(-92, -68),
      ]),
    );
    final body = gun(rounded(const Rect.fromLTRB(-108, -40, 34, 40), corner));
    // Two coils between the body and the bell: what makes it a beam tool
    // rather than a horn.
    final coils = [
      for (final x in const [38.0, 58.0])
        gun(rounded(Rect.fromLTRB(x - 7, -34, x + 7, 34), 6)),
    ];
    final bell = gun(
      polygon(const [
        Offset(66, -28),
        Offset(116, -50),
        Offset(116, 50),
        Offset(66, 28),
      ]),
    );
    castShadow(canvas, [grip, fin, body, ...coils, bell]);

    sticker(
      canvas,
      grip,
      base: Kit.launchDark,
      shade: Kit.shadow,
      casts: false,
    );
    sticker(
      canvas,
      fin,
      base: Kit.launch,
      shade: Kit.launchDark,
      shadeDepth: 0.6,
      casts: false,
    );
    final neck = gun(const Rect.fromLTRB(30, -20, 70, 20).toPath());
    fill(canvas, neck, Kit.surfaceTint);
    outline(canvas, neck, width: innerLine);
    sticker(
      canvas,
      body,
      base: Kit.surface,
      shade: Kit.surfaceTint,
      shadeDepth: 1.2,
      casts: false,
      details: (canvas) {
        fill(
          canvas,
          gun(const Rect.fromLTRB(-18, -44, 8, 44).toPath()),
          Kit.launch,
        );
        for (final x in const [-84.0, -68.0]) {
          stroke(
            canvas,
            gun(
              Path()
                ..moveTo(x, -16)
                ..lineTo(x, 16),
            ),
            Kit.ink,
            innerLine,
          );
        }
      },
    );
    for (final coil in coils) {
      sticker(
        canvas,
        coil,
        base: Kit.accentDark,
        light: Kit.accent,
        lightDepth: 0.6,
        casts: false,
      );
    }
    sticker(
      canvas,
      bell,
      base: Kit.accentDark,
      shade: Kit.accentDeep,
      shadeDepth: 0.8,
      light: Kit.accent,
      lightDepth: 1.2,
      casts: false,
    );
    // The lens faces the crate: the brightest thing on the tool, where the beam starts.
    final lens = gun(
      Path()..addOval(
        Rect.fromCenter(center: const Offset(116, 0), width: 30, height: 108),
      ),
    );
    fill(canvas, lens, Kit.accent);
    outline(canvas, lens, width: innerLine);

    _paintCrate(canvas);
  }

  /// The beam's half-width at the lens and where it passes the crate.
  static const double _nearHalf = 54;
  static const double _farHalf = 104;
  static final Offset _lens = placedPoint(
    const Offset(118 * _gunScale, 0),
    _gunAt,
    _aim,
  );

  /// A point in the beam: [t] of the way from the lens to the crate, [half]
  /// to one side of its axis.
  static Offset _inBeam(double t, double half) {
    final axis = _crateAt - _lens;
    final along = axis / axis.distance;
    return _lens +
        along * (axis.distance * t) +
        Offset(-along.dy, along.dx) * half;
  }

  /// The beam's width at [t], widening from the lens.
  static double _halfAt(double t) =>
      _nearHalf + (_farHalf - _nearHalf) * t / 1.08;

  void _paintBeam(Canvas canvas) {
    final beam = polygon([
      _inBeam(0, -_nearHalf),
      _inBeam(1.08, -_farHalf),
      _inBeam(1.08, _farHalf),
      _inBeam(0, _nearHalf),
    ]);
    fill(canvas, beam, Kit.accent.withValues(alpha: 0.36));
    final edge = Paint()
      ..color = Kit.accent.withValues(alpha: 0.85)
      ..style = PaintingStyle.stroke
      ..strokeWidth = 6
      ..strokeCap = StrokeCap.round;
    canvas.drawLine(_inBeam(0, -_nearHalf), _inBeam(1.08, -_farHalf), edge);
    canvas.drawLine(_inBeam(0, _nearHalf), _inBeam(1.08, _farHalf), edge);

    // Pulses travel up the beam toward the crate, each a wavefront that
    // spans the beam where it is.
    final axis = _crateAt - _lens;
    final turn = math.atan2(axis.dy, axis.dx) * 180 / math.pi;
    for (final t in const [0.34, 0.66]) {
      final half = _halfAt(t);
      final front = placed(
        Path()..addArc(
          Rect.fromCenter(
            center: Offset.zero,
            width: half * 0.9,
            height: half * 2 - 16,
          ),
          -math.pi / 2,
          math.pi,
        ),
        _inBeam(t, 0),
        turn,
      );
      stroke(canvas, front, Kit.accent.withValues(alpha: 0.95), 7);
    }
  }

  void _paintCrate(Canvas canvas) {
    Path crate(Path local) => placed(local, _crateAt, _crateTurn);
    final box = crate(
      rounded(
        Rect.fromCenter(center: Offset.zero, width: 136, height: 136),
        smallCorner,
      ),
    );
    // Two splinters knocked off the crate ride the beam behind it, in the
    // open stretch between the lens and the crate.
    final splinters = [
      placed(
        rounded(Rect.fromCenter(center: Offset.zero, width: 22, height: 12), 3),
        _inBeam(0.3, -30),
        28,
      ),
      placed(
        rounded(Rect.fromCenter(center: Offset.zero, width: 16, height: 9), 3),
        _inBeam(0.4, 34),
        -20,
      ),
    ];
    castShadow(canvas, [box, ...splinters]);
    for (final splinter in splinters) {
      fill(canvas, splinter, Kit.border);
      outline(canvas, splinter, width: innerLine * 0.75);
    }
    sticker(
      canvas,
      box,
      base: Kit.border,
      shade: Kit.launchDark.withValues(alpha: 0.45),
      light: Kit.surfaceTint,
      lightDepth: 0.9,
      casts: false,
      details: (canvas) {
        // The recessed panel, then the frame and brace standing proud of it.
        final panel = crate(
          Rect.fromCenter(center: Offset.zero, width: 86, height: 86).toPath(),
        );
        fill(canvas, panel, Kit.launchDark.withValues(alpha: 0.3));
        outline(canvas, panel, width: innerLine);
        final brace = crate(
          Path()
            ..moveTo(-43, 43)
            ..lineTo(43, -43),
        );
        stroke(canvas, brace, Kit.ink, 26);
        stroke(canvas, brace, Kit.border, 12);
      },
    );
  }
}

extension on Rect {
  Path toPath() => Path()..addRect(this);
}
