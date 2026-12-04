import 'dart:io';
import 'dart:isolate';
import 'dart:typed_data';

import 'package:launcher_data/src/confined_package_icon.dart';
import 'package:launcher_data/src/package_icon_file.dart';
import 'package:launcher_data/src/package_icon_reader.dart';
import 'package:launcher_domain/launcher_domain.dart';
import 'package:test/test.dart';

void main() {
  final bytes = File(
    '../../tests/fixtures/package-icons/valid-128.png',
  ).readAsBytesSync();
  test(
    'the native adapter boundary runs outside the calling isolate',
    () async {
      final result = await readInstalledPackageIcon(
        Isolate.current.controlPort.hashCode.toString(),
        'assets/icon.png',
        openRoot: _workerRoot,
      );
      expect(result.image?.side, 128);
    },
  );
  test(
    'ordinary capability reads header first and closes in reverse order',
    () {
      final tree = _Tree(bytes);
      final result = tree.read();
      expect(result.image?.side, 128);
      expect(tree.file.reads, [
        PackageIcon.headerLength,
        bytes.length - PackageIcon.headerLength,
      ]);
      expect(tree.closed, ['icon.png', 'assets', 'root']);
    },
  );
  for (final mismatch in [
    'parent',
    'identity',
    'name',
    'type',
    'entry parent',
  ]) {
    test('rejects a returned handle with mismatched $mismatch', () {
      final tree = _Tree(bytes);
      switch (mismatch) {
        case 'parent':
          tree.file.parent = Object();
        case 'identity':
          tree.file.identity = 9;
        case 'name':
          tree.file.name = 'other.png';
        case 'type':
          tree.file.kind = IconNodeKind.directory;
        case 'entry parent':
          tree.assets.entryParent = Object();
      }
      final result = tree.read();
      expect(result.image, isNull);
      expect(result.problem, packageIconLinkMessage('assets/icon.png'));
      expect(tree.file.reads, isEmpty);
      expect(
        tree.closed,
        mismatch == 'entry parent'
            ? ['assets', 'root']
            : [
                'other.png' == tree.file.name ? 'other.png' : 'icon.png',
                'assets',
                'root',
              ],
      );
    });
  }
  for (final (index, identity) in [
    0,
    -1,
    const WindowsIconIdentity.legacy(1, 0),
    const WindowsIconIdentity.legacy(1, -1),
    const WindowsIconIdentity.extended(1, 0, 0),
    const WindowsIconIdentity.extended(1, -1, -1),
  ].indexed) {
    test('unavailable identity $index cannot admit icon bytes', () {
      final tree = _Tree(bytes);
      tree.assets.children.clear();
      tree.file.identity = identity;
      tree.assets.add(tree.file);
      expect(tree.read().image, isNull);
      expect(tree.file.reads, isEmpty);
      expect(tree.closed, ['icon.png', 'assets', 'root']);
    });
  }
  test('full Windows identifier and volume must agree', () {
    for (final opened in [
      const WindowsIconIdentity.extended(1, 3, 10),
      const WindowsIconIdentity.extended(2, 3, 9),
      const WindowsIconIdentity.legacy(1, 3),
    ]) {
      final tree = _Tree(bytes);
      tree.assets.children.clear();
      tree.file.identity = const WindowsIconIdentity.extended(1, 3, 9);
      tree.assets.add(tree.file);
      tree.file.identity = opened;
      expect(tree.read().image, isNull);
      expect(tree.file.reads, isEmpty);
    }
    final tree = _Tree(bytes);
    tree.assets.children.clear();
    tree.file.identity = const WindowsIconIdentity.extended(1, 3, 9);
    tree.assets.add(tree.file);
    expect(tree.read().image?.side, 128);
  });
  test('rejects a non-directory root and closes it', () {
    final tree = _Tree(bytes)..root.kind = IconNodeKind.file;
    expect(tree.read().image, isNull);
    expect(tree.closed, ['root']);
    expect(tree.root.opened, isEmpty);
  });
  for (final failure in IconOpenProblem.values) {
    test('closes admitted parents after $failure opening a component', () {
      final tree = _Tree(bytes)..assets.failure = failure;
      final result = tree.read();
      expect(result.image, isNull);
      expect(result.problem, switch (failure) {
        IconOpenProblem.missing => PackageIcon.missingMessage(
          'assets/icon.png',
        ),
        IconOpenProblem.blocked => packageIconLinkMessage('assets/icon.png'),
        IconOpenProblem.unreadable => packageIconUnreadable,
      });
      expect(tree.closed, ['assets', 'root']);
    });
  }
  test('close failure does not strand remaining parent handles', () {
    final tree = _Tree(bytes)..file.failClose = true;
    expect(tree.read().image?.side, 128);
    expect(tree.closed, ['icon.png', 'assets', 'root']);
  });
  test('near names produce the ordinal diagnostic without reading bytes', () {
    final tree = _Tree(bytes);
    tree.assets.children.clear();
    tree.file.name = 'Icon.png';
    tree.assets.add(tree.file);
    final result = tree.read();
    expect(
      result.problem,
      packageIconNameMessage('assets/icon.png', 'assets/Icon.png'),
    );
    expect(tree.file.reads, isEmpty);
    expect(tree.closed, ['Icon.png', 'assets', 'root']);
  });
  test('exact entry wins over an earlier near name', () {
    final tree = _Tree(bytes);
    final near = _Node('Icon.png', 8, IconNodeKind.file, tree.closed, bytes);
    tree.assets.children.clear();
    tree.assets.add(near);
    tree.assets.add(tree.file);
    expect(tree.read().image?.side, 128);
    expect(near.reads, isEmpty);
    expect(tree.assets.opened, ['icon.png']);
  });
  for (final invalid in [
    'size',
    'dimensions',
    'signature',
    'short header',
    'changed length',
    'short body',
    'read error',
  ]) {
    test('bounded reader rejects $invalid and closes handles', () {
      final tree = _Tree(bytes);
      switch (invalid) {
        case 'size':
          tree.file.reportedLength = PackageIcon.maxBytes + 1;
        case 'dimensions':
          tree.file.bytes = Uint8List.fromList(bytes)..[18] = 4;
        case 'signature':
          tree.file.bytes = Uint8List.fromList(bytes)..[0] = 0;
        case 'short header':
          tree.file.shortRead = 0;
        case 'changed length':
          tree.file.changeLength = true;
        case 'short body':
          tree.file.shortRead = 1;
        case 'read error':
          tree.file.failRead = true;
      }
      expect(tree.read().image, isNull);
      expect(tree.file.reads.first, PackageIcon.headerLength);
      expect(tree.file.reads.length, invalid == 'short body' ? 2 : 1);
      expect(tree.closed, ['icon.png', 'assets', 'root']);
    });
  }
  test('unsafe declarations never open a root', () {
    for (final path in ['../icon.png', '/icon.png', 'assets/../icon.png']) {
      var opens = 0;
      final result = readConfinedPackageIcon(
        'unused',
        path,
        openRoot: (_) {
          opens++;
          throw StateError('must not open');
        },
      );
      expect(result.image, isNull);
      expect(opens, 0);
    }
  });
}

