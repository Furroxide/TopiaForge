part of 'confined_package_icon.dart';

final class _PosixIconApi {
  static final instance = _PosixIconApi();
  final mac = Platform.isMacOS;
  late final library = DynamicLibrary.open(
    mac ? '/usr/lib/libSystem.B.dylib' : 'libc.so.6',
  );
  late final openRoot = library
      .lookupFunction<
        Int32 Function(Pointer<Uint8>, Int32),
        int Function(Pointer<Uint8>, int)
      >('open');
  late final openAt = library
      .lookupFunction<
        Int32 Function(Int32, Pointer<Uint8>, Int32),
        int Function(int, Pointer<Uint8>, int)
      >('openat');
  late final close = library
      .lookupFunction<Int32 Function(Int32), int Function(int)>('close');
  late final fdOpenDir = library
      .lookupFunction<
        Pointer<Void> Function(Int32),
        Pointer<Void> Function(int)
      >(Abi.current() == Abi.macosX64 ? r'fdopendir$INODE64' : 'fdopendir');
  late final readDir = library
      .lookupFunction<
        Pointer<Uint8> Function(Pointer<Void>),
        Pointer<Uint8> Function(Pointer<Void>)
      >(
        mac
            ? (Abi.current() == Abi.macosX64 ? r'readdir$INODE64' : 'readdir')
            : 'readdir64',
      );
  late final closeDir = library
      .lookupFunction<
        Int32 Function(Pointer<Void>),
        int Function(Pointer<Void>)
      >('closedir');
  late final read = library
      .lookupFunction<
        IntPtr Function(Int32, Pointer<Void>, UintPtr),
        int Function(int, Pointer<Void>, int)
      >('read');
  late final errno = library
      .lookupFunction<Pointer<Int32> Function(), Pointer<Int32> Function()>(
        mac ? '__error' : '__errno_location',
      );
  late final malloc = library
      .lookupFunction<
        Pointer<Void> Function(UintPtr),
        Pointer<Void> Function(int)
      >('malloc');
  late final free = library
      .lookupFunction<
        Void Function(Pointer<Void>),
        void Function(Pointer<Void>)
      >('free');
  late final statx = library
      .lookupFunction<
        Int32 Function(Int32, Pointer<Uint8>, Int32, Uint32, Pointer<Void>),
        int Function(int, Pointer<Uint8>, int, int, Pointer<Void>)
      >('statx');
  late final fstat = library
      .lookupFunction<
        Int32 Function(Int32, Pointer<Void>),
        int Function(int, Pointer<Void>)
      >(Abi.current() == Abi.macosX64 ? r'fstat$INODE64' : 'fstat');

  int flags(bool directory) => mac
      ? 0x01000000 | 0x100 | 4 | (directory ? 0x00100000 : 0)
      : 0x80000 |
            (Abi.current() == Abi.linuxArm64 ? 0x8000 : 0x20000) |
            0x800 |
            (directory
                ? (Abi.current() == Abi.linuxArm64 ? 0x4000 : 0x10000)
                : 0);

  Pointer<Uint8> alloc(int bytes) {
    final block = malloc(bytes).cast<Uint8>();
    if (block == nullptr) throw _unreadableIcon;
    block.asTypedList(bytes).fillRange(0, bytes, 0);
    return block;
  }

  Pointer<Uint8> text(String value) {
    if (value.contains('\x00')) throw _unreadableIcon;
    final bytes = utf8.encode(value);
    final pointer = alloc(bytes.length + 1);
    pointer.asTypedList(bytes.length).setAll(0, bytes);
    return pointer;
  }

  Never failure(int code) {
    if (code == 2) throw const IconOpenFailure(IconOpenProblem.missing);
    if (code == 20 || code == (mac ? 62 : 40)) throw _blockedIcon;
    throw _unreadableIcon;
  }

  ({int identity, int size, IconNodeKind kind}) information(int fd) {
    final error = errno;
    final buffer = alloc(mac ? 144 : 256);
    try {
      final data = ByteData.sublistView(buffer.asTypedList(mac ? 144 : 256));
      int mode;
      int identity;
      int size;
      if (mac) {
        // Darwin's 64-bit-inode stat ABI on x64 and arm64: mode@4,
        // inode@8, four 64-bit timespec pairs, then file size@96.
        if (fstat(fd, buffer.cast()) != 0) failure(error().value);
        mode = data.getUint16(4, Endian.host);
        identity = data.getUint64(8, Endian.host);
        size = data.getInt64(96, Endian.host);
      } else {
        // Linux statx has one fixed UAPI layout. AT_EMPTY_PATH binds this
        // query to fd, without a second pathname lookup or libc stat ABI.
        final empty = text('');
        try {
          if (statx(fd, empty, 0x1000, 0x301, buffer.cast()) != 0) {
            failure(error().value);
          }
        } finally {
          free(empty.cast());
        }
        if (data.getUint32(0, Endian.host) & 0x301 != 0x301) {
          throw _unreadableIcon;
        }
        mode = data.getUint16(28, Endian.host);
        identity = data.getUint64(32, Endian.host);
        size = data.getUint64(40, Endian.host);
      }
      if (size < 0) throw _unreadableIcon;
      return (
        identity: identity,
        size: size,
        kind: switch (mode & 0xf000) {
          0x4000 => IconNodeKind.directory,
          0x8000 => IconNodeKind.file,
          _ => IconNodeKind.blocked,
        },
      );
    } finally {
      free(buffer.cast());
    }
  }
}
