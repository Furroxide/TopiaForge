import 'dart:io';

import 'package:launcher_data/launcher_data.dart';
import 'package:launcher_domain/launcher_domain.dart';
import 'package:path/path.dart' as p;
import 'package:test/test.dart';

void main() {
  late Directory root;
  late Directory staging;
  late LocalLauncherRepository repository;
  late GameInstall install;

  setUp(() {
    root = Directory(
      Directory.systemTemp
          .createTempSync('topiaforge-relaunch-')
          .resolveSymbolicLinksSync(),
    );
    final game = p.join(root.path, 'game');
    staging = Directory(p.join(game, 'BepInEx', 'TopiaForge', 'staging'))
      ..createSync(recursive: true);
    repository = LocalLauncherRepository(
      dataRoot: p.join(root.path, 'data'),
      repositoryRoot: root.path,
      gameSave: GameSaveLocation.unsupported,
    );
    install = GameInstall(
      path: game,
      executablePath: p.join(game, 'Robotopia.exe'),
      bepInExStatus: ComponentState.ready,
      loaderStatus: ComponentState.ready,
    );
  });
  tearDown(() async {
    await repository.dispose();
    root.deleteSync(recursive: true);
  });

  /// What Restart without mods leaves for the launcher as the game quits.
  void leaveRequest(String requestId) =>
      File(
        p.join(
          staging.path,
          'relaunch-request-${LaunchStorageKeys.request(requestId)}.json',
        ),
      ).writeAsStringSync(
        LaunchTransport.writeRelaunchRequest(
          RelaunchRequest(requestId: requestId, relaunchId: 'relaunch-1'),
        ),
      );

  test('the request a game left is taken once, for its own launch', () async {
    leaveRequest('request-1');

    expect(await repository.takeRelaunchRequest(install, 'request-2'), isNull);
    final taken = await repository.takeRelaunchRequest(install, 'request-1');
    expect(taken?.mode, RelaunchMode.safe);
    expect(taken?.relaunchId, 'relaunch-1');
    expect(await repository.takeRelaunchRequest(install, 'request-1'), isNull);
  });

  test('a game that asked nothing leaves nothing to take', () async {
    expect(await repository.takeRelaunchRequest(install, 'request-1'), isNull);
  });
}
