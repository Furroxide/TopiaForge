import 'package:launcher_data/launcher_data.dart';
import 'package:launcher_domain/launcher_domain.dart';
import 'package:test/test.dart';
import 'package:topiaforge/src/package_icon_warning.dart';

import '../../../packages/launcher_data/test/zip_entry_support.dart';

void main() {
  test(
    'a short prefix inside the input window warns that the icon is unreadable',
    () {
      final content = List<int>.filled(200, 0);
      final zip = zipWithDeflateData('icon.png', [
        // Fewer than 33 output bytes fit in the 64 KiB input window.
        0, 8, 0, 0xf7, 0xff, ...content.take(8),
        for (var block = 0; block < 14000; block++) ...[0, 0, 0, 0xff, 0xff],
        1, 192, 0, 0x3f, 0xff, ...content.skip(8),
      ], content);
      final manifest = ModManifest.fromJson({
        'schemaVersion': 6,
        'name': 'sample.icon',
        'displayName': 'Sample',
        'version': '1.0.0',
        'author': {'name': 'Tester'},
        'entryAssembly': 'Sample.dll',
        'entryType': 'Sample.Entry',
        'supportedGameVersionRange': '*',
        'supportedLoaderVersionRange': '*',
        'supportedSdkVersionRange': '*',
        'icon': 'icon.png',
      });
      final issue = packageIconIssueInArchive(
        SafeZipArchive.decode(zip, label: 'Package'),
        manifest,
      )!;
      expect(issue.severity, IssueSeverity.warning);
      expect(
        issue.message,
        startsWith(
          'The icon will not be shown: The icon file icon.png could not be read:',
        ),
      );
      expect(issue.message, contains('first 33 bytes within the first 64 KiB'));
    },
  );
}
