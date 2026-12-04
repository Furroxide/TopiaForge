part of 'confined_package_icon.dart';

/// A Windows identifier includes its volume and its native width. A 64-bit
/// compatibility value is never compared to a truncated 128-bit value.
final class WindowsIconIdentity {
  const WindowsIconIdentity.extended(this.volume, this.low, this.high);
  const WindowsIconIdentity.legacy(this.volume, this.low) : high = null;
  final int volume, low;
  final int? high;

  bool get available => high == null
      ? low != 0 && low != -1
      : !(low == 0 && high == 0) && !(low == -1 && high == -1);

  @override
  bool operator ==(Object other) =>
      other is WindowsIconIdentity &&
      volume == other.volume &&
      low == other.low &&
      high == other.high;
  @override
  int get hashCode => Object.hash(volume, low, high);
}

bool iconIdentityAvailable(Object identity) => switch (identity) {
  WindowsIconIdentity value => value.available,
  int value => value != 0 && value != -1,
  _ => false,
};

final class WindowsIconIdentityUnsupported implements Exception {
  const WindowsIconIdentityUnsupported();
}

WindowsIconIdentity windowsIconLegacyIdentity(
  int volume,
  int id,
  String fileSystem,
) {
  // ReFS explicitly does not guarantee uniqueness for its 64-bit values.
  if (fileSystem.isEmpty || fileSystem.toUpperCase() == 'REFS') {
    throw _unreadableIcon;
  }
  final value = WindowsIconIdentity.legacy(volume, id);
  if (!value.available) throw _unreadableIcon;
  return value;
}

bool windowsIconExtendedQueryUnsupported(int status) =>
    switch (status & 0xffffffff) {
      0xc0000002 || 0xc0000003 || 0xc00000bb => true,
      _ => false,
    };

bool windowsIconExtendedHandleUnsupported(int error) => switch (error) {
  1 || 50 || 87 || 120 => true,
  _ => false,
};

WindowsIconIdentity windowsIconIdentityWithFallback(
  WindowsIconIdentity Function() extended,
  WindowsIconIdentity Function() legacy,
) {
  WindowsIconIdentity result;
  try {
    result = extended();
    if (result.high == null || !result.available) throw _unreadableIcon;
  } on WindowsIconIdentityUnsupported {
    result = legacy();
    if (result.high != null || !result.available) throw _unreadableIcon;
  }
  return result;
}

/// Parses the native records before filename filtering. Every observation,
/// including dot entries and names outside UTF-8, consumes the same budget.
List<IconDirectoryEntry> readPosixIconEntries({
  required Uint8List? Function() next,
  required bool mac,
  required Object parent,
  int limit = 65536,
}) {
  final result = <IconDirectoryEntry>[];
  var observed = 0;
  while (true) {
    final bytes = next();
    if (bytes == null) return result;
    if (++observed > limit) throw _unreadableIcon;
    final nameOffset = mac ? 21 : 19;
    if (bytes.length <= nameOffset) throw _unreadableIcon;
    final head = ByteData.sublistView(bytes);
    final recordLength = head.getUint16(16, Endian.host);
    if (recordLength != bytes.length) throw _unreadableIcon;
    final nameLength = mac
        ? head.getUint16(18, Endian.host)
        : bytes.indexOf(0, nameOffset) - nameOffset;
    if (nameLength < 1 ||
        nameOffset + nameLength >= recordLength ||
        bytes[nameOffset + nameLength] != 0) {
      throw _unreadableIcon;
    }
    String name;
    try {
      name = utf8.decode(bytes.sublist(nameOffset, nameOffset + nameLength));
    } on FormatException {
      continue;
    }
    if (name == '.' || name == '..') continue;
    result.add(
      IconDirectoryEntry(name, head.getUint64(0, Endian.host), parent),
    );
  }
}
