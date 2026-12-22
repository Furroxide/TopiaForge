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
  /// A package with contributions counts as unaffected, because its games
  /// start inside a session scope. Every other package counts as modified
  /// until its author says otherwise, and so does one that declares a value
  /// that is not one of the three, even an empty one: a wrong "modified" costs
  /// a save copy and a label, while a wrong "unaffected" would leave the
  /// player's save unprotected.
  factory PackageNativeModes.of(ModManifest manifest) {
    final declared = manifest.declaredNativeModes;
    final (effect, source) = switch (declared) {
      final NativeModesEffect value => (value, NativeModesSource.declared),
      null
          when !manifest.nativeModesIsPresent &&
              manifest.contributions?.isEmpty == false =>
        (NativeModesEffect.unaffected, NativeModesSource.contributions),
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

/// The note `topiaforge check package` and `topiaforge dev` print for
/// [manifest]: the author note, or, for a declared value that is not one of
/// the three, empty and non-string values included, that it is invalid.
///
/// A package that declares `unaffected`, has no games of its own and asks for
/// a capability that changes gameplay also gets a reminder to check the value.
/// It is a reminder, not a warning: a framework such as Chronos holds those
/// capabilities for the packages that call it.
String nativeModesNote(ModManifest manifest) {
  if (manifest.nativeModesIsPresent && manifest.declaredNativeModes == null) {
    return "Robotopia's own modes: the declared nativeModes value is not "
        'unaffected, modified or unsupported.';
  }
  final package = PackageNativeModes.of(manifest);
  final gameplay = {
    for (final capability in manifest.capabilities)
      if (_gameplayCapabilities.contains(capability)) capability,
  }.toList();
  if (package.source != NativeModesSource.declared ||
      package.effect != NativeModesEffect.unaffected ||
      manifest.contributions?.isEmpty == false ||
      gameplay.isEmpty) {
    return package.authorNote;
  }
  return '${package.authorNote} It also asks for ${_joined(gameplay)}. If it '
      'uses them on its own in the demo, the saved game or level select, '
      'rather than only when another package asks, declare "nativeModes": '
      '"modified".';
}

/// Capabilities that let a package change Robotopia's gameplay by itself.
const _gameplayCapabilities = {
  'navigation',
  'physics',
  'player-control',
  'robot-spawning',
  'scene-management',
  'time',
};

String _joined(List<String> items) => items.length == 1
    ? items.single
    : '${items.sublist(0, items.length - 1).join(', ')} and ${items.last}';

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

/// Display order: the name with only ASCII letters folded to lower case, then
/// the package ID, both compared by UTF-16 code unit. Folding only ASCII keeps
/// the order identical in the C# resolver, whatever each runtime's Unicode
/// tables say.
int _displayOrder(PackageNativeModes left, PackageNativeModes right) {
  final byName = _asciiLower(
    left.displayName,
  ).compareTo(_asciiLower(right.displayName));
  return byName != 0 ? byName : left.packageId.compareTo(right.packageId);
}

String _asciiLower(String value) => String.fromCharCodes([
  for (final unit in value.codeUnits)
    unit >= 0x41 && unit <= 0x5A ? unit + 0x20 : unit,
]);
