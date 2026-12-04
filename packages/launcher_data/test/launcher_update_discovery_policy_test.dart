import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:launcher_data/launcher_data.dart';
import 'package:launcher_domain/launcher_domain.dart';
import 'package:test/test.dart';

const _version = '0.2.0-rc.2';
const _repository = 'https://github.com/furroxide/TopiaForge';
const _payloadName = 'topiaforge-update-v1.json';
const _signatureName = '$_payloadName.sig';

void main() {
  late Directory root;
  late LauncherUpdateKeyMaterial key;
  late _MemoryTransport transport;
  late LocalLauncherUpdateRepository repository;

  setUp(() async {
    root = await Directory.systemTemp.createTemp('topiaforge-update-policy-');
    key = await LauncherUpdateKeyMaterial.generate();
    transport = _MemoryTransport();
    await _publish(transport, key);
    repository = LocalLauncherUpdateRepository(
      dataRoot: root.path,
      transport: transport,
      trustStore: LauncherUpdateTrustStore([key.publicKey]),
    );
  });
  tearDown(() async {
    await repository.dispose();
    await root.delete(recursive: true);
  });

  void editList(void Function(List<dynamic>) change) {
    final api = LocalLauncherUpdateRepository.releasesApi;
    final entries = jsonDecode(utf8.decode(transport.resources[api]!)) as List;
    change(entries);
    transport.resources[api] = Uint8List.fromList(
      utf8.encode(jsonEncode(entries)),
    );
  }

  Future<LauncherUpdateStatus> check({bool stable = false}) =>
      repository.checkForUpdate(
        currentVersion: '0.2.0-rc.1',
        channel: stable
            ? LauncherUpdateChannel.release
            : LauncherUpdateChannel.beta,
        force: true,
      );

  void manual(String tag, {List<Object?> assets = const []}) {
    editList(
      (entries) => entries.insert(0, {
        'tag_name': tag,
        'html_url': '$_repository/releases/tag/$tag',
        'draft': false,
        'prerelease': true,
        'assets': assets,
      }),
    );
  }

  Future<void> expectAvailable() async {
    final result = await check();
    expect(result.phase, LauncherUpdatePhase.available, reason: result.message);
    expect(result.candidate?.version, _version);
    expect(transport.fetched, [
      LocalLauncherUpdateRepository.releasesApi,
      _asset(_payloadName),
      _asset(_signatureName),
    ]);
  }

  Future<void> expectRejectedBeforeMetadata(String message) async {
    final result = await check();
    expect(result.phase, LauncherUpdatePhase.failed, reason: result.message);
    expect(result.message, contains(message));
    expect(transport.fetched, [LocalLauncherUpdateRepository.releasesApi]);
  }

  for (final tag in ['preview', 'v0.3.0']) {
    test('manual-only release $tag leaves signed update available', () async {
      manual(tag);
      await expectAvailable();
    });
  }

  test(
    'manual-only zero-byte unrelated asset leaves update available',
    () async {
      manual('v0.3.0', assets: [_listedAsset('marker.txt', 0, tag: 'v0.3.0')]);
      await expectAvailable();
    },
  );

  test('sidecar names must be exact to opt into signed discovery', () async {
    manual(
      'preview',
      assets: [
        _listedAsset('TopiaForge-update-v1.json', 0, tag: 'preview'),
        _listedAsset('topiaforge-update-v1.json.SIG', 0, tag: 'preview'),
      ],
    );
    await expectAvailable();
  });

  for (final sidecar in [_payloadName, _signatureName]) {
    test('$sidecar alone keeps strict tag validation', () async {
      manual('preview', assets: [_listedAsset(sidecar, 1, tag: 'preview')]);
      await expectRejectedBeforeMetadata('GitHub release record is invalid');
    });

    test('$sidecar alone keeps strict unrelated asset validation', () async {
      manual(
        'v0.3.0',
        assets: [
          _listedAsset(sidecar, 1, tag: 'v0.3.0'),
          _listedAsset('marker.txt', 0, tag: 'v0.3.0'),
        ],
      );
      await expectRejectedBeforeMetadata('GitHub release asset is invalid');
    });

    test('$sidecar alone fails before fetching either sidecar', () async {
      final missing = sidecar == _payloadName ? _signatureName : _payloadName;
      editList((entries) {
        (entries.single['assets'] as List).removeWhere(
          (asset) => asset['name'] == missing,
        );
      });
      await expectRejectedBeforeMetadata('missing $missing.');
    });
  }

  test('manual releases still respect the bounded asset list', () async {
    manual('preview', assets: List.filled(101, _listedAsset('marker.txt', 0)));
    await expectRejectedBeforeMetadata('GitHub release record is invalid');
  });

  test('manual releases still require an asset list', () async {
    manual('preview');
    editList((entries) => entries.first['assets'] = null);
    await expectRejectedBeforeMetadata('GitHub release record is invalid');
  });

  test('manual releases still respect the bounded release list', () async {
    for (var index = 0; index < 20; index++) {
      manual('preview-$index');
    }
    await expectRejectedBeforeMetadata('GitHub releases response is invalid');
  });

  test('listed metadata tag case remains exact', () async {
    editList((entries) {
      final asset = (entries.single['assets'] as List).first;
      asset['browser_download_url'] = (asset['browser_download_url'] as String)
          .replaceFirst('v$_version', 'v0.2.0-RC.2');
    });
    await expectRejectedBeforeMetadata('asset URL does not match');
  });

  test('signed releases still reject duplicate asset names', () async {
    editList((entries) {
      final assets = entries.single['assets'] as List;
      assets.add(assets.first);
    });
    await expectRejectedBeforeMetadata('duplicate assets');
  });

  for (final filter in ['draft', 'stable channel']) {
    test('$filter skips otherwise valid signed metadata', () async {
      if (filter == 'draft') {
        editList((entries) => entries.single['draft'] = true);
      }
      final result = await check(stable: filter == 'stable channel');
      expect(result.phase, LauncherUpdatePhase.current);
      expect(transport.fetched, [LocalLauncherUpdateRepository.releasesApi]);
    });
  }

  test(
    'signature verification precedes decoding invalid payload JSON',
    () async {
      final bytes = Uint8List.fromList(
        transport.resources[_asset(_payloadName)]!,
      );
      bytes[0] = 33;
      transport.resources[_asset(_payloadName)] = bytes;
      final result = await check();
      expect(result.phase, LauncherUpdatePhase.failed);
      expect(result.message, contains('signature verification failed'));
    },
  );

  for (final field in ['releaseUrl', 'archive URL']) {
    for (final spelling in ['Furroxide/TopiaForge', 'furroxide/topiaforge']) {
      test('signed $field rejects noncanonical $spelling', () async {
        final payload =
            jsonDecode(utf8.decode(transport.resources[_asset(_payloadName)]!))
                as Map<String, dynamic>;
        String alternate(String url) =>
            url.replaceFirst('/furroxide/TopiaForge/', '/$spelling/');
        if (field == 'releaseUrl') {
          payload['releaseUrl'] = alternate(payload['releaseUrl'] as String);
        } else {
          final artifact = payload['platforms']['windows-x64'] as Map;
          artifact['url'] = alternate(artifact['url'] as String);
        }
        // Verify each signed URL independently against the production schema.
        final schema = jsonDecode(
          File(
            '../../schemas/topiaforge.launcher-update-v1.schema.json',
          ).readAsStringSync(),
        );
        final releasePattern = RegExp(
          schema['properties']['releaseUrl']['pattern'] as String,
        );
        final archivePattern = RegExp(
          schema[r'$defs']['artifact']['properties']['url']['pattern']
              as String,
        );
        expect(
          releasePattern.hasMatch(payload['releaseUrl'] as String),
          field != 'releaseUrl',
        );
        expect(
          archivePattern.hasMatch(
            payload['platforms']['windows-x64']['url'] as String,
          ),
          field != 'archive URL',
        );
        final bytes = utf8.encode(jsonEncode(payload));
        transport.resources[_asset(_payloadName)] = Uint8List.fromList(bytes);
        transport.resources[_asset(_signatureName)] = Uint8List.fromList(
          await key.sign(bytes),
        );
        editList((entries) {
          (entries.single['assets'] as List).first['size'] = bytes.length;
        });
        final result = await check();
        expect(
          result.phase,
          LauncherUpdatePhase.failed,
          reason: result.message,
        );
        expect(
          result.message,
          contains(
            field == 'releaseUrl'
                ? 'does not match its GitHub release'
                : 'does not match TopiaForge-windows-x64.zip',
          ),
        );
        expect(transport.fetched.length, 3);
      });
    }
  }

  test('mixed-case initial asset reaches the in-memory HTTP client', () async {
    final client = _MemoryClient();
    final http = SecureLauncherUpdateTransport(clientFactory: () => client);
    addTearDown(http.close);
    final requested = Uri.parse(
      'https://github.com/Furroxide/TOPIAFORGE/releases/download/v1.0.0/file.zip',
    );
    await expectLater(
      http.fetch(requested, maxBytes: 64, label: 'fixture'),
      throwsA(isA<_ObservedRequest>()),
    );
    expect(client.requested, requested);
  });
}

