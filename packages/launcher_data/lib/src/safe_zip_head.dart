part of 'safe_zip_archive.dart';

/// Tells [SafeZipEntry.readHead] that the head is complete. The decoders pass
/// on unchanged any error that is not about the data, as they do for the
/// bounded output's [StateError], so this stops them where they are.
final class _HeadComplete implements Exception {
  const _HeadComplete();
}

/// Keeps the first [limit] bytes written to it, then stops the decoder.
class _HeadOutput extends OutputStream {
  _HeadOutput(this.limit)
    : _head = OutputMemoryStream(size: limit),
      super(byteOrder: ByteOrder.littleEndian);

  final int limit;
  final OutputMemoryStream _head;

  Uint8List get bytes => _head.getBytes();

  int get _room => limit - _head.length;

  @override
  int get length => _head.length;
  @override
  void clear() => _head.clear();
  @override
  void flush() {}
  @override
  Uint8List subset(int start, [int? end]) => _head.subset(start, end);

  @override
  void writeByte(int value) {
    if (_room == 0) throw const _HeadComplete();
    _head.writeByte(value);
    if (_room == 0) throw const _HeadComplete();
  }

  @override
  void writeBytes(List<int> bytes, {int? length}) {
    final count = length ?? bytes.length;
    if (count >= _room) {
      _head.writeBytes(bytes, length: _room);
      throw const _HeadComplete();
    }
    _head.writeBytes(bytes, length: count);
  }

  /// A stored entry arrives as one stream: only its head is copied, and the
  /// stream is left where it was.
  @override
  void writeStream(InputStream stream) {
    final start = stream.position;
    final count = stream.length;
    final room = _room;
    _head.writeBytes(
      stream.readBytes(count < room ? count : room).toUint8List(),
    );
    stream.setPosition(start);
    if (count >= room) throw const _HeadComplete();
  }

  @override
  void writeBackReference(int distance, int count) {
    if (count >= _room) {
      _head.writeBackReference(distance, _room);
      throw const _HeadComplete();
    }
    _head.writeBackReference(distance, count);
  }
}
