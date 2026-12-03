"""Pixel coverage and deterministic PNG encoding for the sample decorations."""

from dataclasses import dataclass
from hashlib import sha256
from struct import pack
from zlib import adler32, crc32


SIZE = 64
GUTTER = 2


@dataclass(frozen=True)
class Sprite:
    name: str
    x: int
    y: int
    width: int
    height: int
    border: int = 0
    repeat: bool = False

    @property
    def slice(self) -> dict[str, int]:
        return {edge: self.border for edge in ("left", "top", "right", "bottom")}


BAND = Sprite("band-diagonal", 2, 2, 24, 12, repeat=True)
FRAME = Sprite("panel", 2, 18, 24, 24, border=4)
DOTS = Sprite("dots", 32, 2, 16, 16, repeat=True)
SPRITES = (BAND, FRAME, DOTS)


def digest(data: bytes) -> str:
    return sha256(data).hexdigest()


def coverage(sprite: Sprite, x: int, y: int) -> int:
    if sprite == BAND:
        stripe = (224, 224, 224, 224, 218, 174, 90, 20, 0, 0, 0, 80)
        return stripe[(x + y) % len(stripe)]
    if sprite == FRAME:
        horizontal = min(x, sprite.width - 1 - x)
        vertical = min(y, sprite.height - 1 - y)
        edge = min(horizontal, vertical)
        if edge >= sprite.border:
            return 0
        if horizontal + vertical == 0:
            return 0
        if horizontal + vertical == 1:
            return 90
        return (170, 245, 125, 44)[edge]
    if sprite == DOTS:
        # Pixel centers lie at odd doubled distances from the tile center.
        distance_squared = (2 * x - sprite.width + 1)**2 + (2 * y - sprite.height + 1)**2
        return {2: 196, 10: 82, 18: 26}.get(distance_squared, 0)
    raise ValueError(f"Unknown sprite {sprite.name}")


def gutter_coordinate(value: int, size: int, repeat: bool) -> int:
    return value % size if repeat else min(max(0, value), size - 1)


def alpha_atlas() -> bytes:
    """Return rows from bottom to top, in the native Sprite coordinate system."""
    alpha = bytearray(SIZE * SIZE)
    occupied = set()
    for sprite in SPRITES:
        for y in range(-GUTTER, sprite.height + GUTTER):
            for x in range(-GUTTER, sprite.width + GUTTER):
                atlas_x = sprite.x + x
                atlas_y = sprite.y + y
                if (not 0 <= atlas_x < SIZE or not 0 <= atlas_y < SIZE or
                        (atlas_x, atlas_y) in occupied):
                    raise ValueError(f"Overlapping or out-of-bounds gutter for {sprite.name}")
                occupied.add((atlas_x, atlas_y))
                source_x = gutter_coordinate(x, sprite.width, sprite.repeat)
                source_y = gutter_coordinate(y, sprite.height, sprite.repeat)
                alpha[atlas_y * SIZE + atlas_x] = coverage(sprite, source_x, source_y)
    return bytes(alpha)


def png_chunk(kind: bytes, payload: bytes) -> bytes:
    return pack(">I", len(payload)) + kind + payload + pack(">I", crc32(kind + payload))


def atlas_png() -> bytes:
    alpha = alpha_atlas()
    pixels = bytearray()
    for y in reversed(range(SIZE)):
        pixels.append(0)  # PNG filter None.
        for x in range(SIZE):
            pixels.extend((255, 255, 255, alpha[y * SIZE + x]))
    # The atlas fits in one stored DEFLATE block and has no encoder-dependent metadata.
    length = len(pixels)
    stored = b"\x78\x01\x01" + pack("<HH", length, length ^ 0xffff) + pixels + pack(">I", adler32(pixels))
    header = pack(">IIBBBBB", SIZE, SIZE, 8, 6, 0, 0, 0)
    return (b"\x89PNG\r\n\x1a\n" + png_chunk(b"IHDR", header) +
            png_chunk(b"IDAT", stored) + png_chunk(b"IEND", b""))
