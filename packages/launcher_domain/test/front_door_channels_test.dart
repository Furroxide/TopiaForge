import 'dart:convert';
import 'dart:io';

import 'package:launcher_domain/launcher_domain.dart';
import 'package:test/test.dart';

void main() {
  final cases = _readCases();

  test('the shared channel cases are present and uniquely named', () {
    expect(cases, isNotEmpty, reason: 'an empty fixture asserts nothing');
    final ids = cases.map((item) => item['id']).toList();
    expect(ids.toSet(), hasLength(ids.length));
    expect(cases.map((item) => item['channel']).toSet(), {
      'save-copy',
      'relaunch-request',
    });
  });

  for (final testCase in cases) {
    final document = testCase['document']! as String;
    final valid = testCase['valid']! as bool;
    test('${testCase['id']} is ${valid ? 'read' : 'refused'}', () {
      switch (testCase['channel']) {
        case 'save-copy':
          if (!valid) {
            expect(
              () => LaunchTransport.readSaveCopy(document),
              throwsFormatException,
            );
            return;
          }
          final record = LaunchTransport.readSaveCopy(document);
          final expectation = testCase['expect']! as Map<String, Object?>;
          expect(record.requestId, expectation['requestId']);
          expect(record.status.wireName, expectation['status']);
          expect(record.toJson()['copiedAtUtc'], expectation['copiedAtUtc']);
          expect(record.status.hasCopy, record.copiedAt != null);
          expect(LaunchTransport.writeSaveCopy(record), document);
        case 'relaunch-request':
          if (!valid) {
            expect(
              () => LaunchTransport.readRelaunchRequest(document),
              throwsFormatException,
            );
            return;
          }
          final request = LaunchTransport.readRelaunchRequest(document);
          final expectation = testCase['expect']! as Map<String, Object?>;
          expect(request.requestId, expectation['requestId']);
          expect(request.relaunchId, expectation['relaunchId']);
          expect(request.mode.wireName, expectation['mode']);
          expect(LaunchTransport.writeRelaunchRequest(request), document);
        default:
          fail('Unknown channel ${testCase['channel']}.');
      }
    });
  }

  test('a copy time is kept to the whole second, in UTC', () {
    final record = SaveCopyRecord(
      requestId: 'request-1',
      status: SaveCopyStatus.copied,
      copiedAt: DateTime.utc(2026, 11, 30, 18, 2, 11, 987),
    );
    expect(record.copiedAt, DateTime.utc(2026, 11, 30, 18, 2, 11));
    expect(
      LaunchTransport.writeSaveCopy(record),
      contains('"copiedAtUtc":"2026-11-30T18:02:11Z"'),
    );
  });

  test('only a copied or unchanged save carries a copy time', () {
    expect(
      () => SaveCopyRecord(requestId: 'r', status: SaveCopyStatus.copied),
      throwsFormatException,
    );
    expect(
      () => SaveCopyRecord(
        requestId: 'r',
        status: SaveCopyStatus.off,
        copiedAt: DateTime.utc(2026),
      ),
      throwsFormatException,
    );
  });
}

List<Map<String, Object?>> _readCases() {
  var directory = Directory.current.absolute;
  while (true) {
    final file = File(
      [
        directory.path,
        'tests',
        'fixtures',
        'launch-channels',
        'cases.json',
      ].join(Platform.pathSeparator),
    );
    if (file.existsSync()) {
      final root = jsonDecode(file.readAsStringSync()) as Map<String, Object?>;
      return (root['cases']! as List).cast<Map<String, Object?>>();
    }
    final parent = directory.parent;
    if (parent.path == directory.path) {
      throw StateError('The repository root was not found above the tests.');
    }
    directory = parent;
  }
}