Uri _asset(String name) =>
    Uri.parse('$_repository/releases/download/v$_version/$name');

Map<String, Object> _listedAsset(String name, int size, {String? tag}) => {
  'name': name,
  'browser_download_url':
      '$_repository/releases/download/${tag ?? 'v$_version'}/$name',
  'size': size,
};

Future<void> _publish(
  _MemoryTransport transport,
  LauncherUpdateKeyMaterial key,
) async {
  final payload = utf8.encode(
    jsonEncode({
      r'$schema':
          'https://raw.githubusercontent.com/furroxide/TopiaForge/main/schemas/topiaforge.launcher-update-v1.schema.json',
      'formatVersion': 1,
      'product': 'TopiaForge',
      'version': _version,
      'tag': 'v$_version',
      'channel': 'beta',
      'minimumUpdaterVersion': '0.1.0-rc.1',
      'releaseUrl': '$_repository/releases/tag/v$_version',
      'platforms': {
        'windows-x64': {
          'assetName': 'TopiaForge-windows-x64.zip',
          'url': _asset('TopiaForge-windows-x64.zip').toString(),
          'sha256': 'a' * 64,
          'size': 4096,
          'entryCount': 10,
          'expandedSize': 8192,
          'installLayout': 'portable-root',
        },
      },
    }),
  );
  final signature = await key.sign(payload);
  transport.resources.addAll({
    LocalLauncherUpdateRepository.releasesApi: Uint8List.fromList(
      utf8.encode(
        jsonEncode([
          {
            'tag_name': 'v$_version',
            'html_url': '$_repository/releases/tag/v$_version',
            'draft': false,
            'prerelease': true,
            'assets': [
              _listedAsset(_payloadName, payload.length),
              _listedAsset(_signatureName, signature.length),
              _listedAsset('TopiaForge-windows-x64.zip', 4096),
            ],
          },
        ]),
      ),
    ),
    _asset(_payloadName): Uint8List.fromList(payload),
    _asset(_signatureName): Uint8List.fromList(signature),
  });
}

final class _MemoryTransport implements LauncherUpdateTransport {
  final Map<Uri, Uint8List> resources = {};
  final List<Uri> fetched = [];

  @override
  Future<Uint8List> fetch(
    Uri uri, {
    required int maxBytes,
    required String label,
  }) async {
    fetched.add(uri);
    final bytes = resources[uri];
    if (bytes == null) throw StateError('Missing fixture: $uri');
    if (bytes.length > maxBytes) throw StateError('Fixture is oversized.');
    return Uint8List.fromList(bytes);
  }

  @override
  Future<LauncherUpdateDownloadResult> download(
    Uri uri, {
    required File partialFile,
    required int expectedSize,
    required String expectedSha256,
    void Function(double progress)? onProgress,
  }) => throw UnimplementedError();

  @override
  void close() {}
}

class _ObservedRequest implements Exception {}

class _MemoryClient implements HttpClient {
  Uri? requested;

  @override
  Future<HttpClientRequest> getUrl(Uri url) async {
    requested = url;
    throw _ObservedRequest();
  }

  @override
  dynamic noSuchMethod(Invocation invocation) => null;
}
