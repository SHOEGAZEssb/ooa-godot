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
        self.assertIsNone(report["first_rgb5_divergence"])
        self.assertFalse((self.root / "report/rgb5-comparison.png").exists())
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

    def test_capcom_gate_checks_rgb5_and_keeps_raw_mismatch(self):
        lcd = {0: {"intro_stage": 1, "intro_state": 1, "lcdc": 128, "update_count": 1},
               1: {"intro_stage": 1, "intro_state": 2, "lcdc": 128, "update_count": 2},
               2: {"intro_stage": 2, "intro_state": 0, "lcdc": 128, "update_count": 3}}
        color = lambda v: bytes([v]) * FRAME_BYTES
        self.write("native", [color(247), self.white, self.white], lcd)
        self.write("clone", [color(246), self.white, self.black], lcd)
        for name, file in (("native", "updates.jsonl"), ("clone", "clone-updates.jsonl")):
            with (self.root / name / file).open("w") as trace:
                for i in range(3):
                    row = {"update": i, "held": 0, "pressed": 0}
                    if name == "native":
                        row.update(samples=i, phase="intro", intro_stage=i,
                                   intro_state=1, fade_mode=2, fade_offset=27, capcom_timer=204)
                    else:
                        row["state"] = {"frontend": "Capcom", "frontend_state": 1,
                                        "frontend_counter": 204, "white_fade_offset": 27}
                    trace.write(json.dumps(row) + "\n")
        report_path = self.root / "capcom"
        with contextlib.redirect_stdout(io.StringIO()):
            status = compare(self.root / "native", self.root / "clone", report_path,
                             "updates", verify_capcom=True)
        self.assertEqual(status, 0)
        report = json.loads((report_path / "report.json").read_text())
        self.assertEqual(report["first_divergence"]["frame"], 0)
        self.assertIsNone(report["capcom_display"]["first_rgb5_difference"])
        rgb5 = report["first_rgb5_divergence"]
        self.assertEqual(rgb5["frame"], 2)
        self.assertEqual(rgb5["different_pixels"], FRAME_BYTES // 3)
        self.assertEqual(rgb5["pixel_bounds"], [0, 0, 159, 143])
        self.assertTrue((report_path / "rgb5-comparison.png").is_file())

    def test_reports_first_render_mismatch_after_an_intro_return_separately(self):
        self.write("native", [self.white] * 4, {
            0: {"intro_in_flight": True, "last_intro_return_sample": None},
            1: {"intro_in_flight": False, "last_intro_return_sample": 200, "lcdc": 0},
            2: {"intro_in_flight": False, "last_intro_return_sample": 200},
            3: {"intro_in_flight": False, "last_intro_return_sample": 200},
        })
        self.write("clone", [self.black, self.black, self.white, self.black])
        status, report = self.read_report()
        self.assertEqual(status, 1)
        self.assertEqual(report["first_rgb5_divergence"]["frame"], 0)
        self.assertEqual(report["first_rgb5_divergence_after_intro_return"]["frame"], 3)
        self.assertTrue((self.root / "report/post-return-rgb5-comparison.png").is_file())

    def test_length_mismatch(self):
        self.write("native", [self.black, self.black])
        self.write("clone", [self.black])
        status, report = self.read_report()
        self.assertEqual(status, 1)
        self.assertEqual(report["first_divergence"]["kind"], "length")


if __name__ == "__main__":
    unittest.main()
