import 'package:file_selector/file_selector.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_bloc/flutter_bloc.dart';
import 'package:launcher_domain/launcher_domain.dart';
import 'package:launcher_ui/launcher_ui.dart';

import 'launcher_bloc.dart';
import 'launcher_build.dart';
import 'launcher_event.dart';
import 'launcher_multiplayer_state.dart';
import 'launcher_section.dart';
import 'launcher_state.dart';
import 'package_icon_for.dart';

part 'screens/browse_profiles_screen.dart';
part 'screens/developer_screen.dart';
part 'screens/developer_environment_pane.dart';
part 'screens/developer_packages_pane.dart';
part 'screens/developer_reachability_pane.dart';
part 'screens/diagnostics_network_pane.dart';
part 'screens/direct_connect_dialog.dart';
part 'screens/diagnostics_settings_screen.dart';
part 'screens/game_save_restore.dart';
part 'screens/game_save_rows.dart';
part 'screens/home_discovery.dart';
part 'screens/home_first_run.dart';
part 'screens/home_launch_pane.dart';
part 'screens/hosting_dialog.dart';
part 'screens/hosting_fields.dart';
part 'screens/server_cleanup_dialog.dart';
part 'screens/launch_target_controls.dart';
part 'screens/home_profiles.dart';
part 'screens/home_screen.dart';
part 'screens/join_consent_sheet.dart';
part 'screens/join_failure_card.dart';
part 'screens/join_flow_dialog.dart';
part 'screens/join_host_served_section.dart';
part 'screens/join_progress_view.dart';
part 'screens/mods_screen.dart';
part 'screens/mod_version_status.dart';
part 'screens/native_modes_copy.dart';
part 'screens/profile_mod_selection.dart';
part 'screens/setup_screen.dart';
part 'screens/published_map_source_pane.dart';
part 'screens/settings_screen.dart';
part 'screens/settings_map_cache.dart';
part 'screens/settings_launcher_update_pane.dart';
part 'screens/settings_multiplayer_pane.dart';
part 'screens/settings_multiplayer_sections.dart';
part 'screens/screen_dialog_helpers.dart';
part 'screens/screen_helpers.dart';

class LauncherBody extends StatelessWidget {
  const LauncherBody({super.key, required this.state});

  final LauncherState state;

  @override
  Widget build(BuildContext context) {
    return switch (state.section) {
      LauncherSection.home => HomeScreen(state: state),
      LauncherSection.setup => SetupScreen(state: state),
      LauncherSection.mods => ModsScreen(state: state),
      LauncherSection.browse => BrowseScreen(state: state),
      LauncherSection.profiles => ProfilesScreen(state: state),
      LauncherSection.developer => DeveloperScreen(state: state),
      LauncherSection.diagnostics => DiagnosticsScreen(state: state),
      LauncherSection.settings => SettingsScreen(state: state),
    };
  }
}
