import 'dart:typed_data';

import 'package:flutter/material.dart';

import 'launcher_theme.dart';

/// Decorative package art; the package's name is always shown beside it.
class PackageIconTile extends StatelessWidget {
  const PackageIconTile({
    super.key,
    required this.letter,
    required this.tileArgb,
    required this.letterArgb,
    required this.size,
    this.iconBytes,
  });

  final String letter;
  final int tileArgb;
  final int letterArgb;
  final double size;
  final Uint8List? iconBytes;

  @override
  Widget build(BuildContext context) {
    final radius = BorderRadius.circular(size * 0.25);
    final monogram = DecoratedBox(
      decoration: BoxDecoration(color: Color(tileArgb), borderRadius: radius),
      child: Center(
        child: Text(
          letter,
          textScaler: TextScaler.noScaling,
          style: TextStyle(
            fontFamily: TopiaForgeBrandFonts.display,
            fontWeight: FontWeight.w800,
            fontSize: size * 0.5,
            height: 1,
            color: Color(letterArgb),
          ),
        ),
      ),
    );
    final px = (size * MediaQuery.devicePixelRatioOf(context)).round();
    return ExcludeSemantics(
      child: SizedBox.square(
        dimension: size,
        child: ClipRRect(
          borderRadius: radius,
          child: iconBytes == null
              ? monogram
              : Image.memory(
                  iconBytes!,
                  width: size,
                  height: size,
                  fit: BoxFit.cover,
                  cacheWidth: px,
                  cacheHeight: px,
                  filterQuality: FilterQuality.medium,
                  gaplessPlayback: true,
                  excludeFromSemantics: true,
                  errorBuilder: (_, _, _) => monogram,
                ),
        ),
      ),
    );
  }
}
