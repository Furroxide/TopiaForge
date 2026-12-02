import struct
import unittest

from bake import LICENSE, source_inputs
from cues import CUES, HORN, MAX_CLIP_BYTES, decoded_clip_bytes, digest, synthesize, verify_wave


EXPECTED = {
    "horn": (27_600, "a9804f9a08560e93cf904025ff95afe99e6200aed0e054ee7f37e91654150e45"),
    "switch-click": (4_080, "a48ebc748524a3a0bb6f3e147ed4aceb6bd279b82cb0a2ed71ee8bb7c024508f"),
    "alert-chime": (26_880, "f70833d73245fa41cad24e615b17a8c9ad8c7b91bcfdff2c446be5c331afadb1"),
}


class CuesTests(unittest.TestCase):
    def test_waveform_fixtures(self):
        for cue in CUES:
            with self.subTest(cue=cue.name):
                count, sha256 = EXPECTED[cue.name]
                data = synthesize(cue)
                self.assertEqual({"sampleCount": count, "channels": 1, "sampleRate": 48_000,
                                  "decodedBytes": count * 4}, verify_wave(cue, data))
                self.assertEqual(sha256, digest(data))
                self.assertEqual(data, synthesize(cue))

    def test_notice_binds_every_source_observation(self):
        notice, configuration, waves = source_inputs()
        self.assertEqual("7da4a58af5766cc1397ce60948e4a28c2d4df379f35a8211efac411c3b1350b1", digest(notice))
        observations = [sound for bundle in configuration["bundles"] for sound in bundle["sounds"]]
        self.assertEqual(set(EXPECTED), {sound["assetName"] for sound in observations})
        for sound in observations:
            self.assertEqual(LICENSE, sound["license"])
            self.assertEqual(digest(notice), sound["licenseSha256"])
            self.assertEqual(digest(waves[sound["assetName"]]), sound["sourceSha256"])

    def test_pcm_verification_rejects_corruption(self):
        data = synthesize(HORN)
        with self.assertRaisesRegex(ValueError, "RIFF size"):
            verify_wave(HORN, data[:-2])
        rate_changed = bytearray(data)
        struct.pack_into("<I", rate_changed, 24, 44_100)
        with self.assertRaisesRegex(ValueError, "format or duration"):
            verify_wave(HORN, rate_changed)
        bad_endpoint = bytearray(data)
        struct.pack_into("<h", bad_endpoint, len(data) - 2, 20_000)
        with self.assertRaisesRegex(ValueError, "headroom or abrupt endpoint"):
            verify_wave(HORN, bad_endpoint)

    def test_decoded_format_and_budget_bounds(self):
        self.assertEqual(8 * 48_000 * 4, decoded_clip_bytes(384_000, 1, 48_000))
        self.assertEqual(8 * 22_050 * 2 * 4, decoded_clip_bytes(176_400, 2, 22_050))
        self.assertEqual(MAX_CLIP_BYTES, decoded_clip_bytes(196_608, 2, 48_000))
        for count, channels, rate in ((0, 1, 48_000), (384_001, 1, 48_000), (1, 3, 48_000),
                                      (1, 1, 22_049), (1, 1, 48_001), (196_609, 2, 48_000)):
            with self.subTest(count=count, channels=channels, rate=rate), self.assertRaises(ValueError):
                decoded_clip_bytes(count, channels, rate)


if __name__ == "__main__":
    unittest.main()
