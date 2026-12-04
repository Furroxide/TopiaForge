part of 'confined_package_icon.dart';

final class _WindowsIconNode implements IconReadNode {
  _WindowsIconNode(this.handle, this.name, this.parent);
  final Pointer<Void> handle;
  final _api = _WindowsIconApi.instance;
  bool _closed = false;
  @override
  final capability = Object();
  @override
  final Object? parent;
  @override
  final String name;

  static _WindowsIconNode root(String root) {
    final api = _WindowsIconApi.instance;
    final full = p.normalize(p.absolute(root));
    final extended = root.startsWith(r'\\?\')
        ? root
        : full.startsWith(r'\\')
        ? '\\\\?\\UNC\\${full.substring(2)}'
        : '\\\\?\\$full';
    final name = api.wide(extended);
    try {
      // Pin the admitted root without following a root reparse point. Its
      // ancestors are outside the package capability; descendants are not.
      final handle = api.create(
        name,
        0x00100081,
        3,
        nullptr,
        3,
        0x02200000,
        nullptr,
      );
      if (handle.address == -1 || handle.address == 0xffffffffffffffff) {
        _windowsIconFailure(api.error());
      }
      return _WindowsIconNode(handle, '', null);
    } finally {
      api.free(name);
    }
  }

  ({int identity, int size, IconNodeKind kind}) _information() {
    if (_closed) throw _unreadableIcon;
    final memory = _api.alloc(52);
    try {
      if (_api.info(handle, memory.cast()) == 0 || _api.fileType(handle) != 1) {
        throw _unreadableIcon;
      }
      // BY_HANDLE_FILE_INFORMATION: 32-bit DWORD/FILETIME fields on both
      // supported Windows ABIs, including the high/low file index and size.
      final data = ByteData.sublistView(memory.asTypedList(52));
      final attributes = data.getUint32(0, Endian.little);
      return (
        identity:
            (data.getUint32(44, Endian.little) << 32) |
            data.getUint32(48, Endian.little),
        size:
            (data.getUint32(32, Endian.little) << 32) |
            data.getUint32(36, Endian.little),
        kind: attributes & 0x400 != 0
            ? IconNodeKind.blocked
            : attributes & 0x10 != 0
            ? IconNodeKind.directory
            : IconNodeKind.file,
      );
    } finally {
      _api.free(memory);
    }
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
    final scope = _IconNativeScope(_api.free);
    try {
      final buffer = scope.keep(_api.alloc(65536));
      final status = scope
          .keep(_api.alloc(sizeOf<_IconIoStatus>()))
          .cast<_IconIoStatus>();
      final result = <IconDirectoryEntry>[];
      var first = true;
      while (true) {
        final code = _api.queryDirectory(
          handle,
          nullptr,
          nullptr,
          nullptr,
          status,
          buffer.cast(),
          65536,
          37,
          0,
          nullptr,
          first ? 1 : 0,
        );
        first = false;
        if ((code & 0xffffffff) == 0x80000006) return result;
        if (code != 0) _windowsIconFailure(code, nt: true);
        final count = status.ref.information;
        if (count < 104 || count > 65536) throw _unreadableIcon;
        final data = ByteData.sublistView(buffer.asTypedList(count));
        var offset = 0;
        while (true) {
          if (offset + 104 > count) throw _unreadableIcon;
          final next = data.getUint32(offset, Endian.little);
          final bytes = data.getUint32(offset + 60, Endian.little);
          if (bytes.isOdd || bytes == 0 || offset + 104 + bytes > count) {
            throw _unreadableIcon;
          }
          final name = String.fromCharCodes([
            for (var index = 0; index < bytes; index += 2)
              data.getUint16(offset + 104 + index, Endian.little),
          ]);
          if (name != '.' && name != '..') {
            result.add(
              IconDirectoryEntry(
                name,
                data.getUint64(offset + 96, Endian.little),
                capability,
              ),
            );
            if (result.length > 65536) throw _unreadableIcon;
          }
          if (next == 0) break;
          if (next < 104 + bytes || next % 8 != 0) throw _unreadableIcon;
          offset += next;
        }
      }
    } finally {
      scope.close();
    }
  }

  @override
  IconReadNode open(IconDirectoryEntry entry, {required bool directory}) {
    if (!identical(entry.parent, capability) || _closed) throw _blockedIcon;
    final scope = _IconNativeScope(_api.free);
    try {
      final text = scope.keep(_api.wide(entry.name));
      final name = scope
          .keep(_api.alloc(sizeOf<_IconUnicodeString>()))
          .cast<_IconUnicodeString>();
      final attrs = scope
          .keep(_api.alloc(sizeOf<_IconObjectAttributes>()))
          .cast<_IconObjectAttributes>();
      final status = scope
          .keep(_api.alloc(sizeOf<_IconIoStatus>()))
          .cast<_IconIoStatus>();
      final output = scope
          .keep(_api.alloc(sizeOf<Pointer<Void>>()))
          .cast<Pointer<Void>>();
      name.ref
        ..length = entry.name.length * 2
        ..maximumLength = (entry.name.length + 1) * 2
        ..buffer = text;
      attrs.ref
        ..length = sizeOf<_IconObjectAttributes>()
        ..root = handle
        ..name = name
        ..attributes = 0x1000;
      // OBJ_DONT_REPARSE applies to the relative open from this exact parent.
      final code = _api.open(
        output,
        0x00100081,
        attrs,
        status,
        nullptr,
        0,
        3,
        1,
        0x20 | (directory ? 1 : 0x40),
        nullptr,
        0,
      );
      if (code != 0) {
        if (output.value != nullptr) _api.close(output.value);
        _windowsIconFailure(code, nt: true);
      }
      if (output.value == nullptr) throw _unreadableIcon;
      return _WindowsIconNode(output.value, entry.name, capability);
    } finally {
      scope.close();
    }
  }

  @override
  Uint8List read(int count) {
    if (_closed || count < 0 || count > PackageIcon.maxBytes)
      throw _unreadableIcon;
    if (count == 0) return Uint8List(0);
    final scope = _IconNativeScope(_api.free);
    try {
      final buffer = scope.keep(_api.alloc(count));
      final received = scope.keep(_api.alloc(4)).cast<Uint32>();
      if (_api.read(handle, buffer.cast(), count, received, nullptr) == 0 ||
          received.value > count) {
        throw _unreadableIcon;
      }
      return Uint8List.fromList(buffer.asTypedList(received.value));
    } finally {
      scope.close();
    }
  }

  @override
  void close() {
    if (!_closed) {
      _closed = true;
      _api.close(handle);
    }
  }
}
