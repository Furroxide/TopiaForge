import 'dart:typed_data';

import 'models.dart';
import 'package_icon.dart';

/// Validated PNG bytes. A decoder can still refuse a passing header.
final class PackageIconImage {
  PackageIconImage._(this.bytes, this.side);

  /// Null unless [bytes] passes [PackageIcon.check].
  static PackageIconImage? tryFrom(Uint8List bytes) {
    final check = PackageIcon.check(bytes);
    if (!check.isValid) return null;
    // Own the backing storage too: a caller cannot change a validated image.
    return PackageIconImage._(
      Uint8List.fromList(bytes).asUnmodifiableView(),
      check.width!,
    );
  }

  final Uint8List bytes;
  final int side;
}

abstract interface class PackageIconRepository {
  /// Reads the declared icon below [mod]'s package folder. Never throws.
  Future<PackageIconImage?> loadPackageIcon(InstalledMod mod);
}
