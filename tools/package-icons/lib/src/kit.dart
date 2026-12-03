import 'dart:math' as math;
import 'dart:typed_data';
import 'dart:ui';

/// The TopiaForge kit palette: the values of `TopiaForgePalette` in
/// `src/TopiaForge.Mods.UnityUi/Core/TopiaForgePalette.cs`, which ports the
/// launcher's palette. Every colour an icon paints is one of these, or one of
/// these under [Kit.shadow].
abstract final class Kit {
  static const paper = Color(0xFFF5F1E8);
  static const surface = Color(0xFFFFFCF6);
  static const surfaceTint = Color(0xFFFFE0BE);
  static const border = Color(0xFFE4B373);
  static const launch = Color(0xFFFF7A11);
  static const launchDark = Color(0xFFCC620E);
  static const ink = Color(0xFF2D3748);
  static const accent = Color(0xFF20F6FE);
  static const accentDark = Color(0xFF168E96);
  static const accentDeep = Color(0xFF0F6A70);
  static const magenta = Color(0xFFFF6B9D);
  static const magentaDark = Color(0xFFB9446C);
  static const good = Color(0xFF148D63);
  static const white = Color(0xFFFFFFFF);
  static const hudTint = Color(0xFF3A465C);
  static const hudGood = Color(0xFF2FBF8F);
  static const logPanel = Color(0xFF1F2530);
  static const hudBackdrop = Color(0xFF10141B);

  /// The kit's paper-scheme shadow, black at 20 %.
  static const shadow = Color(0x33000000);
}

/// Every painter draws on this square grid; the host scales it.
const double grid = 512;

/// The one weight of every object edge, about the kit's 3 pt strong border
/// when the icon is drawn at 96 points.
const double line = 14;

/// The weight of marks inside an object: planks, cracks, seams.
const double innerLine = 8;

/// Corner radius of the large forms, the kit's card radius.
const double corner = 26;

/// Corner radius of small parts, the kit's chip radius.
const double smallCorner = 10;

/// The hard shadow every subject casts: down and to the left in the kit's
/// 3:4 ratio, with no blur.
const Offset cast = Offset(-12, 16);

/// How far a form is shifted toward the light to find its shaded side.
const Offset _shadeShift = Offset(15, -20);

/// How far a form is shifted away from the light to find its lit rim.
const Offset _rimShift = Offset(-6, 8);

/// A rounded rectangle as a path.
Path rounded(Rect rect, double radius) =>
    Path()..addRRect(RRect.fromRectAndRadius(rect, Radius.circular(radius)));

/// A circle as a path.
Path disc(Offset centre, double radius) =>
    Path()..addOval(Rect.fromCircle(center: centre, radius: radius));

/// A closed polygon through [points].
Path polygon(List<Offset> points) => Path()..addPolygon(points, true);

/// [local] turned by [degrees] about the origin, then moved to [origin].
Path placed(Path local, Offset origin, double degrees) {
  final radians = degrees * math.pi / 180;
  final c = math.cos(radians);
  final s = math.sin(radians);
  final matrix = Float64List.fromList([
    c, s, 0, 0, //
    -s, c, 0, 0, //
    0, 0, 1, 0, //
    origin.dx, origin.dy, 0, 1,
  ]);
  return local.transform(matrix);
}

/// [local] scaled by [factor] about the origin. Line weights are applied
/// after scaling, so a larger part keeps the family's line.
Path scaled(Path local, double factor) => local.transform(
  Float64List.fromList([
    factor, 0, 0, 0, //
    0, factor, 0, 0, //
    0, 0, 1, 0, //
    0, 0, 0, 1,
  ]),
);

/// The point [local] after the same move as [placed].
Offset placedPoint(Offset local, Offset origin, double degrees) {
  final radians = degrees * math.pi / 180;
  final c = math.cos(radians);
  final s = math.sin(radians);
  return Offset(
    origin.dx + local.dx * c - local.dy * s,
    origin.dy + local.dx * s + local.dy * c,
  );
}

/// The part of [shape] that faces away from the light.
Path shadedSide(Path shape, {double depth = 1}) => Path.combine(
  PathOperation.difference,
  shape,
  shape.shift(_shadeShift * depth),
);

