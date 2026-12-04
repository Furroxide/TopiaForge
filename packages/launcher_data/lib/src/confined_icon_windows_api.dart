part of 'confined_package_icon.dart';

final class _IconUnicodeString extends Struct {
  @Uint16()
  external int length;
  @Uint16()
  external int maximumLength;
  external Pointer<Uint16> buffer;
}

final class _IconObjectAttributes extends Struct {
  @Uint32()
  external int length;
  external Pointer<Void> root;
  external Pointer<_IconUnicodeString> name;
  @Uint32()
  external int attributes;
  external Pointer<Void> security;
  external Pointer<Void> quality;
}

final class _IconIoStatus extends Struct {
  external Pointer<Void> status;
  @UintPtr()
  external int information;
}

final class _WindowsIconApi {
  static final instance = _WindowsIconApi();
  final kernel = DynamicLibrary.open('kernel32.dll');
  final nt = DynamicLibrary.open('ntdll.dll');
  late final create = kernel
      .lookupFunction<
        Pointer<Void> Function(
          Pointer<Uint16>,
          Uint32,
          Uint32,
          Pointer<Void>,
          Uint32,
          Uint32,
          Pointer<Void>,
        ),
        Pointer<Void> Function(
          Pointer<Uint16>,
          int,
          int,
          Pointer<Void>,
          int,
          int,
          Pointer<Void>,
        )
      >('CreateFileW');
  late final open = nt
      .lookupFunction<
        Int32 Function(
          Pointer<Pointer<Void>>,
          Uint32,
          Pointer<_IconObjectAttributes>,
          Pointer<_IconIoStatus>,
          Pointer<Void>,
          Uint32,
          Uint32,
          Uint32,
          Uint32,
          Pointer<Void>,
          Uint32,
        ),
        int Function(
          Pointer<Pointer<Void>>,
          int,
          Pointer<_IconObjectAttributes>,
          Pointer<_IconIoStatus>,
          Pointer<Void>,
          int,
          int,
          int,
          int,
          Pointer<Void>,
          int,
        )
      >('NtCreateFile');
  late final queryDirectory = nt
      .lookupFunction<
        Int32 Function(
          Pointer<Void>,
          Pointer<Void>,
          Pointer<Void>,
          Pointer<Void>,
          Pointer<_IconIoStatus>,
          Pointer<Void>,
          Uint32,
          Uint32,
          Uint8,
          Pointer<Void>,
          Uint8,
        ),
        int Function(
          Pointer<Void>,
          Pointer<Void>,
          Pointer<Void>,
          Pointer<Void>,
          Pointer<_IconIoStatus>,
          Pointer<Void>,
          int,
          int,
          int,
          Pointer<Void>,
          int,
        )
      >('NtQueryDirectoryFile');
  late final info = kernel
      .lookupFunction<
        Int32 Function(Pointer<Void>, Pointer<Void>),
        int Function(Pointer<Void>, Pointer<Void>)
      >('GetFileInformationByHandle');
  late final infoEx = kernel
      .lookupFunction<
        Int32 Function(Pointer<Void>, Int32, Pointer<Void>, Uint32),
        int Function(Pointer<Void>, int, Pointer<Void>, int)
      >('GetFileInformationByHandleEx');
  late final volumeInfo = nt
      .lookupFunction<
        Int32 Function(
          Pointer<Void>,
          Pointer<_IconIoStatus>,
          Pointer<Void>,
          Uint32,
          Uint32,
        ),
        int Function(
          Pointer<Void>,
          Pointer<_IconIoStatus>,
          Pointer<Void>,
          int,
          int,
        )
      >('NtQueryVolumeInformationFile');
  late final fileType = kernel
      .lookupFunction<
        Uint32 Function(Pointer<Void>),
        int Function(Pointer<Void>)
      >('GetFileType');
  late final read = kernel
      .lookupFunction<
        Int32 Function(
          Pointer<Void>,
          Pointer<Void>,
          Uint32,
          Pointer<Uint32>,
          Pointer<Void>,
        ),
        int Function(
          Pointer<Void>,
          Pointer<Void>,
          int,
          Pointer<Uint32>,
          Pointer<Void>,
        )
      >('ReadFile');
  late final close = kernel
      .lookupFunction<
        Int32 Function(Pointer<Void>),
        int Function(Pointer<Void>)
      >('CloseHandle');
  late final error = kernel.lookupFunction<Uint32 Function(), int Function()>(
    'GetLastError',
  );
  late final heap = kernel
      .lookupFunction<Pointer<Void> Function(), Pointer<Void> Function()>(
        'GetProcessHeap',
      )();
  late final heapAlloc = kernel
      .lookupFunction<
        Pointer<Void> Function(Pointer<Void>, Uint32, UintPtr),
        Pointer<Void> Function(Pointer<Void>, int, int)
      >('HeapAlloc');
  late final heapFree = kernel
      .lookupFunction<
        Int32 Function(Pointer<Void>, Uint32, Pointer<Void>),
        int Function(Pointer<Void>, int, Pointer<Void>)
      >('HeapFree');

  Pointer<Uint8> alloc(int bytes) {
    final block = heapAlloc(heap, 8, bytes).cast<Uint8>();
    if (block == nullptr) throw _unreadableIcon;
    return block;
  }

  void free(Pointer pointer) {
    heapFree(heap, 0, pointer.cast());
  }

  Pointer<Uint16> wide(String value) {
    if (value.contains('\x00') || value.length > 32766) throw _unreadableIcon;
    final result = alloc((value.length + 1) * 2).cast<Uint16>();
    result.asTypedList(value.length).setAll(0, value.codeUnits);
    return result;
  }
}

Never _windowsIconFailure(int error, {bool nt = false}) {
  final code = error & 0xffffffff;
  if ((!nt && (code == 2 || code == 3)) ||
      (nt &&
          (code == 0xc0000034 || code == 0xc000003a || code == 0xc000000f))) {
    throw const IconOpenFailure(IconOpenProblem.missing);
  }
  if ((nt &&
          (code == 0xc000050b || code == 0xc0000103 || code == 0xc00000ba)) ||
      (!nt && code == 267)) {
    throw _blockedIcon;
  }
  throw _unreadableIcon;
}

final class _IconNativeScope {
  _IconNativeScope(this.free);
  final void Function(Pointer) free;
  final _pointers = <Pointer>[];
  Pointer<T> keep<T extends NativeType>(Pointer<T> pointer) {
    _pointers.add(pointer);
    return pointer;
  }

  void close() {
    for (final pointer in _pointers.reversed) {
      free(pointer);
    }
    _pointers.clear();
  }
}
