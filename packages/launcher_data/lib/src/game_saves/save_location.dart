part of '../game_saves.dart';

/// Robotopia's own per-user data folder, as the game names it, under Unity's
/// per-user data root: the company folder, then the product folder.
const _gameDataFolder = 'Tomato Cake/robotopia';

/// Where Robotopia keeps the save the launcher protects.
///
/// The save is exactly one file, [fileName], named from observing build 2640
/// by file name only; its contents are never parsed. Nothing else in the
/// game's per-user folder is ever read, copied or moved: it also holds the
/// player's sign-in (`robo_token.json`), analytics and crash state (`PostHog`,
/// `Sentry`, `SentryNative`) and logs (`*.log`). The launcher lists the
/// folder's names only to remove its own leftovers, by their exact names.
final class GameSaveLocation {
  /// The save in [folder]; tests pass a temporary folder.
  const GameSaveLocation(String this.folder, {this.verified = true});

  const GameSaveLocation._none() : folder = null, verified = false;

  /// Where the launcher cannot find Robotopia's save. A launch whose mods
  /// change Robotopia's own modes reports [SaveCopyStatus.unsupported].
  static const unsupported = GameSaveLocation._none();

  /// The save of the user running the launcher, at Unity's per-user data
  /// path for this operating system.
  ///
  /// - Windows: `%USERPROFILE%\AppData\LocalLow`, observed on build 2640.
  /// - macOS: `~/Library/Application Support`. Unverified: no macOS build
  ///   has been observed, so this is Unity's documented location only.
  /// - Linux, including Proton, and anything else: unsupported.
  factory GameSaveLocation.forThisComputer({
    Map<String, String>? environment,
    String? operatingSystem,
  }) {
    final values = environment ?? Platform.environment;
    final game = _gameDataFolder.split('/');
    switch (operatingSystem ?? Platform.operatingSystem) {
      case 'windows':
        final home = values['USERPROFILE'] ?? '';
        if (home.isEmpty) return unsupported;
        return GameSaveLocation(
          p.windows.joinAll([home, 'AppData', 'LocalLow', ...game]),
        );
      case 'macos':
        final home = values['HOME'] ?? '';
        if (home.isEmpty) return unsupported;
        // Unverified: Unity's persistent data path on macOS, not observed.
        return GameSaveLocation(
          p.posix.joinAll([home, 'Library', 'Application Support', ...game]),
          verified: false,
        );
      default:
        return unsupported;
    }
  }

  /// The one file in the game's folder that is Robotopia's save.
  static const fileName = 'player_data.json.gz';

  /// The game's per-user folder, or null where it is unknown.
  final String? folder;

  /// Whether the location was observed on a real build.
  final bool verified;

  bool get supported => folder != null;

  /// Robotopia's save: the only file the launcher touches in [folder].
  File? get saveFile => switch (folder) {
    final folder? => File(p.join(folder, fileName)),
    null => null,
  };
}
