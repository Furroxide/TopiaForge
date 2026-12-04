import 'dart:async';
import 'dart:io';
import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:launcher_ui/launcher_ui.dart';

void main() {
  final bytes = File(
    '../../tests/fixtures/package-icons/valid-128.png',
  ).readAsBytesSync();
  Future<void> pump(WidgetTester tester, {double size = 40, Uint8List? icon}) =>
      tester.pumpWidget(
        MaterialApp(
          home: Material(
            child: MediaQuery(
              data: const MediaQueryData(
                devicePixelRatio: 2,
                textScaler: TextScaler.linear(3),
              ),
              child: Center(
                child: Row(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    PackageIconTile(
                      letter: 'Z',
                      tileArgb: 0xFF0F6A70,
                      letterArgb: 0xFFFFFFFF,
                      size: size,
                      iconBytes: icon,
                    ),
                    const Text('Zombies'),
                  ],
                ),
              ),
            ),
          ),
        ),
      );

  for (final size in [24.0, 40.0, 56.0]) {
    testWidgets('monogram at $size keeps its radius, type and semantics', (
      tester,
    ) async {
      final semantics = tester.ensureSemantics();
      try {
        await pump(tester, size: size);
        expect(tester.getSize(find.byType(PackageIconTile)), Size.square(size));
        final clip = tester.widget<ClipRRect>(
          find.descendant(
            of: find.byType(PackageIconTile),
            matching: find.byType(ClipRRect),
          ),
        );
        expect(clip.borderRadius, BorderRadius.circular(size * 0.25));
        final letter = tester.widget<Text>(find.text('Z'));
        expect(letter.textScaler, TextScaler.noScaling);
        expect(letter.style?.fontSize, size * 0.5);
        expect(letter.style?.fontWeight, FontWeight.w800);
        expect(letter.style?.fontFamily, TopiaForgeBrandFonts.display);
        expect(letter.style?.height, 1);
        expect(letter.style?.color, const Color(0xFFFFFFFF));
        final decoration = tester.widget<DecoratedBox>(
          find.descendant(
            of: find.byType(PackageIconTile),
            matching: find.byType(DecoratedBox),
          ),
        );
        expect(
          (decoration.decoration as BoxDecoration).color,
          const Color(0xFF0F6A70),
        );
        expect(find.bySemanticsLabel('Z'), findsNothing);
        expect(find.bySemanticsLabel('Zombies'), findsOneWidget);
      } finally {
        semantics.dispose();
      }
    });
  }
  testWidgets('valid bytes decode at device pixels and fill the clipped tile', (
    tester,
  ) async {
    await pump(tester, icon: bytes);
    final image = tester.widget<Image>(find.byType(Image));
    expect(image.width, 40);
    expect(image.height, 40);
    expect(image.fit, BoxFit.cover);
    expect(image.filterQuality, FilterQuality.medium);
    expect(image.gaplessPlayback, isTrue);
    expect(image.excludeFromSemantics, isTrue);
    final provider = image.image as ResizeImage;
    expect(provider.width, 80);
    expect(provider.height, 80);
    await _decoded(tester, image);
    await tester.pump();
    expect(tester.widget<RawImage>(find.byType(RawImage)).image, isNotNull);
    expect(find.text('Z'), findsNothing);
    expect(tester.takeException(), isNull);
  });
  testWidgets('a valid 33-byte header falls back when decoding fails', (
    tester,
  ) async {
    await pump(tester, icon: bytes.sublist(0, 33));
    await _decoded(tester, tester.widget<Image>(find.byType(Image)));
    await tester.pump();
    expect(find.text('Z'), findsOneWidget);
    expect(tester.getSize(find.byType(PackageIconTile)), const Size.square(40));
    expect(tester.takeException(), isNull);
  });
}

Future<void> _decoded(WidgetTester tester, Image image) async {
  await tester.runAsync(() async {
    final complete = Completer<void>();
    final stream = image.image.resolve(ImageConfiguration.empty);
    final listener = ImageStreamListener(
      (_, _) {
        if (!complete.isCompleted) complete.complete();
      },
      onError: (Object _, StackTrace? _) {
        if (!complete.isCompleted) complete.complete();
      },
    );
    stream.addListener(listener);
    try {
      await complete.future;
    } finally {
      stream.removeListener(listener);
    }
  });
}
