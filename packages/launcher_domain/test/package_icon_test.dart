import 'dart:collection';
import 'dart:convert';
import 'dart:io';

import 'package:launcher_domain/launcher_domain.dart';
import 'package:test/test.dart';

/// The shared cases in `tests/fixtures/package-icons` also run in
/// `tests/TopiaForge.ModManager.Tests/PackageIconTests.cs`, so the launcher
/// and the game give the same answer for every icon.
void main() {
  final fixtures = _fixtureDirectory();
  final document =
      jsonDecode(File(_join(fixtures.path, 'cases.json')).readAsStringSync())
          as Map<String, Object?>;
  final cases = (document['cases']! as List).cast<Map<String, Object?>>();

  test('the contract constants match the shared cases', () {
    final contract = document['contract']! as Map<String, Object?>;
    expect(PackageIcon.conventionalPath, contract['conventionalPath']);
    expect(PackageIcon.minSide, contract['minSide']);
    expect(PackageIcon.maxSide, contract['maxSide']);
    expect(PackageIcon.maxBytes, contract['maxBytes']);
    expect(PackageIcon.headerLength, contract['headerLength']);
    final missing = document['missing']! as Map<String, Object?>;
    expect(
      PackageIcon.missingMessage(missing['path']! as String),
      missing['message'],
    );
  });

  test('the shared cases are unique and cover every problem', () {
    expect(cases, isNotEmpty);
    final ids = cases.map((item) => item['id']).toList();
    expect(ids.toSet(), hasLength(ids.length));
    final problems = {
      for (final item in cases)
        (item['expect']! as Map<String, Object?>)['problem'],
    };
    for (final problem in PackageIconProblem.values) {
      expect(problems, contains(problem.wireName), reason: problem.name);
    }
  });

  for (final item in cases) {
    test('shared case ${item['id']}', () {
      final wanted = item['expect']! as Map<String, Object?>;
      final check = item.containsKey('file')
          ? PackageIcon.check(
              File(
                _join(fixtures.path, item['file']! as String),
              ).readAsBytesSync(),
            )
          : PackageIcon.checkHeader(
              item['length']! as int,
              _hex(item['headerHex']! as String),
            );
      if (wanted['valid'] == true) {
        expect(check.isValid, isTrue, reason: check.message);
        expect(check.problem, isNull);
        expect(check.message, isEmpty);
      } else {
        expect(check.isValid, isFalse);
        expect(check.problem?.wireName, wanted['problem']);
        expect(check.message, wanted['message']);
      }
      expect(check.width, wanted['width']);
      expect(check.height, wanted['height']);
    });
  }

  test('a whole file and its header with its length agree', () {
    for (final item in cases.where((item) => item.containsKey('file'))) {
      final bytes = File(
        _join(fixtures.path, item['file']! as String),
      ).readAsBytesSync();
      final header = bytes.length < PackageIcon.headerLength
          ? bytes
          : bytes.sublist(0, PackageIcon.headerLength);
      final whole = PackageIcon.check(bytes);
      final partial = PackageIcon.checkHeader(bytes.length, header);
      expect(partial.problem, whole.problem, reason: '${item['id']}');
      expect(partial.message, whole.message, reason: '${item['id']}');
    }
  });

  test('reads nothing past the header', () {
    final bytes = File(_join(fixtures.path, 'valid-128.png')).readAsBytesSync();
    final header = _GuardedBytes(bytes, PackageIcon.headerLength);
    expect(PackageIcon.checkHeader(bytes.length, header).isValid, isTrue);
  });

  test('refuses a header that does not match its length', () {
    final bytes = File(_join(fixtures.path, 'valid-128.png')).readAsBytesSync();
    expect(
      () => PackageIcon.checkHeader(bytes.length, bytes.sublist(0, 32)),
      throwsArgumentError,
    );
    expect(() => PackageIcon.checkHeader(10, bytes), throwsArgumentError);
    expect(() => PackageIcon.checkHeader(-1, const []), throwsArgumentError);
  });
}

/// The bytes of a file, refusing any read at or past [limit].
final class _GuardedBytes extends ListBase<int> {
  _GuardedBytes(this._bytes, this.limit);

  final List<int> _bytes;
  final int limit;

  @override
  int get length => _bytes.length;

  @override
  set length(int value) => throw UnsupportedError('The bytes are fixed.');

  @override
  int operator [](int index) {
    if (index >= limit) {
      throw StateError('The checker read byte $index, past the header.');
    }
    return _bytes[index];
  }

  @override
  void operator []=(int index, int value) =>
      throw UnsupportedError('The bytes are read-only.');
}

List<int> _hex(String text) => [
  for (var index = 0; index < text.length; index += 2)
    int.parse(text.substring(index, index + 2), radix: 16),
];

String _join(String directory, String name) =>
    '$directory${Platform.pathSeparator}$name';

Directory _fixtureDirectory() {
  var directory = Directory.current.absolute;
  while (true) {
    final candidate = Directory(
      [
        directory.path,
        'tests',
        'fixtures',
        'package-icons',
      ].join(Platform.pathSeparator),
    );
    if (File(_join(candidate.path, 'cases.json')).existsSync()) {
      return candidate;
    }
    final parent = directory.parent;
    if (parent.path == directory.path) {
      throw StateError('The repository root was not found above the tests.');
    }
    directory = parent;
  }
}
