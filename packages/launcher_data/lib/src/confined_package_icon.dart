import 'dart:async';
import 'dart:convert';
import 'dart:ffi';
import 'dart:io';
import 'dart:isolate';
import 'dart:typed_data';

import 'package:launcher_domain/launcher_domain.dart';
import 'package:path/path.dart' as p;

import 'package_icon_file.dart';
import 'package_icon_reader.dart';
import 'safe_zip_archive.dart';

part 'confined_icon_windows.dart';
part 'confined_icon_windows_api.dart';
part 'confined_icon_posix.dart';
part 'confined_icon_posix_api.dart';

typedef InstalledIconReader = Future<PackageIconRead> Function(String, String);
final _installedIconReaderKey = Object();

/// Internal test seam for holding repository reads without replacing native I/O.
T withInstalledIconReader<T>(T Function() body, InstalledIconReader reader) =>
    runZoned(body, zoneValues: {_installedIconReaderKey: reader});

/// Traversal, enumeration and reading all happen through native capabilities,
/// in a worker isolate. No verified pathname is handed back to File.open.
Future<PackageIconRead> readInstalledPackageIcon(
  String root,
  String path, {
  IconRootOpener? openRoot,
}) {
  final override =
      Zone.current[_installedIconReaderKey] as InstalledIconReader?;
  if (override != null) return override(root, path);
  return Isolate.run(
    () => readConfinedPackageIcon(root, path, openRoot: openRoot),
  );
}

enum IconNodeKind { file, directory, blocked }

enum IconOpenProblem { missing, blocked, unreadable }

final class IconOpenFailure implements Exception {
  const IconOpenFailure(this.problem);
  final IconOpenProblem problem;
}

/// An observed directory entry, bound to the capability that enumerated it.
final class IconDirectoryEntry {
  const IconDirectoryEntry(this.name, this.identity, this.parent);
  final String name;
  final int identity;
  final Object parent;
}

/// Internal adapter contract. Identity and type come from the opened handle;
/// names and entry identities come from native directory enumeration.
abstract interface class IconReadNode {
  Object get capability;
  Object? get parent;
  String get name;
  int get identity;
  IconNodeKind get kind;
  Iterable<IconDirectoryEntry> entries();
  IconReadNode open(IconDirectoryEntry entry, {required bool directory});
  int get length;
  Uint8List read(int count);
  void close();
}

typedef IconRootOpener = IconReadNode Function(String root);

/// Synchronous core, invoked in an isolate in production and with bounded
/// stub handles in contract tests. It owns every returned handle.
PackageIconRead readConfinedPackageIcon(
  String root,
  String path, {
  IconRootOpener? openRoot,
}) {
  final opened = <IconReadNode>[];
  var exact = true;
  try {
    portableArchiveCollisionKey(path, label: 'Package icon');
    var current = (openRoot ?? _openIconRoot)(root);
    opened.add(current);
    if (current.kind != IconNodeKind.directory) {
      throw const IconOpenFailure(IconOpenProblem.blocked);
    }
    final actual = <String>[];
    final segments = path.split('/');
    for (final (index, segment) in segments.indexed) {
      IconDirectoryEntry? entry;
      IconDirectoryEntry? near;
      final wanted = _iconNameKey(segment);
      for (final item in current.entries()) {
        if (!identical(item.parent, current.capability)) {
          throw const IconOpenFailure(IconOpenProblem.blocked);
        }
        if (item.name == segment) {
          entry = item;
          break;
        }
        if (near == null &&
            wanted != null &&
            _iconNameKey(item.name) == wanted) {
          near = item;
        }
      }
      entry ??= near;
      if (entry == null) {
        throw const IconOpenFailure(IconOpenProblem.missing);
      }
      // Never pass separators or dot components supplied by an adapter onward.
      if (entry.name.isEmpty ||
          entry.name == '.' ||
          entry.name == '..' ||
          entry.name.contains('/') ||
          entry.name.contains('\\') ||
          entry.name.contains('\x00')) {
        throw const IconOpenFailure(IconOpenProblem.blocked);
      }
      exact = exact && entry.name == segment;
      final directory = index != segments.length - 1;
      final next = current.open(entry, directory: directory);
      opened.add(next);
      if (!identical(next.parent, current.capability) ||
          next.identity != entry.identity ||
          next.name != entry.name ||
          next.kind !=
              (directory ? IconNodeKind.directory : IconNodeKind.file)) {
        throw const IconOpenFailure(IconOpenProblem.blocked);
      }
      actual.add(entry.name);
      current = next;
    }
    if (!exact) {
      return (
        image: null,
        problem: packageIconNameMessage(path, actual.join('/')),
      );
    }
    final length = current.length;
    final head = current.read(PackageIcon.headerLength);
    if (current.length != length) {
      return (image: null, problem: packageIconUnreadable);
    }
    final header = PackageIcon.checkHeader(length, head);
    if (!header.isValid) return (image: null, problem: header.message);
    final tail = current.read(length - head.length);
    if (head.length + tail.length != length || current.length != length) {
      return (image: null, problem: packageIconUnreadable);
    }
    final bytes = Uint8List(length)
      ..setRange(0, head.length, head)
      ..setRange(head.length, length, tail);
    final image = PackageIconImage.tryFrom(bytes);
    return (
      image: image,
      problem: image == null ? packageIconUnreadable : null,
    );
  } on IconOpenFailure catch (error) {
    return (
      image: null,
      problem: switch (error.problem) {
        IconOpenProblem.blocked when exact => packageIconLinkMessage(path),
        IconOpenProblem.blocked ||
        IconOpenProblem.missing => PackageIcon.missingMessage(path),
        IconOpenProblem.unreadable => packageIconUnreadable,
      },
    );
  } on Object {
    return (image: null, problem: packageIconUnreadable);
  } finally {
    for (final node in opened.reversed) {
      try {
        node.close();
      } on Object {
        /* Close all remaining capabilities. */
      }
    }
  }
}

String? _iconNameKey(String name) {
  try {
    return portableArchiveCollisionKey(name, label: 'Package icon');
  } on Object {
    return null;
  }
}

IconReadNode _openIconRoot(String root) => switch (Abi.current()) {
  Abi.windowsX64 || Abi.windowsArm64 => _WindowsIconNode.root(root),
  Abi.linuxX64 ||
  Abi.linuxArm64 ||
  Abi.macosX64 ||
  Abi.macosArm64 => _PosixIconNode.root(root),
  _ => throw const IconOpenFailure(IconOpenProblem.unreadable),
};

const _unreadableIcon = IconOpenFailure(IconOpenProblem.unreadable);
const _blockedIcon = IconOpenFailure(IconOpenProblem.blocked);
