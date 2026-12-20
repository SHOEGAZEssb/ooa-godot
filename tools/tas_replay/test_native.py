import io
import json
from pathlib import Path
import tempfile
import unittest
import zipfile

from native import capture, read_movie, INTRO_STAGE, INTRO_STATE, LCDC, KEYS_HELD, KEYS_PRESSED


class FakeCore:
    def __init__(self, frames):
        self.frames = iter(frames)
        self.poll_masks = set()

    def step(self, limit):
        self.data, masks = next(self.frames)
        self.poll_masks.update(masks)
        return min(limit, 40), min(limit, 40)

    def read(self, address):
        return self.data.get(address, 0)

    def rgb(self):
        return b"rgb"


def frame(stage, state, held=0, raw_pressed=0, lcdc=0x80):
    return {INTRO_STAGE: stage, INTRO_STATE: state, LCDC: lcdc, KEYS_HELD: held, KEYS_PRESSED: raw_pressed}


class NativeReplayTests(unittest.TestCase):
    def test_extracts_only_the_input_log(self):
        with tempfile.TemporaryDirectory() as root:
            movie = Path(root) / "movie.zip"
            with zipfile.ZipFile(movie, "w") as archive:
                archive.writestr("GBI/gbisr.cli", "--movie=movie.txt")
                archive.writestr("GBI/movie.txt", "0000069E 0000\r\n00007A11 0008\r\n")
            events, digest = read_movie(movie)
            self.assertEqual([(0x69E * 512 - 124, 0), (0x7A11 * 512 - 124, 8)], events)
            self.assertEqual(64, len(digest))

    def test_rejects_repeated_time_and_non_gameboy_controls(self):
        with tempfile.TemporaryDirectory() as root:
            movie = Path(root) / "movie.txt"
            for bad in ("0000069E 0000\n0000069E 0001\n", "0000069E 0100\n"):
                with self.subTest(bad=bad):
                    movie.write_text(bad)
                    with self.assertRaises(ValueError):
                        read_movie(movie)

    def test_anchors_and_retains_lcd_off_frames_without_stale_edges(self):
        core = FakeCore([
            (frame(0, 0), []),
            (frame(1, 1, 8, 8), [8]),
            (frame(1, 1, 16, 8, lcdc=0), []),
            (frame(1, 1, 4, 4), [0, 4]),
        ])
        pixels, trace, inputs = io.BytesIO(), io.StringIO(), io.StringIO()
        data = capture(core, [(1000, 8)], 3, pixels, trace, inputs)
        self.assertEqual("8\t8\n8\t0\n4\t4\n", inputs.getvalue())
        self.assertEqual(b"rgbrgbrgb", pixels.getvalue())
        rows = [json.loads(row) for row in trace.getvalue().splitlines()]
        self.assertEqual(1, data["native_anchor_frame"])
        self.assertEqual((8, 0), (rows[1]["raw_pressed"], rows[1]["pressed"]))
        self.assertEqual((16, 8), (rows[1]["raw_held"], rows[1]["held"]))
        self.assertFalse(rows[1]["input_sampled"])
        self.assertEqual(40, rows[1]["sample_delta"])
        self.assertTrue(rows[2]["input_projection_loss"])
        self.assertEqual(1, data["lcd_off_frames"])

    def test_full_log_stops_at_last_event_without_an_inserted_tail(self):
        core = FakeCore([(frame(1, 1), [0]), (frame(1, 1, 8, 8), [8])])
        pixels, trace, inputs = io.BytesIO(), io.StringIO(), io.StringIO()
        data = capture(core, [(40, 8), (80, 0)], 0, pixels, trace, inputs)
        self.assertEqual(2, data["frames"])
        self.assertTrue(data["whole_log"])
        self.assertEqual("0\t0\n8\t8\n", inputs.getvalue())

    def test_rejects_nonzero_preroll(self):
        core = FakeCore([(frame(0, 0, 8, 8), [8]), (frame(1, 1), [])])
        with self.assertRaisesRegex(RuntimeError, "nonzero input"):
            capture(core, [(1000, 8)], 1, io.BytesIO(), io.StringIO(), io.StringIO())


if __name__ == "__main__":
    unittest.main()
