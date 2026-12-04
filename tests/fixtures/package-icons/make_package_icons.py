"""Write the shared package icon cases beside this script, or check the committed ones.

    python -I make_package_icons.py           write the files
    python -I make_package_icons.py --check   regenerate them in memory and compare, byte for byte

Only the standard library is used: zlib for the image data, binascii.crc32 for the chunk checks. cases.json says
what each file must produce. The checkers, package_icon.dart in packages/launcher_domain and PackageIcon.cs in
src/TopiaForge.ModManager.Core, read only a file's length and its first 33 bytes, so only the headers and the byte
counts matter to them. The valid files are also real, decodable images for the hosts' own tests.

Every file stays tiny except too-many-bytes.png, which has to be one byte past the 262,144-byte limit.

The committed files were written by CPython 3.12 with zlib 1.3.1, which these bytes depend on. Another zlib, such as
the zlib-ng of CPython 3.14 on Windows, compresses the image data differently. --check then reports each such file as
differing only inside its zlib stream, which it confirms by decompressing both, and confirms that the header and the
length the checkers read, and so their answers, are unchanged.
"""

from __future__ import annotations

import argparse
import binascii
import struct
import sys
import zlib
from pathlib import Path

HERE = Path(__file__).resolve().parent
SIGNATURE = b"\x89PNG\r\n\x1a\n"
MAX_BYTES = 262_144
HEADER_LENGTH = 33
REFERENCE_ZLIB = "1.3.1"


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


def chunks(data: bytes) -> list[tuple[bytes, bytes]]:
    """The complete chunks after a PNG's signature, as (type, data) pairs."""
    found, offset = [], len(SIGNATURE)
    while offset + 12 <= len(data):
        length, kind = struct.unpack(">I4s", data[offset : offset + 8])
        found.append((kind, data[offset + 8 : offset + 8 + length]))
        offset += 12 + length
    return found


def same_image(committed: bytes, regenerated: bytes) -> bool:
    """Whether two PNGs differ only in how zlib packed the image data, and in the padding that keeps a size."""

    def image(data: bytes) -> tuple[list[tuple[bytes, bytes]], bytes]:
        parts = chunks(data)
        kept = [(kind, body) for kind, body in parts if kind not in (b"IDAT", b"paDd")]
        return kept, zlib.decompress(b"".join(body for kind, body in parts if kind == b"IDAT"))

    try:
        return committed[:8] == regenerated[:8] == SIGNATURE and image(committed) == image(regenerated)
    except zlib.error:
        return False


def checker_inputs(data: bytes) -> tuple[bytes, object]:
    """What the checkers read: the header, and the length wherever it can change an answer or its message."""
    length = len(data)
    return data[:HEADER_LENGTH], length if length < HEADER_LENGTH or length > MAX_BYTES else "within the limit"


def check() -> int:
    print(f"This Python's zlib is {zlib.ZLIB_RUNTIME_VERSION}; the committed files were written with {REFERENCE_ZLIB}.")
    failures = 0
    for name, data in cases().items():
        committed = (HERE / name).read_bytes()
        if committed == data:
            print(f"{name}: identical")
        elif same_image(committed, data) and checker_inputs(committed) == checker_inputs(data):
            print(
                f"{name}: differs only inside its zlib stream, a different zlib's choice; the header and length the "
                "checkers read are unchanged, so their answers still match"
            )
        else:
            print(f"{name}: DIFFERS where the checkers or the image differ")
            failures += 1
    return 1 if failures else 0


def main() -> int:
    parser = argparse.ArgumentParser(description="Write or check the shared package icon cases.")
    parser.add_argument("--check", action="store_true", help="compare regenerated bytes with the committed files")
    if parser.parse_args().check:
        return check()
    for name, data in cases().items():
        (HERE / name).write_bytes(data)
        print(f"{name}: {len(data):,} bytes")
    return 0


if __name__ == "__main__":
    sys.exit(main())
