import 'dart:async';
import 'dart:io' show File, InternetAddress, Platform, SocketException;
import 'dart:math' as math;
import 'dart:ui' as ui;

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:flutter_bloc/flutter_bloc.dart';
import 'package:launcher_domain/launcher_domain.dart';
import 'package:launcher_ui/launcher_ui.dart';
import 'package:topiaforge_launcher_flutter/src/launcher_app.dart';
import 'package:topiaforge_launcher_flutter/src/launcher_bloc.dart';
import 'package:topiaforge_launcher_flutter/src/launcher_event.dart';
import 'package:topiaforge_launcher_flutter/src/launcher_exit.dart';
import 'package:topiaforge_launcher_flutter/src/launcher_multiplayer_state.dart';
import 'package:topiaforge_launcher_flutter/src/launcher_section.dart';
import 'package:topiaforge_launcher_flutter/src/launcher_state.dart';
import 'package:topiaforge_launcher_flutter/src/screens.dart';
import 'package:topiaforge_launcher_flutter/src/session_link_inbox.dart';

import 'golden_fonts.dart';

part 'widget_test_fakes.dart';
part 'widget_profile_transfer_test_cases.dart';
part 'widget_test_developer_repository.dart';
part 'widget_launch_fixtures.dart';
part 'widget_launch_activity_test_cases.dart';
part 'widget_launch_correlation_test_cases.dart';
part 'widget_test_developer_fake_helpers.dart';
part 'widget_test_install_fake.dart';
part 'widget_lifecycle_test_cases.dart';
part 'widget_install_test_cases.dart';
part 'widget_map_cache_test_cases.dart';
part 'widget_published_map_test_cases.dart';
part 'widget_mod_repair_test_cases.dart';
part 'widget_accessibility_test_cases.dart';
part 'widget_profile_launch_test_cases.dart';
part 'widget_home_launch_test_cases.dart';
part 'widget_target_launch_test_cases.dart';
part 'widget_test_snapshots.dart';
part 'widget_update_test_cases.dart';
part 'widget_update_test_fakes.dart';
part 'widget_reachability_test_cases.dart';
part 'widget_session_link_test_cases.dart';
part 'widget_multiplayer_fakes.dart';
part 'widget_multiplayer_bloc_test_cases.dart';
part 'widget_multiplayer_settings_test_cases.dart';
part 'widget_multiplayer_network_test_cases.dart';
part 'widget_multiplayer_layout_test_cases.dart';
part 'widget_multiplayer_privacy_test_cases.dart';
part 'widget_multiplayer_race_test_cases.dart';
part 'widget_multiplayer_golden_test_cases.dart';