IconReadNode _workerRoot(String caller) {
  if (Isolate.current.controlPort.hashCode.toString() == caller) {
    throw StateError('reader ran on the calling isolate');
  }
  return _Tree(
    File('../../tests/fixtures/package-icons/valid-128.png').readAsBytesSync(),
  ).root;
}

final class _Tree {
  _Tree(Uint8List bytes) {
    root = _Node('root', 1, IconNodeKind.directory, closed, bytes);
    assets = _Node('assets', 2, IconNodeKind.directory, closed, bytes);
    file = _Node('icon.png', 3, IconNodeKind.file, closed, bytes);
    root.add(assets);
    assets.add(file);
  }
  final closed = <String>[];
  late final _Node root, assets, file;
  PackageIconRead read() => readConfinedPackageIcon(
    'unused',
    'assets/icon.png',
    openRoot: (_) => root,
  );
}

final class _Node implements IconReadNode {
  _Node(this.name, this.identity, this.kind, this.closed, this.bytes);
  @override
  final capability = Object();
  @override
  Object? parent;
  @override
  String name;
  @override
  Object identity;
  @override
  IconNodeKind kind;
  final List<String> closed;
  Uint8List bytes;
  final children = <(IconDirectoryEntry, _Node)>[];
  final reads = <int>[];
  final opened = <String>[];
  Object? entryParent;
  IconOpenProblem? failure;
  int? reportedLength, shortRead;
  bool changeLength = false, failRead = false, failClose = false;
  var offset = 0;
  void add(_Node node) {
    node.parent = capability;
    children.add((
      IconDirectoryEntry(node.name, node.identity, capability),
      node,
    ));
  }

  @override
  Iterable<IconDirectoryEntry> entries() => children.map(
    (item) => entryParent == null
        ? item.$1
        : IconDirectoryEntry(item.$1.name, item.$1.identity, entryParent!),
  );
  @override
  IconReadNode open(IconDirectoryEntry entry, {required bool directory}) {
    if (failure case final problem?) throw IconOpenFailure(problem);
    opened.add(entry.name);
    return children.firstWhere((item) => identical(item.$1, entry)).$2;
  }

  @override
  int get length =>
      (reportedLength ?? bytes.length) +
      (changeLength && reads.isNotEmpty ? 1 : 0);
  @override
  Uint8List read(int count) {
    reads.add(count);
    if (failRead) throw StateError('unreadable');
    var end = (offset + count).clamp(0, bytes.length);
    if (shortRead == reads.length - 1) end--;
    final result = Uint8List.sublistView(bytes, offset, end);
    offset = end;
    return result;
  }

  @override
  void close() {
    closed.add(name);
    if (failClose) throw StateError('close failed');
  }
}
