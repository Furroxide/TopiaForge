import 'dart:convert';

import 'package:launcher_domain/launcher_domain.dart';
import 'package:test/test.dart';

void main() {
  group('Copy my save before launch', () {
    test('is on for a new profile and writes nothing while on', () {
      const settings = LaunchSettings();
      expect(settings.copySaveBeforeLaunch, isTrue);
      expect(settings.toJson(), {'safeMode': false});
    });

    test('reads as on in a profile saved before the setting existed', () {
      final profile = LauncherProfile.fromJson({
        'id': 'party',
        'name': 'Party night',
        'launchSettings': {'safeMode': false},
      });
      expect(profile.launchSettings.copySaveBeforeLaunch, isTrue);
      expect(
        LauncherProfile.fromJson(const {
          'id': 'bare',
          'name': 'Bare',
        }).launchSettings.copySaveBeforeLaunch,
        isTrue,
      );
    });

    test('persists off with the profile and reads it back', () {
      final profile = const LauncherProfile(id: 'party', name: 'Party night')
          .copyWith(
            launchSettings: const LaunchSettings(
              safeMode: true,
            ).copyWith(copySaveBeforeLaunch: false),
          );
      final json = jsonDecode(jsonEncode(profile.toJson()));
      expect(json['launchSettings'], {
        'safeMode': true,
        'copySaveBeforeLaunch': false,
      });
      final read = LauncherProfile.fromJson(json as Map<String, Object?>);
      expect(read.launchSettings.copySaveBeforeLaunch, isFalse);
      expect(read.launchSettings.safeMode, isTrue);
    });

    test('an explicit on reads as on and is written as the default', () {
      final settings = LaunchSettings.fromJson({
        'safeMode': false,
        'copySaveBeforeLaunch': true,
      });
      expect(settings.copySaveBeforeLaunch, isTrue);
      expect(settings.toJson().containsKey('copySaveBeforeLaunch'), isFalse);
    });

    test('other changes keep it', () {
      const off = LaunchSettings(copySaveBeforeLaunch: false);
      expect(off.copyWith(safeMode: true).copySaveBeforeLaunch, isFalse);
      expect(
        off.copyWith(extraArguments: const ['--windowed']).copySaveBeforeLaunch,
        isFalse,
      );
    });

    test('anything but a boolean is refused', () {
      expect(
        () => LaunchSettings.fromJson({'copySaveBeforeLaunch': 'no'}),
        throwsA(
          isA<FormatException>().having(
            (error) => error.message,
            'message',
            'Profile copySaveBeforeLaunch must be a boolean.',
          ),
        ),
      );
    });
  });
}
