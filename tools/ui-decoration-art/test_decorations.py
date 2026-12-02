from struct import unpack
import unittest
from zlib import crc32, decompress

from geometry import BAND, DOTS, FRAME, GUTTER, SIZE, alpha_atlas, atlas_png, digest


class DecorationTests(unittest.TestCase):
    def setUp(self):
        self.atlas = alpha_atlas()

    def sample(self, sprite, x, y):
        return self.atlas[(sprite.y + y) * SIZE + sprite.x + x]

    def test_band_repeats_on_both_axes_with_wrap_gutters(self):
        for y in range(BAND.height):
            for x in range(BAND.width - 12):
                self.assertEqual(self.sample(BAND, x, y), self.sample(BAND, x + 12, y))
        for y in range(-GUTTER, BAND.height + GUTTER):
            for x in range(-GUTTER, BAND.width + GUTTER):
                self.assertEqual(self.sample(BAND, x % 12, y % 12), self.sample(BAND, x, y))
        self.assertEqual(224, self.sample(BAND, 0, 0))
        self.assertEqual(0, self.sample(BAND, 8, 0))
        self.assertEqual(self.sample(BAND, 1, 7), self.sample(BAND, 8, 0))

    def test_frame_has_a_four_pixel_rail_and_a_clear_center(self):
        for y in range(4, FRAME.height - 4):
            for x in range(4, FRAME.width - 4):
                self.assertEqual(0, self.sample(FRAME, x, y))
        for x in range(4, FRAME.width - 4):
            for edge in (0, 1, 2, 3):
                self.assertGreater(self.sample(FRAME, x, edge), 0)
                self.assertEqual(self.sample(FRAME, x, edge), self.sample(FRAME, x, FRAME.height - edge - 1))
                self.assertEqual(self.sample(FRAME, x, edge), self.sample(FRAME, edge, x))
        self.assertEqual(0, self.sample(FRAME, 0, 0))

    def test_dot_is_sparse_faint_and_clear_at_tile_edges(self):
        coverage = [self.sample(DOTS, x, y) for y in range(DOTS.height) for x in range(DOTS.width)]
        self.assertEqual(16, sum(value > 0 for value in coverage))
        self.assertEqual(196, max(coverage))
        for y in range(DOTS.height):
            self.assertEqual(0, self.sample(DOTS, 0, y))
            self.assertEqual(0, self.sample(DOTS, DOTS.width - 1, y))
        for x in range(DOTS.width):
            self.assertEqual(0, self.sample(DOTS, x, 0))
            self.assertEqual(0, self.sample(DOTS, x, DOTS.height - 1))

    def test_atlas_png_is_stable_and_matches_reference_coordinates(self):
        png = atlas_png()
        self.assertEqual("da3eeef9fddc9f5b084111b1cb35d2de43a2707d4ddedae70cb5f8e8a3281db2", digest(png))
        self.assertEqual(png, atlas_png())
        self.assertEqual(b"\x89PNG\r\n\x1a\n", png[:8])
        chunks = {}
        offset = 8
        while offset < len(png):
            length, kind = unpack(">I4s", png[offset:offset + 8])
            payload = png[offset + 8:offset + 8 + length]
            (actual_crc,) = unpack(">I", png[offset + 8 + length:offset + 12 + length])
            self.assertEqual(crc32(kind + payload), actual_crc)
            chunks[kind] = payload
            offset += 12 + length
        self.assertEqual([b"IHDR", b"IDAT", b"IEND"], list(chunks))
        self.assertEqual((64, 64, 8, 6, 0, 0, 0), unpack(">IIBBBBB", chunks[b"IHDR"]))
        pixels = decompress(chunks[b"IDAT"])
        row_size = 1 + SIZE * 4
        self.assertEqual(SIZE * row_size, len(pixels))
        for y in range(SIZE):
            row = pixels[y * row_size:(y + 1) * row_size]
            self.assertEqual(0, row[0])
            for x in range(SIZE):
                offset = 1 + x * 4
                self.assertEqual(b"\xff\xff\xff", row[offset:offset + 3])
                self.assertEqual(self.atlas[(SIZE - y - 1) * SIZE + x], row[offset + 3])


if __name__ == "__main__":
    unittest.main()
