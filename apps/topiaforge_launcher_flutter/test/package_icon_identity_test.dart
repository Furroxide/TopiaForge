import 'dart:async';
import 'dart:io';
import 'dart:ui' as ui;

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:launcher_domain/launcher_domain.dart';
import 'package:topiaforge_launcher_flutter/src/launcher_state.dart';
import 'package:topiaforge_launcher_flutter/src/package_icon_for.dart';

void main() {
  testWidgets('a newly selected package never paints the previous package', (
    tester,
  ) async {
    final first = PackageIconImage.tryFrom(
      File(
        '../../tests/fixtures/package-icons/valid-128.png',
      ).readAsBytesSync(),
    )!;
    final second = PackageIconImage.tryFrom(
      File(
        '../../tests/fixtures/package-icons/valid-512.png',
      ).readAsBytesSync(),
    )!;
    final state = LauncherState.initial().copyWith(
      packageIcons: {'example.first': first, 'example.second': second},
    );
    final cache = PaintingBinding.instance.imageCache;
    final frames = <Completer<ImageInfo>>[];
    for (final image in [first, second]) {
      final provider = ResizeImage(
        MemoryImage(image.bytes),
        width: 40,
        height: 40,
      );
      final key = await provider.obtainKey(ImageConfiguration.empty);
      final frame = Completer<ImageInfo>();
      frames.add(frame);
      cache.putIfAbsent(key, () => OneFrameImageStreamCompleter(frame.future));
    }

    ui.Image pixel(Color color) {
      final recorder = ui.PictureRecorder();
      ui.Canvas(recorder).drawColor(color, ui.BlendMode.src);
      final picture = recorder.endRecording();
      final result = picture.toImageSync(1, 1);
      picture.dispose();
      return result;
    }

    Widget show(String id) => MaterialApp(
      home: MediaQuery(
        data: const MediaQueryData(devicePixelRatio: 1),
        child: Center(
          child: packageIconFor(
            state,
            packageId: id,
            displayName: id,
            size: 40,
          ),
        ),
      ),
    );
    ui.Image? currentPixels() {
      final images = tester.widgetList<RawImage>(find.byType(RawImage));
      return images.isEmpty ? null : images.single.image;
    }

    final firstPixels = pixel(Colors.green);
    final secondPixels = pixel(Colors.blue);
    addTearDown(firstPixels.dispose);
    addTearDown(secondPixels.dispose);
    await tester.pumpWidget(show('example.first'));
    frames.first.complete(ImageInfo(image: firstPixels.clone()));
    await tester.pump();
    await tester.pump();
    expect(currentPixels()?.isCloneOf(firstPixels), isTrue);
    await tester.pumpWidget(show('example.second'));
    final showedFirstBeforeSecondDecoded =
        currentPixels()?.isCloneOf(firstPixels) ?? false;
    frames.last.complete(ImageInfo(image: secondPixels.clone()));
    await tester.pump();
    await tester.pump();
    final showedSecondAfterDecode =
        currentPixels()?.isCloneOf(secondPixels) ?? false;
    expect(
      showedFirstBeforeSecondDecoded,
      isFalse,
      reason:
          'The previous package is visible beneath the new package identity.',
    );
    expect(
      showedSecondAfterDecode,
      isTrue,
      reason: 'The second prepared frame must paint once decoded.',
    );
  });
}
