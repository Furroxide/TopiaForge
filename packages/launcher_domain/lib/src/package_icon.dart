/// The package icon contract: the PNG a manifest's `icon` names, checked on
/// its header before anything decodes it.
///
/// Mirrors `PackageIcon` in `src/TopiaForge.ModManager.Core`. The cases under
/// `tests/fixtures/package-icons` run against both checkers.
library;

/// Why an icon breaks the contract. A check reports the first one, in this
/// order.
enum PackageIconProblem {
  /// The file does not start with the 8-byte PNG signature, or is shorter.
  notPng('not-png'),

  /// The file starts with the signature but ends before the IHDR chunk does.
  truncated('truncated'),

  /// The first chunk is not an IHDR chunk with 13 bytes of data.
  notIhdr('not-ihdr'),

  /// The width and the height differ.
  notSquare('not-square'),

  /// The side is under [PackageIcon.minSide] pixels.
  tooSmall('too-small'),

  /// The side is over [PackageIcon.maxSide] pixels.
  tooLarge('too-large'),

  /// The file is over [PackageIcon.maxBytes] bytes.
  tooManyBytes('too-many-bytes');

  const PackageIconProblem(this.wireName);

  /// The name the shared cases use.
  final String wireName;
}

/// The answer for one icon: valid, or exactly one problem.
final class PackageIconCheck {
  const PackageIconCheck._(this.problem, this.message, this.width, this.height);

  /// The first rule the icon breaks, or null when it meets the contract.
  final PackageIconProblem? problem;

  /// The problem in plain words, as `topiaforge check package` prints it, or
  /// empty when the icon meets the contract.
  final String message;

  /// The width and height from the IHDR chunk, or null when the check
  /// stopped before reading them.
  final int? width;
  final int? height;

  bool get isValid => problem == null;
}

/// The icon contract and its checker.
abstract final class PackageIcon {
  /// Where an icon conventionally lives in a package.
  static const conventionalPath = 'assets/icon.png';

  /// The smallest and largest side, in pixels.
  static const minSide = 128;
  static const maxSide = 512;

  /// The largest icon file, 256 KiB.
  static const maxBytes = 262144;

  /// The bytes a check reads: the PNG signature and the whole IHDR chunk.
  static const headerLength = 33;

  /// Checks a whole icon file.
  static PackageIconCheck check(List<int> bytes) =>
      checkHeader(bytes.length, bytes);

  /// Checks an icon file of [length] bytes from its first bytes, so a caller
  /// need not read a large file. [firstBytes] holds at least the first
  /// [headerLength] bytes, or the whole file when it is shorter. Only those
  /// bytes are read, and nothing is decoded.
  static PackageIconCheck checkHeader(int length, List<int> firstBytes) {
    final needed = length < headerLength ? length : headerLength;
    if (length < 0 ||
        firstBytes.length < needed ||
        firstBytes.length > length) {
      throw ArgumentError(
        'Pass the first $headerLength bytes of the icon file, or all of a '
        'shorter one, and its length.',
      );
    }
    if (length < _signature.length || !_matches(firstBytes, 0, _signature)) {
      return const PackageIconCheck._(
        PackageIconProblem.notPng,
        'The icon must be a PNG file; it does not start with the PNG '
        'signature.',
        null,
        null,
      );
    }
    if (length < headerLength) {
      return PackageIconCheck._(
        PackageIconProblem.truncated,
        'The icon must have a complete PNG header; it ends after $length '
        'bytes.',
        null,
        null,
      );
    }
    final chunkLength = _uint32(firstBytes, 8);
    if (chunkLength != 13 || !_matches(firstBytes, 12, _ihdr)) {
      return PackageIconCheck._(
        PackageIconProblem.notIhdr,
        _firstChunkMessage(firstBytes, chunkLength),
        null,
        null,
      );
    }
    final width = _uint32(firstBytes, 16);
    final height = _uint32(firstBytes, 20);
    PackageIconCheck answer(PackageIconProblem? problem, String message) =>
        PackageIconCheck._(problem, message, width, height);
    if (width != height) {
      return answer(
        PackageIconProblem.notSquare,
        'The icon must be square; it is $width × $height.',
      );
    }
    if (width < minSide) {
      return answer(
        PackageIconProblem.tooSmall,
        'The icon must be at least $minSide × $minSide pixels; it is '
        '$width × $height.',
      );
    }
    if (width > maxSide) {
      return answer(
        PackageIconProblem.tooLarge,
        'The icon must be at most $maxSide × $maxSide pixels; it is '
        '$width × $height.',
      );
    }
    if (length > maxBytes) {
      return answer(
        PackageIconProblem.tooManyBytes,
        'The icon must be at most ${_grouped(maxBytes)} bytes; it is '
        '${_grouped(length)} bytes.',
      );
    }
    return answer(null, '');
  }

  /// The reason given when the file the manifest names is not there.
  static String missingMessage(String path) =>
      'The icon file $path is missing.';
}

const _signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
const _ihdr = [0x49, 0x48, 0x44, 0x52];

bool _matches(List<int> bytes, int offset, List<int> expected) {
  for (var index = 0; index < expected.length; index++) {
    if (bytes[offset + index] != expected[index]) return false;
  }
  return true;
}

/// A big-endian unsigned 32-bit number, computed without bit shifts so it
/// stays positive wherever Dart's integers are 32-bit for bitwise operations.
int _uint32(List<int> bytes, int offset) =>
    ((bytes[offset] * 256 + bytes[offset + 1]) * 256 + bytes[offset + 2]) *
        256 +
    bytes[offset + 3];

String _firstChunkMessage(List<int> header, int chunkLength) {
  const rule = 'The icon must start with a 13-byte IHDR chunk;';
  final type = header.sublist(12, 16);
  final letters = type.every(
    (unit) => (unit >= 0x41 && unit <= 0x5A) || (unit >= 0x61 && unit <= 0x7A),
  );
  return letters
      ? '$rule it starts with a ${_grouped(chunkLength)}-byte '
            '${String.fromCharCodes(type)} chunk.'
      : '$rule its first chunk has an invalid type.';
}

/// [value] with a comma between each group of three digits, as the C#
/// checker's invariant "N0" format writes it.
String _grouped(int value) {
  final digits = '$value';
  final grouped = StringBuffer();
  for (var index = 0; index < digits.length; index++) {
    if (index > 0 && (digits.length - index) % 3 == 0) grouped.write(',');
    grouped.write(digits[index]);
  }
  return grouped.toString();
}
