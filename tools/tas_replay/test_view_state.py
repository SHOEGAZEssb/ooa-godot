import unittest
import json
import gzip
import tempfile
from pathlib import Path

from game_state import FIELDS, INTEGER_FIELDS, RNG_FIELDS
from view import CHANNELS, HEIGHT, LABEL_ROWS, STATE_COLORS, STATE_ROWS, WIDTH
from view import ffmpeg_args, state_strip, frame_size, copy_panel, slot_canvas, draw_text, STATE_TEXT
from view_slots import PANEL_WIDTH, PANEL_HEIGHT, draw_slot_panel, FIRST_LINE, SECOND_LINE
from slot_state import slot_table, FIELDS as SLOT_FIELDS
from native import native_object_slots
import copy
from view_state import FIELDS_BY_ROW, PictureUpdates, state_rows, window_source
from timeline import read_updates
from ui_state import EMPTY_TEXT


def state(**changes):
    return {"gameplay": {**dict.fromkeys(INTEGER_FIELDS, 0), "dialogue_open": False, "dialogue_position": None, **changes},
            "prologue_dialogue_open": None, "prologue_dialogue_position": None,
            "rng": {"h_rng1": 0x37, "h_rng2": 0x0d}}


class PictureUpdateTests(unittest.TestCase):
    def test_consumed_counts_pick_last_entry_and_repeat(self):
        pictures = [{"update_count": n} for n in (0, 1, 1, 3)]
        updates = list(map(lambda x: state(x_fixed=x), (0x1234, 0x2345, 0x3456)))
        track = PictureUpdates(pictures, [{"state": s} for s in updates], "clone")
        self.assertEqual([track.next(i) for i in range(4)],
                         [(0, None), (1, updates[0]), (1, updates[0]), (3, updates[2])])
        track.check_end()

    def test_rejects_bad_counts_or_missing_snapshots(self):
        with self.assertRaisesRegex(ValueError, "missing logical update 1"):
            PictureUpdates([{"update_count": 2}], [state()], "native").next(0)
        with self.assertRaisesRegex(ValueError, "missing gameplay snapshot"):
            PictureUpdates([{"update_count": 1}], [{}], "native").next(0)
        with self.assertRaisesRegex(ValueError, "more frames"):
            PictureUpdates([{"update_count": 0}], [], "native").check_end()
        with self.assertRaisesRegex(ValueError, "updates clock"):
            PictureUpdates([{}], [], "native").next(0)

    def test_window_preserves_global_counts_and_displayed_snapshots(self):
        with tempfile.TemporaryDirectory() as tmp:
            directory = Path(tmp)
            pictures = [{"frame": i, "held": 0, "pressed": 0, "update_count": count}
                        for i, count in enumerate([4, 4, 6])]
            (directory / "clone.jsonl").write_text("".join(json.dumps(row) + "\n" for row in pictures))
            rows = [{"update": i, "held": 0, "pressed": 0, "state": state(x_fixed=i)}
                    for i in range(6)]
            with gzip.open(directory / "clone-updates.jsonl.gz", "wt") as file:
                file.writelines(json.dumps(row) + "\n" for row in rows)
            normal = PictureUpdates(pictures, rows, "clone")
            fast = window_source(directory, "clone", "clone-updates.jsonl")
            self.assertEqual([normal.next(i) for i in range(3)], [fast.next(i) for i in range(3)])
            normal.check_end()
            fast.check_end()
            self.assertIsNone(next(fast.updates, None))  # release the gzip reader before rewriting on Windows
            rows[3]["update"] = 2
            with gzip.open(directory / "clone-updates.jsonl.gz", "wt") as file:
                file.writelines(json.dumps(row) + "\n" for row in rows)
            with self.assertRaisesRegex(ValueError, "expected logical update 3"):
                window_source(directory, "clone", "clone-updates.jsonl").next(0)
            # Strict full comparison still validates the omitted prefix.
            rows[3]["update"] = 3
            rows[0]["update"] = 7
            with gzip.open(directory / "clone-updates.jsonl.gz", "wt") as file:
                file.writelines(json.dumps(row) + "\n" for row in rows)
            self.assertEqual(window_source(directory, "clone", "clone-updates.jsonl").next(0), (4, rows[3]["state"]))
            with self.assertRaisesRegex(ValueError, "expected logical update 0"):
                next(read_updates(directory / "clone-updates.jsonl"))

    def test_fields_have_independent_comparison_and_exact_values(self):
        displayed = [key for row in FIELDS_BY_ROW for _, keys, _ in row for key in keys]
        self.assertCountEqual(displayed, (*FIELDS, *RNG_FIELDS, "hud_mode", "hud_updates_enabled", "hud_displayed_health", "hud_displayed_money", "hud_key_count", "text_content"))
        rows = list(state_rows(state(x_fixed=0x9a3e, dialogue_open=True, dialogue_position=2),
                               state(x_fixed=0x9a3f), True))
        self.assertEqual(rows[1][0], ("X8.8", "9A3E", "9A3F", "difference"))
        self.assertEqual(rows[1][1][-1], "match")
        self.assertEqual(rows[3][1], ("TEXT", "OPEN", "CLOSED", "difference"))
        unequal_clock = list(state_rows(state(), state(), False))
        self.assertTrue(all(cell[-1] == "unknown" for row in unequal_clock for cell in row))

    def test_prologue_dialogue_only_and_no_cross_owner_comparison(self):
        prologue = {"gameplay": None, "prologue_dialogue_open": True, "prologue_dialogue_position": 2}
        rows = list(state_rows(prologue, dict(prologue, prologue_dialogue_open=False, prologue_dialogue_position=None), True))
        self.assertEqual(rows[0][0], ("ROOM", "--", "--", "unknown"))
        self.assertEqual(rows[3][1], ("TEXT", "OPEN", "CLOSED", "difference"))
        self.assertEqual(list(state_rows(prologue, state(), True))[3][1][-1], "unknown")

    def test_box_placement_is_independent_and_closed_is_neutral(self):
        left = state(dialogue_open=True, dialogue_position=0)
        right = state(dialogue_open=True, dialogue_position=2)
        self.assertEqual(list(state_rows(left, right, True))[7][0],
                         ("BOX", "0 TOP", "2 BTM", "difference"))
        self.assertEqual(list(state_rows(left, left, True))[7][0][-1], "match")
        self.assertEqual(list(state_rows(state(), state(), True))[7][0],
                         ("BOX", "--", "--", "unknown"))
        prologue = {"gameplay": None, "prologue_dialogue_open": True, "prologue_dialogue_position": 0}
        self.assertEqual(list(state_rows(prologue, dict(prologue, prologue_dialogue_position=2), True))[7][0][-1],
                         "difference")

    def test_visible_text_glyph_digest_is_rendered(self):
        left = state(dialogue_open=True, dialogue_position=2)
        left["text_content"] = "80" + EMPTY_TEXT[2:]
        right = dict(left, text_content="40" + EMPTY_TEXT[2:])

        def glyph_cell(a, b):
            return next(cell for row in state_rows(a, b, True) for cell in row if cell[0] == "GLYPH")

        self.assertEqual(glyph_cell(left, left), ("GLYPH", "898B77", "898B77", "match"))
        self.assertEqual(glyph_cell(left, right), ("GLYPH", "898B77", "47D976", "difference"))
        self.assertEqual(glyph_cell(left, state()), ("GLYPH", "898B77", "--", "unknown"))
        strip = state_strip((1, left), (1, right))
        self.assertEqual(len(strip), WIDTH * 2 * CHANNELS * STATE_ROWS)

    def test_rng_is_visible_outside_gameplay_and_uses_independent_colors(self):
        a = {"gameplay": None, "rng": {"h_rng1": 0, "h_rng2": 0xff}}
        b = {"gameplay": None, "rng": {"h_rng1": 1, "h_rng2": 0xff}}
        self.assertEqual(list(state_rows(a, b, True))[-1],
                         [("RNG1", "00", "01", "difference"), ("RNG2", "FF", "FF", "match")])

    def test_strip_renders_palette_and_encoder_keeps_picture_dimensions(self):
        strip = state_strip((1000000, state(facing=3, x_fixed=0xffff)), (1000000, state()))
        self.assertEqual(len(strip), WIDTH * 2 * CHANNELS * STATE_ROWS)
        self.assertIn(STATE_COLORS["difference"], strip)
        self.assertIn(STATE_COLORS["match"], strip)
        neutral = state_strip((0, None), (0, None))
        self.assertIn(STATE_COLORS["unknown"], neutral[2 * 10 * WIDTH * 2 * CHANNELS:])
        self.assertIn(f"{2 * WIDTH}x{HEIGHT + LABEL_ROWS + STATE_ROWS}",
                      ffmpeg_args("ffmpeg", 3, "test.mp4", state=True, slot_tables=False))
        expanded_width, expanded_height = frame_size(True)
        self.assertEqual(expanded_width, 2 * WIDTH + 2 * PANEL_WIDTH)
        self.assertGreaterEqual(expanded_height, HEIGHT + LABEL_ROWS + STATE_ROWS)
        self.assertIn(f"{expanded_width}x{expanded_height}", ffmpeg_args("ffmpeg", 3, "test.mp4", state=True))
        self.assertIn(f"{2 * WIDTH}x{HEIGHT + LABEL_ROWS}",
                      ffmpeg_args("ffmpeg", 3, "test.mp4"))


    def test_every_physical_slot_and_live_field_is_displayed(self):
        slots = native_object_slots(bytes(0x8000))
        left = state()
        left["object_slots"] = slots
        right = copy.deepcopy(left)
        native = slots["interaction"][8]
        native["occupied"] = True
        native["fields"]["id"] = 0x4e
        rows = slot_table(left, right, True, 12)
        self.assertEqual([row["address"] for row in rows], list(range(0xd000, 0xe000, 0x40)))
        self.assertEqual(set(field for field, _, _ in (*FIRST_LINE, *SECOND_LINE)),
                         {"address", "pool", "occupied", *SLOT_FIELDS})
        missing = next(row for row in rows if row["address"] == 0xd840)
        self.assertEqual(missing["status"], "difference")
        self.assertEqual(missing["fields"]["occupied"], "difference")
        self.assertEqual(missing["fields"]["id"], "unknown")
        self.assertEqual(missing["native"]["id"], 0x4e)
        self.assertNotIn("id", missing["clone"])
        self.assertTrue(all(row["status"] == "unknown" for row in slot_table(left, right, False, 12)))
        panel = draw_slot_panel(rows, "native", draw_text, STATE_COLORS, STATE_TEXT)
        self.assertEqual(len(panel), PANEL_WIDTH * PANEL_HEIGHT * CHANNELS)
        self.assertIn(STATE_COLORS["difference"], panel)
        self.assertIn(STATE_COLORS["unknown"], panel)

    def test_center_pixels_are_copied_at_native_size_without_resampling(self):
        width, height = frame_size(True)
        center_width, center_height = frame_size(True, False)
        canvas = slot_canvas(width, height)
        center = bytes(i % 251 for i in range(center_width * center_height * CHANNELS))
        copy_panel(canvas, center, center_width, PANEL_WIDTH, width)
        for row in range(center_height):
            start = (row * width + PANEL_WIDTH) * CHANNELS
            self.assertEqual(canvas[start:start + center_width * CHANNELS],
                             center[row * center_width * CHANNELS:(row + 1) * center_width * CHANNELS])
        self.assertEqual(len(canvas), width * height * CHANNELS)
