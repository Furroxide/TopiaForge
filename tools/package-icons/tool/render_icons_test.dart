// Writes the first-party package icons. It lives outside test/ so a normal
// `flutter test` never runs it. From tools/package-icons:
//
//   flutter test tool/render_icons_test.dart
//   flutter test tool/render_icons_test.dart --dart-define=PACKAGE_ICONS_SHEET=<png path>
//
// The second form also writes a contact sheet of every icon at 512, 96 and
// 40 pixels on light and dark backgrounds.
import 'dart:io';
import 'dart:typed_data';

import 'package:flutter_test/flutter_test.dart';
import 'package:package_icons/package_icons.dart';
import 'package:package_icons/src/output_paths.dart';

const String _sheetPath = String.fromEnvironment('PACKAGE_ICONS_SHEET');

void main() {
  test('render the first-party package icons', () async {
    final root = _repositoryRoot();
    if (_sheetPath.isNotEmpty) {
      checkContactSheetPath(
        File(_sheetPath),
        packageIcons.map((icon) => File('${root.path}/${icon.repositoryPath}')),
      );
    }
    final rendered = <Uint8List>[];
    for (final icon in packageIcons) {
      final bytes = await renderPng(icon.painter);
      checkIconContract(bytes);
      final file = File('${root.path}/${icon.repositoryPath}');
      file.parent.createSync(recursive: true);
      file.writeAsBytesSync(bytes);
      rendered.add(bytes);
    }
    if (_sheetPath.isNotEmpty) {
      final sheetBytes = await buildContactSheet(rendered);
      final sheet = File(_sheetPath);
      checkContactSheetPath(
        sheet,
        packageIcons.map((icon) => File('${root.path}/${icon.repositoryPath}')),
      );
      sheet
        ..parent.createSync(recursive: true)
        ..writeAsBytesSync(sheetBytes);
    }
  });
}

Directory _repositoryRoot() {
  var directory = Directory.current.absolute;
  while (!File('${directory.path}/TopiaForge.slnx').existsSync()) {
    final parent = directory.parent;
    if (parent.path == directory.path) {
      throw StateError(
        'Run the renderer from inside the TopiaForge repository.',
      );
    }
    directory = parent;
  }
  return directory;
}
