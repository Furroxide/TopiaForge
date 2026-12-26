import 'dart:io';

import 'package:path/path.dart' as p;
import 'package:test/test.dart';
import 'package:topiaforge/src/release_multiplayer_service.dart';
import 'package:topiaforge/src/release_package_models.dart';

void main() {
  late Directory temp;

  setUp(() => temp = Directory.systemTemp.createTempSync('tf-mp-service-'));
  tearDown(() => temp.deleteSync(recursive: true));

  const code = {
    ReleasePackagePlatform.windows: 'data/app.so',
    ReleasePackagePlatform.linux: 'lib/libapp.so',
    ReleasePackagePlatform.macos:
        'Contents/Frameworks/App.framework/Versions/A/App',
  };

  void writeCode(ReleasePackagePlatform platform, String text) {
    File(p.join(temp.path, p.normalize(code[platform]!)))
      ..createSync(recursive: true)
      ..writeAsStringSync(text);
  }

  for (final platform in ReleasePackagePlatform.values) {
    final check = LauncherMultiplayerServiceCheck(platform);

    for (final origin in const [
      stagingMultiplayerOrigin,
      productionMultiplayerOrigin,
    ]) {
      test('accepts a ${platform.id} launcher that uses $origin', () {
        writeCode(platform, 'compiled\u0000$origin\u0000code');
        check.assertConfigured(temp.path);
      });
    }

    test('refuses a ${platform.id} launcher built without a service', () {
      writeCode(platform, 'compiled code naming https://topiaforge.dev only');
      expect(
        () => check.assertConfigured(temp.path),
        throwsA(
          isA<StateError>().having(
            (error) => error.message,
            'message',
            contains('without a multiplayer service'),
          ),
        ),
      );
    });

    test('refuses a ${platform.id} package without launcher code', () {
      expect(
        () => check.assertConfigured(temp.path),
        throwsA(isA<StateError>()),
      );
    });
  }
}
