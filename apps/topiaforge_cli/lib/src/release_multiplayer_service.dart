import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:path/path.dart' as p;

import 'bounded_file_reader.dart';
import 'release_package_models.dart';

/// The service prerelease clients use.
const stagingMultiplayerOrigin = 'https://mp-staging.topiaforge.dev';

/// The service stable clients use.
const productionMultiplayerOrigin = 'https://mp.topiaforge.dev';

/// The service for a release [environment]: `production` or `staging`.
String multiplayerOriginFor(String environment) => environment == 'production'
    ? productionMultiplayerOrigin
    : stagingMultiplayerOrigin;

/// Fails a release package whose launcher has no multiplayer service.
///
/// The service's origin is compiled into the launcher, which hands it to the
/// game. A launcher built without one starts, renders and passes every other
/// package check, and its players can neither host nor join over the Internet.
///
/// Only the launcher's compiled code is read. The CLI holds both origins for
/// building packages, so finding one there would prove nothing.
class LauncherMultiplayerServiceCheck {
  const LauncherMultiplayerServiceCheck(this.platform);

  final ReleasePackagePlatform platform;

  /// Requires a service in the launcher under [launcherRoot]: the `launcher`
  /// folder, or `TopiaForge.app` on macOS.
  void assertConfigured(String launcherRoot) {
    final code = File(
      p.joinAll([
        launcherRoot,
        ...switch (platform) {
          ReleasePackagePlatform.windows => const ['data', 'app.so'],
          ReleasePackagePlatform.linux => const ['lib', 'libapp.so'],
          ReleasePackagePlatform.macos => const [
            'Contents',
            'Frameworks',
            'App.framework',
            'Versions',
            'A',
            'App',
          ],
        },
      ]),
    );
    if (!code.existsSync()) {
      throw StateError('The launcher package has no compiled launcher code.');
    }
    final bytes = readBoundedRegularFileSync(
      code,
      maxBytes: CliFileLimits.package,
    );
    if (!_contains(bytes, stagingMultiplayerOrigin) &&
        !_contains(bytes, productionMultiplayerOrigin)) {
      throw StateError(
        'The launcher was built without a multiplayer service, so its players '
        'could not host or join over the Internet. Build it with '
        'tools/multiplayer-build.py.',
      );
    }
  }

  static bool _contains(Uint8List bytes, String text) {
    final wanted = ascii.encode(text);
    final last = bytes.length - wanted.length;
    outer:
    for (var start = 0; start <= last; start++) {
      for (var index = 0; index < wanted.length; index++) {
        if (bytes[start + index] != wanted[index]) continue outer;
      }
      return true;
    }
    return false;
  }
}
