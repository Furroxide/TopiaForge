/// The first-party package icons, drawn as code.
library;

import 'src/gravity_gun.dart';
import 'src/kit.dart';
import 'src/opposite_day.dart';
import 'src/sandbox.dart';
import 'src/worlds.dart';
import 'src/zombies.dart';

export 'src/contact_sheet.dart' show buildContactSheet;
export 'src/kit.dart' show Kit, PackageIconPainter;
export 'src/png.dart';

/// One first-party package and the painter that draws its icon.
class PackageIcon {
  const PackageIcon(this.package, this.painter);

  /// The package folder under `mods/`.
  final String package;

  final PackageIconPainter painter;

  /// Where the icon lives, relative to the repository root. Each manifest
  /// names it as `assets/icon.png`.
  String get repositoryPath => 'mods/$package/assets/icon.png';
}

/// The five first-party packages players meet by name.
const List<PackageIcon> packageIcons = [
  PackageIcon('TopiaForge.Zombies', ZombiesIcon()),
  PackageIcon('TopiaForge.Sandbox', SandboxIcon()),
  PackageIcon('TopiaForge.Worlds', WorldsIcon()),
  PackageIcon('TopiaForge.GravityGun', GravityGunIcon()),
  PackageIcon('TopiaForge.OppositeDay', OppositeDayIcon()),
];
