import io
import json
import os
from pathlib import Path
import tempfile
import unittest
import zipfile
from unittest.mock import Mock

from timeline import Timeline, NativeCapturePlan, write_capture_plan
from native import UpdateTrace, capture, load_game_boy_player_boot_rom, read_movie, INTRO_STAGE, INTRO_STATE, LCDC, KEYS_HELD, KEYS_PRESSED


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

    def bg_palette_rgb(self):
        return [0xFFFFFF] * 32

    def bg_palette_source(self, offset):
        return [0x7FFF] * 32


class FakeClockCore(FakeCore):
    def step(self, limit):
        self.data, masks, self.marker, elapsed, blit = next(self.frames)
        self.poll_masks.update(masks)
        return elapsed, blit


def frame(stage, state, held=0, raw_pressed=0, lcdc=0x80):
    return {INTRO_STAGE: stage, INTRO_STATE: state, LCDC: lcdc, KEYS_HELD: held, KEYS_PRESSED: raw_pressed}


class NativeReplayTests(unittest.TestCase):
    def test_selects_gambatte_game_boy_player_boot_rom(self):
        boot = Path("AGB compatibility boot.bin")
        load_bios = Mock(return_value=0)
        load_game_boy_player_boot_rom(load_bios, 1, boot)
        load_bios.assert_called_once_with(1, os.fsencode(boot), 2304, 0x4D680E67)

    def test_boot_rom_mismatch_is_not_silently_replayed(self):
        with self.assertRaisesRegex(ValueError, "ordinary CGB boot ROM will not sync"):
            load_game_boy_player_boot_rom(Mock(return_value=-3), 1, Path("cgb.bin"))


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

    def test_update_trace_counts_only_markers_before_each_lcd_paint(self):
        core = FakeClockCore([
            (frame(0, 0), [], 1, 10, -1),   # first intro update
            (frame(1, 1), [], None, 70, 70),  # first allowed paint
            (frame(1, 1, lcdc=0), [], None, 40, 40),  # LCD-off blit without update
            (frame(1, 1, 8, 8), [8], 1, 11, -1),
            (frame(1, 1, 8, 0), [], 2, 20, 20),  # paint before later marker at same sample
            (frame(1, 1), [], None, 40, 40),
        ])
        pixels, trace, inputs, update_log = io.BytesIO(), io.StringIO(), io.StringIO(), io.StringIO()
        live = io.StringIO()
        updates = UpdateTrace(update_log, {1: "intro", 2: "file_select"}, capture_plan=NativeCapturePlan(live))
        data = capture(core, [(1000, 0)], 4, pixels, trace, inputs, updates=updates)
        self.assertEqual(3, data["last_painted_update_count"])
        rows = [json.loads(row) for row in trace.getvalue().splitlines()]
        self.assertEqual([1, 1, 2, 3], [r["update_count"] for r in rows])
        events = [json.loads(row) for row in update_log.getvalue().splitlines()]
        self.assertEqual([10, 131, 151], [e["samples"] for e in events])
        self.assertEqual("file_select", events[-1]["phase"])
        self.assertEqual(8, events[1]["pressed"])
        self.assertEqual([0xFFFFFF] * 32, rows[0]["bg_palette_rgb"])
        offline = io.StringIO()
        write_capture_plan(map(json.loads, trace.getvalue().splitlines()),
                           Timeline(map(json.loads, update_log.getvalue().splitlines())), offline)
        self.assertEqual(offline.getvalue(), live.getvalue())

    def test_intro_return_does_not_consume_a_second_input(self):
        core = FakeClockCore([
            (frame(0, 0), [], 1, 10, -1),
            (frame(1, 1), [], None, 70, 70),
            (frame(1, 1, lcdc=0), [], 3, 40, 40),
            (frame(1, 1), [], None, 40, 40),
            (frame(1, 1), [], 1, 10, -1),
            (frame(3, 3), [], 2, 20, -1),  # file select stops the old thread
            (frame(3, 3), [], None, 40, 40),
        ])
        pixels, trace, inputs, update_log = io.BytesIO(), io.StringIO(), io.StringIO(), io.StringIO()
        live = io.StringIO()
        updates = UpdateTrace(update_log, {1: "intro", 2: "file_select"}, {3: "intro"}, capture_plan=NativeCapturePlan(live))
        capture(core, [(1000, 0)], 4, pixels, trace, inputs, updates=updates)
        rows = [json.loads(row) for row in trace.getvalue().splitlines()]
        self.assertEqual([1, 1, 1, 3], [r["update_count"] for r in rows])
        self.assertEqual([True, True, False, False], [r["intro_in_flight"] for r in rows])
        self.assertEqual([None, None, 120, 120], [r["last_intro_return_sample"] for r in rows])
        self.assertEqual(3, len(update_log.getvalue().splitlines()))
        offline = io.StringIO()
        write_capture_plan(map(json.loads, trace.getvalue().splitlines()),
                           Timeline(map(json.loads, update_log.getvalue().splitlines())), offline)
        self.assertEqual(offline.getvalue(), live.getvalue())

    def test_file_select_return_does_not_consume_a_second_input(self):
        core = FakeClockCore([
            (frame(0, 0), [], 1, 10, -1),
            (frame(1, 1), [], None, 70, 70),
            (frame(3, 3), [], 2, 10, -1),
            (frame(3, 3, lcdc=0), [], 4, 30, 30),
            (frame(3, 3), [], None, 40, 40),
        ])
        pixels, trace, inputs, update_log = io.BytesIO(), io.StringIO(), io.StringIO(), io.StringIO()
        updates = UpdateTrace(update_log, {1: "intro", 2: "file_select"}, {3: "intro", 4: "file_select"})
        capture(core, [(1000, 0)], 3, pixels, trace, inputs, updates=updates)
        rows = [json.loads(row) for row in trace.getvalue().splitlines()]
        self.assertEqual([1, 2, 2], [r["update_count"] for r in rows])
        self.assertEqual([False, True, False], [r["file_select_in_flight"] for r in rows])
        self.assertEqual([None, None, 120], [r["last_file_select_return_sample"] for r in rows])
        self.assertEqual(2, len(update_log.getvalue().splitlines()))

    def test_update_cutoff_derives_all_paints_before_excluded_entry(self):
        core = FakeClockCore([
            (frame(0, 0), [], 1, 10, -1),
            (frame(1, 1), [], None, 70, 70),
            (frame(1, 1), [], 3, 40, 40),  # return marker, not another update
            (frame(1, 1), [], 1, 10, -1),
            (frame(1, 1), [], None, 40, 40),
            (frame(1, 1), [], 3, 40, 40),
            (frame(1, 1), [], 2, 40, 40),  # paint before excluded entry
        ])
        trace, inputs, update_log = io.StringIO(), io.StringIO(), io.StringIO()
        live = io.StringIO()
        updates = UpdateTrace(update_log, {1: "intro", 2: "file_select"}, {3: "intro"}, capture_plan=NativeCapturePlan(live))
        data = capture(core, [(1000, 0)], 0, None, trace, inputs, updates=updates, update_limit=2)
        self.assertEqual((5, 2, 2, False), (data["frames"], data["updates"], data["last_painted_update_count"], data["whole_log"]))
        self.assertEqual(2, len(update_log.getvalue().splitlines()))
        self.assertEqual([1, 1, 2, 2, 2], [json.loads(row)["update_count"] for row in trace.getvalue().splitlines()])
        offline = io.StringIO()
        write_capture_plan(map(json.loads, trace.getvalue().splitlines()),
                           Timeline(map(json.loads, update_log.getvalue().splitlines())), offline)
        self.assertEqual(offline.getvalue(), live.getvalue())

    def test_update_cutoff_between_paints_keeps_unpainted_tail(self):
        core = FakeClockCore([
            (frame(0, 0), [], 1, 10, -1),
            (frame(1, 1), [], None, 70, 70),
            (frame(1, 1, 8, 8), [], 1, 10, -1),
            (frame(3, 3), [], 2, 10, -1),
        ])
        trace, inputs, update_log = io.StringIO(), io.StringIO(), io.StringIO()
        live = io.StringIO()
        updates = UpdateTrace(update_log, {1: "intro", 2: "file_select"}, capture_plan=NativeCapturePlan(live))
        data = capture(core, [(1000, 0)], 0, None, trace, inputs, updates=updates, update_limit=2)
        self.assertEqual((1, 2, 1), (data["frames"], data["updates"], data["last_painted_update_count"]))
        plan = io.StringIO()
        write_capture_plan(map(json.loads, trace.getvalue().splitlines()),
                           Timeline(map(json.loads, update_log.getvalue().splitlines())), plan)
        self.assertEqual("0\t0\t1\t1\n8\t8\t1\t0\n", plan.getvalue())
        self.assertEqual(plan.getvalue(), live.getvalue())

    def test_update_cutoff_rejects_movie_ending_early(self):
        core = FakeClockCore([(frame(0, 0), [], 1, 10, -1), (frame(1, 1), [], None, 70, 70)])
        updates = UpdateTrace(io.StringIO(), {1: "intro"})
        with self.assertRaisesRegex(RuntimeError, "1 of 2 requested updates"):
            capture(core, [(80, 0)], 0, None, io.StringIO(), io.StringIO(), updates=updates, update_limit=2)

    def test_rejects_nonzero_preroll(self):
        core = FakeCore([(frame(0, 0, 8, 8), [8]), (frame(1, 1), [])])
        with self.assertRaisesRegex(RuntimeError, "nonzero input"):
            capture(core, [(1000, 8)], 1, io.BytesIO(), io.StringIO(), io.StringIO())


if __name__ == "__main__":
    unittest.main()
