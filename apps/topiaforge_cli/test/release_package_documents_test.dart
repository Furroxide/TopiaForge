import 'dart:io';

import 'package:path/path.dart' as p;
import 'package:test/test.dart';
import 'package:topiaforge/src/release_package_documents.dart';
import 'package:topiaforge/src/release_package_io.dart';

void main() {
  test('ships README artwork and support without private or source files', () {
    final root = Directory.systemTemp.createTempSync('tf-docs-');
    addTearDown(() => root.deleteSync(recursive: true));
    final source = p.join(root.path, 'source');
    final output = p.join(root.path, 'output');
    void put(String dir, String path, String value) {
      final file = File(p.join(dir, path));
      file.parent.createSync(recursive: true);
      file.writeAsStringSync(value);
    }

    const readme =
        '[support](SUPPORT.md) [probe](docs/internal/Probe.md) '
        '[pin](.github/build.json) [site](https://example.org/release/v1)';
    put(source, 'README.md', readme);
    put(source, 'SUPPORT.md', 'Support');
    put(source, 'assets/readme/hero-light.svg', '<svg/>');
    put(source, 'assets/readme/unlisted.svg', 'not included');
    put(source, 'docs/internal/Probe.md', 'not included');
    put(
      output,
      'docs/Guide.md',
      '[file](../mods/Mod/Mod.cs) '
          '[other](Other.md) [`tests/matrix.json`](../tests/matrix.json)',
    );
    put(output, 'TRADEMARKS.md', '[source](release/notes/example.md)');

    copyReleaseDocuments(source, output, const ReleaseFileOps());
    File shipped(String name) => File(p.join(output, name));
    expect(shipped('SUPPORT.md').readAsStringSync(), 'Support');
    expect(shipped('assets/readme/hero-light.svg').existsSync(), isTrue);
    expect(shipped('assets/readme/unlisted.svg').existsSync(), isFalse);
    expect(shipped('docs/internal/Probe.md').existsSync(), isFalse);
    expect(File(p.join(source, 'README.md')).readAsStringSync(), readme);
    expect(
      shipped('README.md').readAsStringSync(),
      '[support](SUPPORT.md) probe (source checkout, `docs/internal/Probe.md`) '
      'pin (source checkout, `.github/build.json`) '
      '[site](https://example.org/release/v1)',
    );
    expect(
      shipped('docs/Guide.md').readAsStringSync(),
      'file (source checkout, `mods/Mod/Mod.cs`) [other](Other.md) '
      '`tests/matrix.json` (source checkout)',
    );
    expect(
      shipped('TRADEMARKS.md').readAsStringSync(),
      '[source](release/notes/example.md)',
    );
  });
}
