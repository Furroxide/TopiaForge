import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:archive/archive.dart';
import 'package:crypto/crypto.dart';
import 'package:path/path.dart' as p;
import 'package:test/test.dart';

part 'topiaforge_cli_test_harness.dart';
part 'topiaforge_cli_acceptance_cases.dart';
part 'topiaforge_cli_creator_content_cases.dart';
part 'topiaforge_cli_core_cases.dart';
part 'topiaforge_cli_migration_cases.dart';
part 'topiaforge_cli_dev_cases.dart';
part 'topiaforge_cli_world_cases.dart';
part 'topiaforge_cli_world_contract_cases.dart';
part 'topiaforge_cli_registry_cases.dart';
part 'topiaforge_cli_scaffold_cases.dart';
part 'topiaforge_cli_launch_cases.dart';
part 'topiaforge_cli_multiplayer_cases.dart';
part 'topiaforge_cli_module_reference_cases.dart';
part 'topiaforge_cli_restore_cases.dart';

void main() {
  late _CliTestHarness harness;

  setUp(() {
    harness = _CliTestHarness();
  });

  tearDown(() {
    harness.dispose();
  });

  _coreCliTests(() => harness);
  _migrationCliTests(() => harness);
  _creatorContentCliTests(() => harness);
  _acceptanceCliTests(() => harness);
  _devCliTests(() => harness);
  _worldCliTests(() => harness);
  _worldContractCliTests(() => harness);
  _registryCliTests(() => harness);
  _scaffoldCliTests(() => harness);
  _launchCliTests(() => harness);
  _multiplayerCliTests(() => harness);
  _moduleReferenceCliTests(() => harness);
  _restoreCliTests(() => harness);
}
