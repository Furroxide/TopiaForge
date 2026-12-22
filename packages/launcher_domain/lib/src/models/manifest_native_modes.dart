part of '../models.dart';

/// How a package affects Robotopia's own modes: the demo, the saved game and
/// level select that the game's main menu offers.
///
/// Mirrors `NativeModesEffect` in `src/TopiaForge.ModManager.Core`. The shared
/// cases under `tests/fixtures/native-modes` keep the two resolvers equal.
enum NativeModesEffect {
  /// Robotopia's own modes play as normal while the package is loaded.
  unaffected('unaffected'),

  /// The package changes Robotopia's own modes. That may be its purpose.
  modified('modified'),

  /// Robotopia's own modes must not run while the package is loaded.
  unsupported('unsupported');

  const NativeModesEffect(this.wireName);

  /// The value as written in a manifest's `nativeModes` field.
  final String wireName;

  /// Every accepted manifest value, in declaration order.
  static List<String> get wireNames => [
    for (final effect in values) effect.wireName,
  ];

  /// The effect [value] names, or null for any other value.
  static NativeModesEffect? tryParse(Object? value) {
    for (final effect in values) {
      if (effect.wireName == value) return effect;
    }
    return null;
  }
}

const _nativeModesValueMessage =
    'nativeModes must be unaffected, modified or unsupported.';
