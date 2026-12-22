import 'dart:io';

import 'package:flutter/services.dart';

/// Render review screens with the launcher fonts. The test engine has no
/// system font fallback, so missing families otherwise draw solid boxes.
Future<void> loadGoldenFonts() async {
  const body = 'packages/launcher_ui/fonts/Quicksand-VariableFont_wght.ttf';
  for (final (family, asset) in [
    ('MaterialIcons', 'fonts/MaterialIcons-Regular.otf'),
    ('FlutterTest', body),
    ('packages/launcher_ui/TopiaForgeQuicksand', body),
    (
      'packages/launcher_ui/TopiaForgeAudiowide',
      'packages/launcher_ui/fonts/Audiowide-Regular.ttf',
    ),
  ]) {
    await (FontLoader(family)..addFont(rootBundle.load(asset))).load();
  }

  // Use the installed Windows face for checksums and logs. Other test
  // hosts can still review the text using the launcher's body font.
  final windows = Platform.environment['SystemRoot'];
  final mono = Platform.isWindows && windows != null
      ? File('$windows/Fonts/consola.ttf')
      : null;
  final font = mono != null && await mono.exists()
      ? mono.readAsBytes().then((bytes) => ByteData.sublistView(bytes))
      : rootBundle.load(body);
  await (FontLoader('Consolas')..addFont(font)).load();
}