/// The thin edge of [shape] that faces the light.
Path litRim(Path shape, {double depth = 1}) => Path.combine(
  PathOperation.difference,
  shape,
  shape.shift(_rimShift * depth),
);

/// Paints the hard shadow of [shapes], and of the open [strokes] drawn
/// [strokeWidth] wide, on whatever is already drawn. Everything goes into one
/// layer, so overlapping shadows from one light do not darken twice.
void castShadow(
  Canvas canvas,
  List<Path> shapes, {
  List<Path> strokes = const [],
  double strokeWidth = line,
  Offset offset = cast,
}) {
  canvas.saveLayer(null, Paint()..color = Kit.shadow);
  final solid = Paint()..color = const Color(0xFF000000);
  final edge = Paint()
    ..color = const Color(0xFF000000)
    ..style = PaintingStyle.stroke
    ..strokeWidth = line
    ..strokeJoin = StrokeJoin.round;
  for (final shape in shapes) {
    final shifted = shape.shift(offset);
    canvas.drawPath(shifted, solid);
    canvas.drawPath(shifted, edge);
  }
  final open = Paint()
    ..color = const Color(0xFF000000)
    ..style = PaintingStyle.stroke
    ..strokeWidth = strokeWidth
    ..strokeJoin = StrokeJoin.round
    ..strokeCap = StrokeCap.round;
  for (final path in strokes) {
    canvas.drawPath(path.shift(offset), open);
  }
  canvas.restore();
}

/// Strokes [shape] in ink.
void outline(Canvas canvas, Path shape, {double width = line}) {
  canvas.drawPath(
    shape,
    Paint()
      ..color = Kit.ink
      ..style = PaintingStyle.stroke
      ..strokeWidth = width
      ..strokeJoin = StrokeJoin.round
      ..strokeCap = StrokeCap.round,
  );
}

/// Strokes an open [path] in [color], with round ends.
void stroke(Canvas canvas, Path path, Color color, double width) {
  canvas.drawPath(
    path,
    Paint()
      ..color = color
      ..style = PaintingStyle.stroke
      ..strokeWidth = width
      ..strokeJoin = StrokeJoin.round
      ..strokeCap = StrokeCap.round,
  );
}

/// Fills [shape] in [color].
void fill(Canvas canvas, Path shape, Color color) {
  canvas.drawPath(shape, Paint()..color = color);
}

/// Paints one subject the way the whole family does, in the order a hand
/// would lay it down: the cast shadow, the base colour, the shaded side, any
/// [details] (clipped to the shape), the lit rim, and the ink outline last.
void sticker(
  Canvas canvas,
  Path shape, {
  required Color base,
  Color? shade,
  Color? light,
  double shadeDepth = 1,
  double lightDepth = 1,
  bool casts = true,
  void Function(Canvas canvas)? details,
}) {
  if (casts) castShadow(canvas, [shape]);
  fill(canvas, shape, base);
  if (shade != null) {
    fill(canvas, shadedSide(shape, depth: shadeDepth), shade);
  }
  if (details != null) {
    canvas.save();
    canvas.clipPath(shape);
    details(canvas);
    canvas.restore();
  }
  if (light != null) fill(canvas, litRim(shape, depth: lightDepth), light);
  outline(canvas, shape);
}

/// The base of every icon: a painter that draws on the 512 grid at any size.
abstract class PackageIconPainter {
  const PackageIconPainter();

  /// The colour that fills the square behind the subject.
  Color get tile;

  /// Draws the scene behind the subject, on the tile.
  void paintBackdrop(Canvas canvas);

  /// Draws the subject.
  void paintSubject(Canvas canvas);

  /// Draws the whole icon into a square of [size].
  void paint(Canvas canvas, double size) {
    canvas.save();
    canvas.scale(size / grid);
    canvas.clipRect(const Rect.fromLTWH(0, 0, grid, grid));
    canvas.drawRect(
      const Rect.fromLTWH(0, 0, grid, grid),
      Paint()..color = tile,
    );
    paintBackdrop(canvas);
    paintSubject(canvas);
    canvas.restore();
  }
}
