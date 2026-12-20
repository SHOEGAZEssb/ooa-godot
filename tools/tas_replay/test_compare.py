import contextlib
import gzip
import io
import json
from pathlib import Path
import tempfile
import unittest

from compare import FRAME_BYTES, compare


class CompareTest(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.black = bytes(FRAME_BYTES)
        self.white = bytes([255]) * FRAME_BYTES

    def write(self, name, frames, overrides=None):
        directory = self.root / name
        directory.mkdir()
        overrides = overrides or {}
        with gzip.open(directory / f"{name}.rgb.gz", "wb") as pixels, \
             (directory / f"{name}.jsonl").open("w") as trace:
            for i, image in enumerate(frames):
                pixels.write(image)
                row = {"frame": i, "held": 0, "pressed": 0, "samples": i * 35112}
                row.update(overrides.get(i, {}))
                trace.write(json.dumps(row) + "\n")

    def read_report(self):
        with contextlib.redirect_stdout(io.StringIO()):
            status = compare(self.root / "native", self.root / "clone", self.root / "report")
        return status, json.loads((self.root / "report/report.json").read_text())

    def test_equal(self):
        self.write("native", [self.black, self.white])
        self.write("clone", [self.black, self.white])
        status, report = self.read_report()
        self.assertEqual(status, 0)
        self.assertIsNone(report["first_divergence"])
        self.assertEqual(report["exact_pixel_frames"], 2)

    def test_pixel_difference_and_later_lcd_gap(self):
        pixels = bytearray(self.black)
        pixels[3:6] = bytes([5, 6, 7])
        self.write("native", [self.black, self.black, self.black],
                   {2: {"input_sampled": False, "lcdc": 0, "samples": 100000}})
        self.write("clone", [self.black, pixels, self.black], {2: {"advanced": False}})
        status, report = self.read_report()
        self.assertEqual(status, 1)
        self.assertEqual(report["first_divergence"]["frame"], 1)
        self.assertEqual(report["first_divergence"]["pixel_bounds"], [1, 0, 1, 0])
        self.assertEqual(report["first_unpolled_lcd_off_frame"]["frame"], 2)
        self.assertEqual(report["first_lcd_gap"]["frame"], 2)
        self.assertEqual(report["clone_held_frames"], 1)
        self.assertTrue((self.root / "report/comparison.png").exists())

    def test_unrepresentable_input_is_not_a_pass(self):
        self.write("native", [self.black], {0: {"input_projection_loss": True}})
        self.write("clone", [self.black])
        status, report = self.read_report()
        self.assertEqual(status, 2)
        self.assertEqual(report["first_input_projection_loss"]["frame"], 0)

    def test_length_mismatch(self):
        self.write("native", [self.black, self.black])
        self.write("clone", [self.black])
        status, report = self.read_report()
        self.assertEqual(status, 1)
        self.assertEqual(report["first_divergence"]["kind"], "length")


if __name__ == "__main__":
    unittest.main()
