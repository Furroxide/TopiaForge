import 'dart:convert';
import 'dart:io';

import 'package:launcher_data/launcher_data.dart';
import 'package:launcher_domain/launcher_domain.dart';
import 'package:path/path.dart' as p;
import 'package:test/test.dart';

void main() {
  final repo = Directory.current.parent.parent.path;

  for (final template in ['gamemode', 'world']) {
    test('a scaffolded $template can start from the main menu', () async {
      final root = await Directory.systemTemp.createTemp('topiaforge-menu-');
      addTearDown(() => root.delete(recursive: true));
      final repository = LocalDeveloperRepository(
        dataRoot: p.join(root.path, 'data'),
        repositoryRoot: repo,
      );
      final project = await repository.createModProject(
        parentDirectory: root.path,
        id: 'test.$template',
        name: 'Menu test',
        options: ModScaffoldOptions(template: template),
      );
      final manifest = await repository.readModManifest(project.projectRoot);
      final worldsFile = File(
        p.join(repo, 'mods', 'TopiaForge.Worlds', 'topiaforge.mod.json'),
      );
      final worlds = ModManifest.fromJson(
        jsonDecode(await worldsFile.readAsString()) as Map<String, Object?>,
      );
      final profile = EffectiveProfile(
        profileId: 'menu',
        revision: 1,
        packages: [
          for (final item in [worlds, manifest])
            ResolvedPackage(id: item.id, version: item.version, manifest: item),
        ],
      );
      final result = LaunchResolver.resolve(
        profile,
        LaunchRequest(
          targetId: manifest.contributions!.launchTargets.single.id,
        ),
      );
      expect(result.blocks, isEmpty);
      expect(result.plan!.transition, 'scene-replacement');
    });
  }
}
