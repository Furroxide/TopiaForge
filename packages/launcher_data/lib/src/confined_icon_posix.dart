part of 'confined_package_icon.dart';

final class _PosixIconNode implements IconReadNode {
  _PosixIconNode(this.fd, this.name, this.parent);
  final int fd;
  final _api = _PosixIconApi.instance;
  bool _closed = false;
  @override
  final capability = Object();
  @override
  final Object? parent;
  @override
  final String name;

  static _PosixIconNode root(String root) {
    final api = _PosixIconApi.instance;
    final path = api.text(p.normalize(p.absolute(root)));
    try {
      final fd = api.openRoot(path, api.flags(true));
      if (fd < 0) api.failure();
      return _PosixIconNode(fd, '', null);
    } finally {
      api.free(path.cast());
    }
  }

  ({int identity, int size, IconNodeKind kind}) _information() {
    if (_closed) throw _unreadableIcon;
    return _api.information(fd);
  }

  @override
  int get identity => _information().identity;
  @override
  IconNodeKind get kind => _information().kind;
  @override
  int get length => _information().size;

  @override
  List<IconDirectoryEntry> entries() {
    if (kind != IconNodeKind.directory) throw _blockedIcon;
    // A new description of this anchored directory gives enumeration its own
    // offset. O_CLOEXEC is applied atomically, before fdopendir takes ownership.
    final dot = _api.text('.');
    int enumerationFd;
    try {
      enumerationFd = _api.openAt(fd, dot, _api.flags(true));
    } finally {
      _api.free(dot.cast());
    }
    if (enumerationFd < 0) _api.failure();
    Pointer<Void> directory;
    try {
      directory = _api.fdOpenDir(enumerationFd);
    } on Object {
      _api.close(enumerationFd);
      rethrow;
    }
    if (directory == nullptr) {
      final error = _api.errno().value;
      _api.close(enumerationFd);
      _api.errno().value = error;
      _api.failure();
    }
    try {
      final result = <IconDirectoryEntry>[];
      while (true) {
        _api.errno().value = 0;
        final item = _api.readDir(directory);
        if (item == nullptr) {
          if (_api.errno().value != 0) _api.failure();
          return result;
        }
        final head = ByteData.sublistView(item.asTypedList(21));
        final recordLength = head.getUint16(16, Endian.host);
        final nameOffset = _api.mac ? 21 : 19;
        if (recordLength <= nameOffset || recordLength > 65535) {
          throw _unreadableIcon;
        }
        final bytes = item.asTypedList(recordLength);
        final nameLength = _api.mac
            ? head.getUint16(18, Endian.host)
            : bytes.indexOf(0, nameOffset) - nameOffset;
        if (nameLength < 1 ||
            nameOffset + nameLength >= recordLength ||
            bytes[nameOffset + nameLength] != 0) {
          throw _unreadableIcon;
        }
        String name;
        try {
          name = utf8.decode(
            bytes.sublist(nameOffset, nameOffset + nameLength),
          );
        } on FormatException {
          continue;
        }
        if (name == '.' || name == '..') continue;
        result.add(
          IconDirectoryEntry(name, head.getUint64(0, Endian.host), capability),
        );
        if (result.length > 65536) throw _unreadableIcon;
      }
    } finally {
      _api.closeDir(directory);
    }
  }

  @override
  IconReadNode open(IconDirectoryEntry entry, {required bool directory}) {
    if (!identical(entry.parent, capability) || _closed) throw _blockedIcon;
    final name = _api.text(entry.name);
    try {
      final child = _api.openAt(fd, name, _api.flags(directory));
      if (child < 0) _api.failure();
      return _PosixIconNode(child, entry.name, capability);
    } finally {
      _api.free(name.cast());
    }
  }

  @override
  Uint8List read(int count) {
    if (_closed || count < 0 || count > PackageIcon.maxBytes)
      throw _unreadableIcon;
    if (count == 0) return Uint8List(0);
    final buffer = _api.alloc(count);
    try {
      final received = _api.read(fd, buffer.cast(), count);
      if (received < 0 || received > count) throw _unreadableIcon;
      return Uint8List.fromList(buffer.asTypedList(received));
    } finally {
      _api.free(buffer.cast());
    }
  }

  @override
  void close() {
    if (!_closed) {
      _closed = true;
      _api.close(fd);
    }
  }
}
