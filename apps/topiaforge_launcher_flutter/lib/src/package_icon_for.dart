import 'package:flutter/widgets.dart';
import 'package:launcher_domain/launcher_domain.dart';
import 'package:launcher_ui/launcher_ui.dart';

import 'launcher_state.dart';

/// Maps installed package state to the shared decorative tile, without I/O.
Widget packageIconFor(
  LauncherState state, {
  required String packageId,
  required String displayName,
  required double size,
}) {
  final id = packageId.toLowerCase();
  for (final mod in state.installedMods) {
    if (mod.id.toLowerCase() == id) {
      displayName = mod.name;
      break;
    }
  }
  final monogram = PackageMonogram.of(
    displayName: displayName,
    packageId: packageId,
  );
  return PackageIconTile(
    // A changed package or validated image must not retain another image's
    // decoded frame while its own decoder is pending.
    key: ValueKey((id, state.packageIcons[id])),
    letter: monogram.letter,
    tileArgb: monogram.colors.tileArgb,
    letterArgb: monogram.colors.letterArgb,
    size: size,
    iconBytes: state.packageIcons[id]?.bytes,
  );
}
