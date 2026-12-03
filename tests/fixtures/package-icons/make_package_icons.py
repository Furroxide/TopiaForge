"""Write the shared package icon cases beside this script.

    python -I make_package_icons.py

Only the standard library is used: zlib for the image data, binascii.crc32 for the chunk checks. cases.json says
what each file must produce. The checkers, package_icon.dart in packages/launcher_domain and PackageIcon.cs in
src/TopiaForge.ModManager.Core, read only a file's length and its first 33 bytes, so only the headers and the byte
counts matter to them. The valid files are also real, decodable images for the hosts' own tests.

Every file stays tiny except too-many-bytes.png, which has to be one byte past the 262,144-byte limit.
"""

from __future__ import annotations

import binascii
import struct
import zlib
from pathlib import Path

HERE = Path(__file__).resolve().parent
SIGNATURE = b"\x89PNG\r\n\x1a\n"
MAX_BYTES = 262_144


def chunk(kind: bytes, data: bytes) -> bytes:
    return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", binascii.crc32(kind + data))


def png(width: int, height: int, colour: tuple[int, ...], *, first: bytes = b"") -> bytes:
    """A flat-colour 8-bit PNG: RGB for three channels, RGBA for four. `first` goes before IHDR."""
    colour_type = 6 if len(colour) == 4 else 2
    header = struct.pack(">IIBBBBB", width, height, 8, colour_type, 0, 0, 0)
    rows = (b"\x00" + bytes(colour) * width) * height
    return (
        SIGNATURE
        + first
        + chunk(b"IHDR", header)
        + chunk(b"IDAT", zlib.compress(rows, 9))
        + chunk(b"IEND", b"")
    )


def padded(image: bytes, total: int) -> bytes:
    """`image` with a private ancillary chunk, paDd, before IEND, so the file is exactly `total` bytes long."""
    end = chunk(b"IEND", b"")
    return image[: -len(end)] + chunk(b"paDd", bytes(total - len(image) - 12)) + end


def jpeg() -> bytes:
    """A baseline JPEG of one 8 x 8 grey block, which is what a renamed photo starts like."""

    def segment(marker: int, payload: bytes) -> bytes:
        return bytes([0xFF, marker]) + struct.pack(">H", len(payload) + 2) + payload

    one_code = bytes([1] + [0] * 15)  # a Huffman table with a single one-bit code
    return b"".join(
        [
            b"\xff\xd8",
            segment(0xE0, b"JFIF\x00\x01\x01\x00\x00\x01\x00\x01\x00\x00"),
            segment(0xDB, b"\x00" + bytes([1] * 64)),
            segment(0xC0, struct.pack(">BHHB", 8, 8, 8, 1) + b"\x01\x11\x00"),
            segment(0xC4, b"\x00" + one_code + b"\x00"),  # DC: the code means "no difference"
            segment(0xC4, b"\x10" + one_code + b"\x00"),  # AC: the code means "end of block"
            segment(0xDA, b"\x01\x01\x00\x00\x3f\x00"),
            b"\x3f",  # DC code 0, end-of-block code 0, padded with one bits
            b"\xff\xd9",
        ]
    )


def cases() -> dict[str, bytes]:
    valid_128 = png(128, 128, (0x2E, 0x7D, 0x32, 0xFF))
    return {
        "valid-128.png": valid_128,
        "valid-512.png": png(512, 512, (0x1E, 0x88, 0xE5)),
        "too-small-64.png": png(64, 64, (0x80, 0x80, 0x80)),
        "too-large-1024.png": png(1024, 1024, (0x80, 0x80, 0x80)),
        "not-square-300x200.png": png(300, 200, (0x80, 0x80, 0x80)),
        "jpeg.jpg": jpeg(),
        "truncated-header.png": valid_128[:20],
        "first-chunk-text.png": png(
            256, 256, (0x80, 0x80, 0x80), first=chunk(b"tEXt", b"Comment\x00Not a header")
        ),
        "too-many-bytes.png": padded(png(256, 256, (0x80, 0x80, 0x80)), MAX_BYTES + 1),
    }


def main() -> None:
    for name, data in cases().items():
        (HERE / name).write_bytes(data)
        print(f"{name}: {len(data):,} bytes")


if __name__ == "__main__":
    main()
