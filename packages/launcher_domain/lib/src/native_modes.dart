/// What a set of packages means for Robotopia's own modes: the demo, the saved
/// game and level select on the game's main menu.
///
/// Mirrors `NativeModesPolicy` in `src/TopiaForge.ModManager.Core`. The cases
/// under `tests/fixtures/native-modes` run against both resolvers.
library;

import 'models.dart';

/// Where a package's effect on Robotopia's own modes came from.
enum NativeModesSource {
  /// The manifest declares `nativeModes`.
  declared('declared'),

  /// The package is client-local, which performs no shared-world mutation.
  clientLocal('client-local'),

  /// The package declares contributions, whose games start in a session.
  contributions('contributions'),

  /// Nothing else applied, so the package counts as changing them.
  conservativeDefault('default');

  const NativeModesSource(this.wireName);

  /// The name the shared fixtures use.
  final String wireName;
}

/// One package's effect on Robotopia's own modes, declared or inferred.
final class PackageNativeModes {
  const PackageNativeModes({
    required this.packageId,
    required this.displayName,
    required this.effect,
    required this.source,
  });

  /// Reads [manifest]'s declared value, or infers one when it declares none.
  ///
  /// A client-local package and a package with contributions count as
  /// unaffected. Every other package counts as modified until its author says
  /// otherwise: a wrong "modified" costs a save copy and a label, while a wrong
  /// "unaffected" would leave the player's save unprotected.
  factory PackageNativeModes.of(ModManifest manifest) {
    final declared = manifest.declaredNativeModes;
    final (effect, source) = switch (declared) {
      final NativeModesEffect value => (value, NativeModesSource.declared),
      null when manifest.multiplayer?.mode == ModMultiplayerMode.clientLocal =>
        (NativeModesEffect.unaffected, NativeModesSource.clientLocal),
      null when manifest.contributions?.isEmpty == false => (
        NativeModesEffect.unaffected,
        NativeModesSource.contributions,
      ),
      null => (
        NativeModesEffect.modified,
        NativeModesSource.conservativeDefault,
      ),
    };
    return PackageNativeModes(
      packageId: manifest.id,
      displayName: manifest.name.trim().isEmpty ? manifest.id : manifest.name,
      effect: effect,
      source: source,
    );
  }

  final String packageId;
  final String displayName;
  final NativeModesEffect effect;
  final NativeModesSource source;

  /// Whether the author left the value to inference.
  bool get isInferred => source != NativeModesSource.declared;

  /// One plain note for the package's author: the value, where it came from,
  /// and what to declare when the inference is wrong.
  String get authorNote => switch (source) {
    NativeModesSource.declared =>
      "Robotopia's own modes: ${effect.wireName}, as declared.",
    NativeModesSource.clientLocal =>
      "Robotopia's own modes: unaffected, inferred because the package is "
          'client-local. Declare "nativeModes" if it changes the demo, the '
          'saved game or level select.',
    NativeModesSource.contributions =>
      "Robotopia's own modes: unaffected, inferred because the package's "
          'games start in their own sessions. Declare "nativeModes": '
          '"modified" if it also changes the demo, the saved game or level '
          'select.',
    NativeModesSource.conservativeDefault =>
      "Robotopia's own modes: modified, inferred because nothing says "
          'otherwise. Declare "nativeModes": "unaffected" if the package never '
          'changes the demo, the saved game or level select.',
  };
}

/// The effect a whole profile has on Robotopia's own modes.
///
/// One unsupported package turns them off; otherwise one modifying package
/// marks them as modded; otherwise they play as normal.
final class NativeModesDecision {
  const NativeModesDecision._(this.effect, this.packages);

  /// The decision for a profile that loads no packages, such as Safe Mode.
  static const none = NativeModesDecision._(NativeModesEffect.unaffected, []);

  /// Resolves the decision for the packages a launch will load.
  factory NativeModesDecision.resolve(Iterable<ModManifest> manifests) {
    final packages = [
      for (final manifest in manifests) PackageNativeModes.of(manifest),
    ]..sort(_displayOrder);
    final effect =
        packages.any((item) => item.effect == NativeModesEffect.unsupported)
        ? NativeModesEffect.unsupported
        : packages.any((item) => item.effect == NativeModesEffect.modified)
        ? NativeModesEffect.modified
        : NativeModesEffect.unaffected;
    return NativeModesDecision._(effect, List.unmodifiable(packages));
  }

  /// The profile's effect on Robotopia's own modes.
  final NativeModesEffect effect;

  /// Every package, in display order.
  final List<PackageNativeModes> packages;

  /// The packages behind [effect], in display order. Empty when the profile
  /// leaves Robotopia's own modes unaffected: there is nothing to name.
  List<PackageNativeModes> get reasons => effect == NativeModesEffect.unaffected
      ? const []
      : [
          for (final item in packages)
            if (item.effect == effect) item,
        ];

  /// Whether the player can start Robotopia's own modes at all.
  bool get allowsNativeModes => effect != NativeModesEffect.unsupported;
}

/// Display order: case-insensitive name, then package ID, so both resolvers
/// produce the same list for the same packages.
int _displayOrder(PackageNativeModes left, PackageNativeModes right) {
  final byName = left.displayName.toLowerCase().compareTo(
    right.displayName.toLowerCase(),
  );
  return byName != 0 ? byName : left.packageId.compareTo(right.packageId);
}