void main() {
  final binding = TestWidgetsFlutterBinding.ensureInitialized();
  registerLauncherLifecycleTests();
  _registerLaunchActivityTests();
  _registerProfileTransferTests();
  registerInstallConfirmationWidgetTests();
  registerDownloadedMapCacheTests();
  registerPublishedMapTests();
  registerModRepairTests();
  registerAccessibilityWidgetTests();
  registerLauncherUpdateWidgetTests();
  registerReachabilityProbeWidgetTests();
  registerSessionLinkWidgetTests();
  registerMultiplayerBlocTests();
  registerMultiplayerSettingsWidgetTests();
  registerMultiplayerNetworkWidgetTests();
  registerMultiplayerLayoutTests();
  registerMultiplayerPrivacyTests();
  registerMultiplayerRaceTests();
  registerMultiplayerGoldenRenders();

  // Home's GlowButton pulses on a repeating AnimationController, which would
  // deadlock pumpAndSettle. Running the suite with reduced motion keeps every
  // pumpAndSettle finite and permanently exercises the reduced-motion path.
  setUp(() {
    binding.platformDispatcher.accessibilityFeaturesTestValue =
        const FakeAccessibilityFeatures(disableAnimations: true);
  });
  tearDown(() {
    binding.platformDispatcher.clearAccessibilityFeaturesTestValue();
  });

  testWidgets('renders first-run welcome hero', (tester) async {
    await tester.pumpWidget(
      TopiaForgeLauncherApp(repository: _FakeLauncherRepository()),
    );
    await tester.pumpAndSettle();

    expect(find.text('Welcome to TopiaForge modding'), findsOneWidget);
    // GlowButton renders its label uppercased.
    expect(find.text('FIND MY GAME'), findsOneWidget);
    expect(find.text('Choose the folder myself'), findsOneWidget);
    expect(find.text('Pick your mods'), findsOneWidget);
    expect(
      tester
          .widgetList<TopiaForgeLogo>(find.byType(TopiaForgeLogo))
          .map((logo) => logo.height),
      containsAll(<double>[36, 54]),
    );
    expect(
      find.descendant(
        of: find.byType(NavigationRail),
        matching: find.byType(Badge),
      ),
      findsNothing,
    );
  });

  // Home stacks the hero, profiles, and discover zones vertically; the
  // default 800x600 test window clips the lower zones, so home tests run in a
  // taller viewport to keep every target tappable.
  Future<void> pumpHome(
    WidgetTester tester,
    _FakeLauncherRepository repository,
  ) async {
    tester.view.physicalSize = const Size(1280, 2200);
    tester.view.devicePixelRatio = 1.0;
    addTearDown(tester.view.reset);
    await tester.pumpWidget(TopiaForgeLauncherApp(repository: repository));
    await tester.pumpAndSettle();
  }

  _registerProfileLaunchWidgetTests(pumpHome);
  _registerHomeLaunchTests(pumpHome);
  _registerTargetLaunchRegressions(pumpHome);

  testWidgets('home launch pad renders ready state and update pill', (
    tester,
  ) async {
    await pumpHome(
      tester,
      _FakeLauncherRepository(snapshot: _updateSnapshot()),
    );

    expect(find.text('Ready for liftoff'), findsOneWidget);
    expect(find.text('Game found'), findsOneWidget);
    // Home's systems check and the global status bar both report the runtime.
    expect(find.text('Runtime ready'), findsWidgets);
    expect(find.text('1 mod enabled'), findsOneWidget);

    // The updates pill deep-links into Browse.
    await tester.tap(find.text('1 update available'));
    await tester.pumpAndSettle();
    expect(find.text('Preview Update'), findsOneWidget);
  });

  testWidgets('sidebar badges Mods and Browse when mod updates exist', (
    tester,
  ) async {
    await tester.pumpWidget(
      TopiaForgeLauncherApp(
        repository: _FakeLauncherRepository(snapshot: _updateSnapshot()),
      ),
    );
    await tester.pumpAndSettle();

    final rail = find.byType(NavigationRail);
    expect(
      find.descendant(of: rail, matching: find.byType(Badge)),
      findsNWidgets(2),
    );
    expect(
      find.descendant(of: rail, matching: find.text('1')),
      findsNWidgets(2),
    );
  });

  testWidgets('home glow button launches the selected profile', (tester) async {
    final repository = _FakeLauncherRepository(snapshot: _updateSnapshot());
    await pumpHome(tester, repository);

    await tester.tap(find.text('LAUNCH'));
    await tester.pumpAndSettle();

    expect(repository.launchedProfileIds, ['default']);
    expect(find.textContaining('session start is unconfirmed'), findsOneWidget);
  });

  testWidgets('home shows almost-ready state and one-click runtime fix', (
    tester,
  ) async {
    final repository = _FakeLauncherRepository(
      snapshot: _readySnapshot(needsRepair: true),
    );
    await pumpHome(tester, repository);

    expect(find.text('Almost ready'), findsOneWidget);
    final glowButton = tester.widget<GlowButton>(find.byType(GlowButton));
    expect(glowButton.onPressed, isNotNull);

    await tester.tap(find.text('Runtime needs a quick fix'));
    await tester.pumpAndSettle();
    expect(repository.installOrRepairRuntimeCount, 1);
  });

  testWidgets('launch auto-repairs stale runtime before starting', (
    tester,
  ) async {
    final repository = _FakeLauncherRepository(
      snapshot: _readySnapshot(needsRepair: true),
    );
    await pumpHome(tester, repository);

    await tester.tap(find.text('LAUNCH'));
    await tester.pumpAndSettle();

    expect(repository.installOrRepairRuntimeCount, 1);
    expect(repository.launchedProfileIds, ['default']);
    expect(find.textContaining('session start is unconfirmed'), findsOneWidget);
  });

  testWidgets('bottom repair-needed chip runs runtime repair', (tester) async {
    final repository = _FakeLauncherRepository(
      snapshot: _readySnapshot(needsRepair: true),
    );
    await pumpHome(tester, repository);

    await tester.tap(find.text('Repair needed'));
    await tester.pumpAndSettle();

    expect(repository.installOrRepairRuntimeCount, 1);
    expect(find.text('Runtime ready'), findsWidgets);
  });

  testWidgets('bottom no-game chip opens Setup', (tester) async {
    await tester.pumpWidget(
      TopiaForgeLauncherApp(repository: _FakeLauncherRepository()),
    );
    await tester.pumpAndSettle();

    await tester.tap(find.text('No game selected'));
    await tester.pumpAndSettle();

    expect(find.text('Select TopiaForge'), findsOneWidget);
    expect(find.text('Detect Install'), findsOneWidget);
  });

  testWidgets('home discover rail funnels into Browse when registry is empty', (
    tester,
  ) async {
    await pumpHome(tester, _FakeLauncherRepository(snapshot: _readySnapshot()));

    expect(find.text('Find your first mod'), findsOneWidget);

    await tester.tap(find.text('Open Browse'));
    await tester.pumpAndSettle();
    expect(find.text('No local packages'), findsOneWidget);
  });

  testWidgets('home discovery rail moves framework mods below regular mods', (
    tester,
  ) async {
    await pumpHome(
      tester,
      _FakeLauncherRepository(snapshot: _discoverySnapshot()),
    );

    expect(find.text('Gameplay Mod'), findsOneWidget);
    expect(find.text('Framework Mod'), findsOneWidget);
    expect(
      tester.getTopLeft(find.text('Gameplay Mod')).dx,
      lessThan(tester.getTopLeft(find.text('Framework Mod')).dx),
    );
  });

  testWidgets(
    'browse moves framework mods below regular mods for non-dev users',
    (tester) async {
      await tester.pumpWidget(
        TopiaForgeLauncherApp(
          repository: _FakeLauncherRepository(snapshot: _discoverySnapshot()),
        ),
      );
      await tester.pumpAndSettle();

      await tester.tap(find.text('Browse'));
      await tester.pumpAndSettle();

      expect(find.text('Gameplay Mod'), findsOneWidget);
      expect(find.text('Framework Mod'), findsOneWidget);
      expect(
        tester.getTopLeft(find.text('Gameplay Mod')).dy,
        lessThan(tester.getTopLeft(find.text('Framework Mod')).dy),
      );
    },
  );

  testWidgets('browse preserves registry order for dev-mode users', (
    tester,
  ) async {
    await tester.pumpWidget(
      TopiaForgeLauncherApp(
        repository: _FakeLauncherRepository(
          snapshot: _discoverySnapshot(developerMode: true),
        ),
      ),
    );
    await tester.pumpAndSettle();

    await tester.tap(find.text('Browse'));
    await tester.pumpAndSettle();

    expect(find.text('Framework Mod'), findsOneWidget);
    expect(find.text('Gameplay Mod'), findsOneWidget);
    expect(
      tester.getTopLeft(find.text('Framework Mod')).dy,
      lessThan(tester.getTopLeft(find.text('Gameplay Mod')).dy),
    );
  });

  testWidgets('setup screen keeps launch configuration', (tester) async {
    await tester.pumpWidget(
      TopiaForgeLauncherApp(
        repository: _FakeLauncherRepository(snapshot: _updateSnapshot()),
      ),
    );
    await tester.pumpAndSettle();

    await tester.tap(find.text('Setup'));
    await tester.pumpAndSettle();

    expect(find.text('Load Order'), findsOneWidget);
    expect(find.text('Repair Runtime'), findsOneWidget);
    expect(find.text('Start in'), findsWidgets);
  });

  testWidgets('glow button pulses when animations are enabled', (tester) async {
    // Override the suite-wide reduced-motion default for this test only.
    binding.platformDispatcher.accessibilityFeaturesTestValue =
        const FakeAccessibilityFeatures();

    await tester.pumpWidget(
      TopiaForgeLauncherApp(
        repository: _FakeLauncherRepository(snapshot: _updateSnapshot()),
      ),
    );
    // Never pumpAndSettle here: the glow repeats forever. Fixed frames only.
    await tester.pump(const Duration(milliseconds: 100));
    await tester.pump(const Duration(milliseconds: 400));
    await tester.pump(const Duration(milliseconds: 400));

    expect(find.byType(GlowButton), findsOneWidget);
    expect(tester.hasRunningAnimations, isTrue);
  });

  testWidgets('developer tab is hidden until developer mode is enabled', (
    tester,
  ) async {
    await tester.pumpWidget(
      TopiaForgeLauncherApp(
        repository: _FakeLauncherRepository(),
        developerRepository: _FakeDeveloperRepository(),
      ),
    );
    await tester.pumpAndSettle();

    // Consumer default: no Developer tab.
    expect(find.text('Dev'), findsNothing);

    // Enable it from Settings.
    await tester.tap(find.text('Settings'));
    await tester.pumpAndSettle();
    final toggle = find.widgetWithText(SwitchListTile, 'Developer mode');
    await tester.ensureVisible(toggle);
    await tester.tap(toggle);
    await tester.pumpAndSettle();

    expect(find.text('Dev'), findsOneWidget);
  });

  testWidgets('renders developer workspace status', (tester) async {
    await tester.pumpWidget(
      TopiaForgeLauncherApp(
        repository: _FakeLauncherRepository(developerMode: true),
        developerRepository: _FakeDeveloperRepository(),
      ),
    );
    await tester.pumpAndSettle();

    await tester.tap(find.text('Dev'));
    await tester
        .pumpAndSettle(); // auto-loads the workspace + environment + projects

    expect(find.text('Developer'), findsOneWidget);

    // The VCC-style Projects pane now sits above the project panes; scroll each target into the built range.
    final scrollable = _devScrollable();
    await tester.scrollUntilVisible(
      find.text('Creator Mod'),
      120,
      scrollable: scrollable,
    );
    expect(find.text('Creator Mod'), findsOneWidget);
    await tester.scrollUntilVisible(
      find.text('Resolve / Restore'),
      120,
      scrollable: scrollable,
    );
    expect(find.text('Resolve / Restore'), findsOneWidget);

    await tester.scrollUntilVisible(
      find.text('api.mod 1.0.0: ref/Api.dll'),
      160,
      scrollable: scrollable,
    );
    expect(find.text('api.mod 1.0.0: ref/Api.dll'), findsOneWidget);
  });

  testWidgets('developer environment pane shows tool status', (tester) async {
    await tester.pumpWidget(
      TopiaForgeLauncherApp(
        repository: _FakeLauncherRepository(developerMode: true),
        developerRepository: _FakeDeveloperRepository(),
      ),
    );
    await tester.pumpAndSettle();

    await tester.tap(find.text('Dev'));
    await tester.pumpAndSettle(); // environment auto-populates on Dev open

    // The Environment pane sits below the Project pane; scroll it into the built range.
    await tester.scrollUntilVisible(
      find.text('Environment'),
      200,
      scrollable: _devScrollable(),
    );
    expect(find.text('Environment'), findsOneWidget);
    expect(find.text('Toolchain ready'), findsOneWidget);
    expect(find.text('.NET SDK — v8.0.100'), findsOneWidget);
  });

  testWidgets('setup button runs runSetup', (tester) async {
    final developer = _FakeDeveloperRepository();
    await tester.pumpWidget(
      TopiaForgeLauncherApp(
        repository: _FakeLauncherRepository(developerMode: true),
        developerRepository: developer,
      ),
    );
    await tester.pumpAndSettle();

    await tester.tap(find.text('Dev'));
    await tester.pumpAndSettle();

    final setupButton = find.widgetWithText(FilledButton, 'Setup / Auto-fix');
    await tester.scrollUntilVisible(
      setupButton,
      120,
      scrollable: _devScrollable(),
    );
    await tester.ensureVisible(setupButton);
    await tester.pumpAndSettle();
    await tester.tap(setupButton);
    await tester.pumpAndSettle();

    expect(developer.runSetupCount, 1);
    expect(
      find.textContaining('Ensured the developer data folder'),
      findsWidgets,
    );
  });

  testWidgets('shows available updates for installed mods', (tester) async {
    await tester.pumpWidget(
      TopiaForgeLauncherApp(
        repository: _FakeLauncherRepository(snapshot: _updateSnapshot()),
      ),
    );
    await tester.pumpAndSettle();

    await tester.tap(find.text('Mods'));
    await tester.pumpAndSettle();

    expect(find.text('Update'), findsWidgets);
    expect(find.text('Update available'), findsOneWidget);
    expect(
      find.byTooltip(
        'TopiaForge must be relaunched before this pending mod change is applied to the running game. This clears after the loader starts with the current mod state.',
      ),
      findsWidgets,
    );
    await tester.scrollUntilVisible(
      find.text('Preview Update'),
      160,
      scrollable: find.byType(Scrollable).last,
    );
    expect(find.text('Preview Update'), findsOneWidget);

    await tester.tap(find.text('Browse'));
    await tester.pumpAndSettle();

    expect(find.text('Update'), findsOneWidget);
    expect(find.text('Preview Update'), findsOneWidget);
  });
}
