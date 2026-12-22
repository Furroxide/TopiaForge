import 'dart:async';
import 'dart:convert';
import 'dart:io' show FileSystemException;

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:launcher_domain/launcher_domain.dart';
import 'package:launcher_ui/launcher_ui.dart';
import 'package:topiaforge_launcher_flutter/src/launcher_app.dart';

part 'front_door_fakes.dart';
part 'front_door_package_icon_test_cases.dart';
part 'front_door_modes_test_cases.dart';
part 'front_door_saves_test_cases.dart';
part 'front_door_relaunch_test_cases.dart';

void main() {
  final binding = TestWidgetsFlutterBinding.ensureInitialized();
  // Home's launch button pulses forever; reduced motion keeps every
  // pumpAndSettle finite.
  setUp(() {
    binding.platformDispatcher.accessibilityFeaturesTestValue =
        const FakeAccessibilityFeatures(disableAnimations: true);
  });
  tearDown(binding.platformDispatcher.clearAccessibilityFeaturesTestValue);

  _registerNativeModesTests();
  _registerPackageIconPlacementTests();
  _registerGameSaveTests();
  _registerRelaunchTests();
}
