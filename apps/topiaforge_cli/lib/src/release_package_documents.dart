import 'dart:io';

import 'package:path/path.dart' as p;

import 'release_package_io.dart';

/// Keep the README usable offline without importing the rest of the checkout.
/// The legal documents are copied separately and never rewritten.
void copyReleaseDocuments(
  String repositoryRoot,
  String destinationRoot,
  ReleaseFileOps fileOps,
) {
  for (final path in const [
    'README.md',
    'SUPPORT.md',
    'SECURITY.md',
    'CONTRIBUTING.md',
    'CODE_OF_CONDUCT.md',
    'assets/readme/hero-light.svg',
    'assets/readme/hero-dark.svg',
    'assets/readme/architecture-light.svg',
    'assets/readme/architecture-dark.svg',
  ]) {
    fileOps.copyFileIfExists(
      p.join(repositoryRoot, path),
      p.join(destinationRoot, path),
    );
  }

  // Only process the top-level guides. Never open a path from a Markdown link.
  final guides = Directory(p.join(destinationRoot, 'docs'));
  final readme = File(p.join(destinationRoot, 'README.md'));
  for (final file in [
    if (readme.existsSync()) readme,
    if (guides.existsSync())
      ...guides.listSync(followLinks: false).whereType<File>(),
  ]) {
    if (p.extension(file.path) != '.md') continue;
    final original = file.readAsStringSync();
    final adjusted = original.replaceAllMapped(_checkoutLink, (match) {
      final label = match[1]!;
      final path = match[2]!;
      final target = path.startsWith('internal/')
          ? 'docs/$path'
          : path.replaceFirst(RegExp(r'^\.\./'), '');
      return label == '`$target`'
          ? '$label (source checkout)'
          : '$label (source checkout, `$target`)';
    });
    if (original != adjusted) file.writeAsStringSync(adjusted);
  }
}

// Keep links to bundled guides, images and external sites intact. These
// specific source trees are deliberately absent from installed launchers.
final _checkoutLink = RegExp(
  r'\[([^\]\r\n]+)\]\(((?:(?:docs/)?internal/|\.github/|(?:\.\./)?release/|'
  r'\.\./(?:mods|schemas|tests)/)[^\s)]+)\)',
);
