import 'dart:convert';
import 'dart:io';

import 'package:launcher_domain/launcher_domain.dart';
import 'package:test/test.dart';

void main() {
  group('the nativeModes manifest field', () {
    test('stays absent when a manifest omits it', () {
      final manifest = ModManifest.fromJson(_manifest());
      expect(manifest.nativeModes, isEmpty);
      expect(manifest.declaredNativeModes, isNull);
      expect(manifest.toJson().containsKey('nativeModes'), isFalse);
      expect(manifest.validate().where((issue) => issue.isBlocking), isEmpty);
    });

    for (final effect in NativeModesEffect.values) {
      test('round-trips ${effect.wireName}', () {
        final manifest = ModManifest.fromJson({
          ..._manifest(),
          'nativeModes': effect.wireName,
        });
        expect(manifest.declaredNativeModes, effect);
        expect(manifest.toJson()['nativeModes'], effect.wireName);
        expect(
          ModManifest.fromJson(manifest.toJson()).declaredNativeModes,
          effect,
        );
        expect(manifest.validate().where((issue) => issue.isBlocking), isEmpty);
      });
    }

    for (final (name, value, diagnostic) in [
      ('a number', 5, 'nativeModes must be a string.'),
      ('an explicit null', null, 'nativeModes must be a string.'),
      (
        'an empty string',
        '',
        'nativeModes must be unaffected, modified or unsupported.',
      ),
      (
        'an unknown value',
        'sometimes',
        'nativeModes must be unaffected, modified or unsupported.',
      ),
      (
        'a value in the wrong case',
        'Modified',
        'nativeModes must be unaffected, modified or unsupported.',
      ),
    ]) {
      test('rejects $name', () {
        final manifest = ModManifest.fromJson({
          ..._manifest(),
          'nativeModes': value,
        });
        final messages = manifest
            .validate()
            .where((issue) => issue.isBlocking)
            .map((issue) => issue.message)
            .toList();
        expect(messages, contains(diagnostic));
        expect(
          messages.where((message) => message == diagnostic),
          hasLength(1),
          reason: 'each problem is reported once',
        );
      });
    }
  });

  group('shared native-modes cases', () {
    final cases = _readCases();

    test('the shared cases are present and uniquely named', () {
      expect(cases, isNotEmpty, reason: 'an empty fixture asserts nothing');
      final ids = cases.map((item) => item['id']).toList();
      expect(ids.toSet(), hasLength(ids.length));
    });

    for (final testCase in cases) {
      test(testCase['id']! as String, () {
        final specs = (testCase['packages']! as List)
            .cast<Map<String, Object?>>();
        final expectation = testCase['expect']! as Map<String, Object?>;
        final decision = NativeModesDecision.resolve(specs.map(_manifestFor));

        expect(decision.effect.wireName, expectation['effect']);
        expect(
          decision.reasons.map((item) => item.packageId).toList(),
          expectation['reasons'],
        );
        expect(
          decision.packages
              .map(
                (item) => {
                  'name': item.packageId,
                  'effect': item.effect.wireName,
                  'source': item.source.wireName,
                },
              )
              .toList(),
          expectation['packages'],
        );
        expect(
          decision.allowsNativeModes,
          expectation['effect'] != 'unsupported',
        );
      });
    }
  });

  test('the decision for no packages leaves the modes as normal', () {
    expect(NativeModesDecision.none.effect, NativeModesEffect.unaffected);
    expect(NativeModesDecision.none.reasons, isEmpty);
    expect(NativeModesDecision.none.allowsNativeModes, isTrue);
  });

  test('the author note names the value and how to correct it', () {
    final notes = {
      for (final spec in [
        {'name': 'a.declared', 'displayName': 'A', 'nativeModes': 'modified'},
        {
          'name': 'b.local',
          'displayName': 'B',
          'multiplayerMode': 'client-local',
        },
        {'name': 'c.games', 'displayName': 'C', 'contributions': true},
        {'name': 'd.default', 'displayName': 'D'},
      ])
        spec['name']: PackageNativeModes.of(_manifestFor(spec)).authorNote,
    };
    expect(
      notes['a.declared'],
      "Robotopia's own modes: modified, as declared.",
    );
    expect(
      notes['b.local'],
      notes['d.default'],
      reason: 'client-local is a multiplayer promise, not a save promise',
    );
    expect(notes['c.games'], contains('"nativeModes": "modified"'));
    expect(notes['d.default'], startsWith("Robotopia's own modes: modified"));
    expect(notes['d.default'], contains('"nativeModes": "unaffected"'));
  });

  test('check package says an invalid value is invalid, not inferred', () {
    final invalid = _manifestFor({
      'name': 'e.typo',
      'displayName': 'E',
      'nativeModes': 'Modified',
    });
    expect(
      nativeModesNote(invalid),
      "Robotopia's own modes: the declared nativeModes value is not "
      'unaffected, modified or unsupported.',
    );
    final valid = _manifestFor({
      'name': 'f.ok',
      'displayName': 'F',
      'nativeModes': 'unsupported',
    });
    expect(nativeModesNote(valid), PackageNativeModes.of(valid).authorNote);
  });

  test('a package without a display name is named by its ID', () {
    final package = PackageNativeModes.of(
      const ModManifest(
        schemaVersion: 6,
        id: 'example.blank',
        name: ' ',
        version: '1.0.0',
      ),
    );
    expect(package.displayName, 'example.blank');
    expect(package.isInferred, isTrue);
  });
}

ModManifest _manifestFor(Map<String, Object?> spec) {
  final name = spec['name']! as String;
  return ModManifest.fromJson({
    ..._manifest(name: name, displayName: spec['displayName']! as String),
    if (spec.containsKey('nativeModes')) 'nativeModes': spec['nativeModes'],
    if (spec['multiplayerMode'] case final String mode)
      'multiplayer': {'mode': mode},
    if (spec['contributions'] == true) ...{
      'capabilities': ['world-service'],
      'contributions': {
        'worlds': [
          {
            'id': '$name.world',
            'name': 'World',
            'content': {'kind': 'game-scene', 'sceneName': 'ExampleScene'},
            'transitions': ['scene-replacement'],
            'spawn': {'kind': 'provider-default'},
          },
        ],
      },
    },
  });
}

List<Map<String, Object?>> _readCases() {
  final file = File(
    [
      _repoRoot().path,
      'tests',
      'fixtures',
      'native-modes',
      'cases.json',
    ].join(Platform.pathSeparator),
  );
  final root = jsonDecode(file.readAsStringSync()) as Map<String, Object?>;
  return (root['cases']! as List).cast<Map<String, Object?>>();
}

Directory _repoRoot() {
  var directory = Directory.current.absolute;
  while (true) {
    final marker = File(
      [
        directory.path,
        'tests',
        'fixtures',
        'native-modes',
        'cases.json',
      ].join(Platform.pathSeparator),
    );
    if (marker.existsSync()) return directory;
    final parent = directory.parent;
    if (parent.path == directory.path) {
      throw StateError('The repository root was not found above the tests.');
    }
    directory = parent;
  }
}

Map<String, Object?> _manifest({
  String name = 'test.native-modes',
  String displayName = 'Native modes package',
}) => {
  'schemaVersion': 6,
  'name': name,
  'displayName': displayName,
  'version': '1.0.0',
  'author': {'name': 'Example Author'},
  'entryAssembly': 'Example.dll',
  'entryType': 'Example.Mod',
  'supportedGameVersionRange': '*',
  'supportedLoaderVersionRange': '>=0.2.0',
  'supportedSdkVersionRange': '>=0.2.0',
};
