import contextlib
import gzip
import io
import json
from pathlib import Path
import tempfile
import unittest

from compare import FRAME_BYTES, compare
from game_state import INTEGER_FIELDS
from ui_state import HUD_ABSENT, EMPTY_TEXT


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

    def write_gameplay(self, native, clone, *, same_pixels=False, prologue=None, positions=(0, 0), rng=(0x37, 0x0d), clone_rng=None):
        layout = {0: {"update_count": 1}}
        self.write("native", [self.black], layout)
        self.write("clone", [self.black if same_pixels else self.white], layout)
        for side, filename, snapshot in (("native", "updates.jsonl", native),
                                          ("clone", "clone-updates.jsonl", clone)):
            pair = rng if side == "native" or clone_rng is None else clone_rng
            rng_state = dict(h_rng1=pair[0], h_rng2=pair[1])
            row = dict(update=0, held=0, pressed=0)
            if side == "native":
                row.update(phase="gameplay", samples=0, gameplay=snapshot, prologue_dialogue_open=None, prologue_dialogue_position=None, rng=rng_state, hud=HUD_ABSENT, text_content=EMPTY_TEXT if snapshot and snapshot["dialogue_open"] else None)
            else:
                row.update(state={"gameplay": snapshot, "prologue_dialogue_open": None, "prologue_dialogue_position": None, "rng": rng_state, "hud": HUD_ABSENT, "text_content": EMPTY_TEXT if snapshot and snapshot["dialogue_open"] else None})
            previous = []
            if prologue is not None:
                row["update"] = 1
                if side == "native": row["samples"] = 1
                initial = dict(update=0, held=0, pressed=1)
                if side == "native":
                    initial.update(phase="gameplay", samples=0, gameplay=None, prologue_dialogue_open=prologue[0],
                                   prologue_dialogue_position=positions[0] if prologue[0] else None, rng=rng_state, hud=HUD_ABSENT, text_content=EMPTY_TEXT if prologue[0] else None)
                else:
                    initial.update(state={"gameplay": None, "prologue_dialogue_open": prologue[1],
                                          "prologue_dialogue_position": positions[1] if prologue[1] else None, "rng": rng_state, "hud": HUD_ABSENT, "text_content": EMPTY_TEXT if prologue[1] else None})
                previous.append(initial)
            (self.root / side / filename).write_text("".join(json.dumps(record) + "\n" for record in [*previous, row]))

    def report_gameplay(self):
        with contextlib.redirect_stdout(io.StringIO()):
            status = compare(self.root / "native", self.root / "clone", self.root / "report",
                             "updates", gate="state", verify_slots=False)
        return status, json.loads((self.root / "report/report.json").read_text())

    def test_pixel_mismatch_does_not_fail_equal_gameplay(self):
        snapshot = dict.fromkeys(INTEGER_FIELDS, 0) | {"dialogue_open": False, "dialogue_position": None}
        self.write_gameplay(snapshot, snapshot)
        status, report = self.report_gameplay()
        self.assertEqual(status, 0)
        self.assertIsNotNone(report["first_rgb5_divergence"])
        self.assertEqual(report["logic"]["gameplay_updates_compared"], 1)

    def test_rng_divergence_fails_even_with_identical_gameplay_and_pixels(self):
        snapshot = dict.fromkeys(INTEGER_FIELDS, 0) | {"dialogue_open": False, "dialogue_position": None}
        self.write_gameplay(snapshot, snapshot, same_pixels=True, rng=(0x37, 0x0d), clone_rng=(0x37, 0x0e),
                            prologue=(None, None))
        status, report = self.report_gameplay()
        self.assertEqual(status, 1)
        logic = report["logic"]
        self.assertIsNone(logic["first_gameplay_difference"])
        self.assertIsNone(logic["first_prologue_difference"])
        self.assertEqual(logic["rng_updates_compared"], 2)
        self.assertEqual(logic["rng_mismatch_updates"], 2)
        self.assertEqual(logic["first_rng_difference"],
                         {"update": 0, "samples": 0, "fields": {"h_rng2": {"native": 0x0d, "clone": 0x0e}}})

    def test_transient_rng_between_pictures_is_not_hidden(self):
        from view_state import state_sources, state_rows

        pictures = {0: {"update_count": 1}, 1: {"update_count": 3}}
        self.write("native", [self.black, self.black], pictures)
        self.write("clone", [self.black, self.black], pictures)
        gameplay = dict.fromkeys(INTEGER_FIELDS, 0) | {"dialogue_open": False, "dialogue_position": None}
        for side, name in (("native", "updates.jsonl"), ("clone", "clone-updates.jsonl")):
            rows = []
            for index in range(3):
                rng = {"h_rng1": 0x37, "h_rng2": 0x0d}
                if side == "clone" and index == 1:
                    rng = {"h_rng1": 0x38, "h_rng2": 0x0e}
                state = {"gameplay": gameplay, "prologue_dialogue_open": None,
                         "prologue_dialogue_position": None, "rng": rng, "hud": HUD_ABSENT, "text_content": None}
                row = dict(update=index, held=0, pressed=0)
                rows.append(row | (dict(phase="gameplay", samples=index, **state) if side == "native" else {"state": state}))
            (self.root / side / name).write_text("".join(json.dumps(row) + "\n" for row in rows))
        status, report = self.report_gameplay()
        self.assertEqual(status, 1)
        self.assertEqual(report["logic"]["first_rng_difference"],
                         {"update": 1, "samples": 1, "fields": {
                             "h_rng1": {"native": 0x37, "clone": 0x38},
                             "h_rng2": {"native": 0x0d, "clone": 0x0e}}})
        self.assertEqual(report["logic"]["rng_mismatch_updates"], 1)
        sources = state_sources(self.root / "native", self.root / "clone")
        for frame in range(2):
            left, right = (source.next(frame)[1] for source in sources)
            self.assertTrue(all(cell[-1] == "match" for cell in list(state_rows(left, right, True))[-1]))

    def test_hud_and_text_content_are_independent_strict_gates(self):
        snapshot = dict.fromkeys(INTEGER_FIELDS, 0) | {"dialogue_open": False, "dialogue_position": None}
        self.write_gameplay(snapshot, snapshot, same_pixels=True)
        path = self.root / "clone/clone-updates.jsonl"
        row = json.loads(path.read_text())
        row["state"]["hud"] = dict(mode="visible", updates_enabled=True, displayed_health=12,
            displayed_money=42, money_selector=None, key_count=None, item_a=0, item_b=0, item_a_tiles="0000", item_b_tiles="0000", layout="normal")
        row["state"]["text_content"] = EMPTY_TEXT[:2] + "80" + EMPTY_TEXT[4:]
        path.write_text(json.dumps(row) + "\n")
        status, report = self.report_gameplay()
        self.assertEqual(status, 1)
        self.assertIsNotNone(report["logic"]["first_hud_difference"])
        self.assertIsNotNone(report["logic"]["first_text_content_difference"])
        self.assertIsNone(report["logic"]["first_gameplay_difference"])

    def test_textbox_placement_fails_even_with_identical_pixels(self):
        snapshot = dict.fromkeys(INTEGER_FIELDS, 0) | {"dialogue_open": True, "dialogue_position": 0}
        self.write_gameplay(snapshot, snapshot | {"dialogue_position": 2}, same_pixels=True)
        status, report = self.report_gameplay()
        self.assertEqual(status, 1)
        self.assertEqual(report["logic"]["first_gameplay_difference"]["fields"],
                         {"dialogue_position": {"native": 0, "clone": 2}})

    def test_prologue_textbox_placement_fails_even_with_identical_pixels(self):
        snapshot = dict.fromkeys(INTEGER_FIELDS, 0) | {"dialogue_open": False, "dialogue_position": None}
        self.write_gameplay(snapshot, snapshot, same_pixels=True, prologue=(True, True), positions=(0, 2))
        status, report = self.report_gameplay()
        self.assertEqual(status, 1)
        self.assertEqual(report["logic"]["first_prologue_difference"]["dialogue_position"],
                         {"native": 0, "clone": 2})

    def test_subpixel_difference_fails_identical_visuals(self):
        snapshot = dict.fromkeys(INTEGER_FIELDS, 0) | {"dialogue_open": False, "dialogue_position": None}
        self.write_gameplay(snapshot, snapshot | {"x_fixed": 1}, same_pixels=True)
        status, report = self.report_gameplay()
        self.assertEqual(status, 1)
        self.assertIsNone(report["first_divergence"])
        self.assertEqual(report["logic"]["first_gameplay_difference"]["fields"],
                         {"x_fixed": {"native": 0, "clone": 1}})

    def test_link_walk_pose_fails_even_with_same_position_and_pixels(self):
        snapshot = dict.fromkeys(INTEGER_FIELDS, 0) | {
            "dialogue_open": False, "dialogue_position": None, "link_anim_mode": 0x10,
            "link_anim_graphic": 0x58, "link_anim_counter": 4,
        }
        self.write_gameplay(snapshot, snapshot | {"link_anim_graphic": 0x54}, same_pixels=True)
        status, report = self.report_gameplay()
        self.assertEqual(status, 1)
        self.assertIsNone(report["first_divergence"])
        self.assertEqual(report["logic"]["first_gameplay_difference"]["fields"],
                         {"link_anim_graphic": {"native": 0x58, "clone": 0x54}})

    def test_prologue_dialogue_mismatch_fails_even_when_ordinary_gameplay_matches(self):
        snapshot = dict.fromkeys(INTEGER_FIELDS, 0) | {"dialogue_open": False, "dialogue_position": None}
        self.write_gameplay(snapshot, snapshot, same_pixels=True, prologue=(True, False))
        status, report = self.report_gameplay()
        logic = report["logic"]
        self.assertEqual(status, 1)
        self.assertEqual(logic["prologue_updates_compared"], 1)
        self.assertIsNone(logic["first_gameplay_difference"])
        self.assertEqual(logic["first_prologue_difference"]["dialogue_open"],
                         {"native": True, "clone": False})

    def test_gameplay_activation_mismatch_fails_in_either_direction(self):
        snapshot = dict.fromkeys(INTEGER_FIELDS, 0) | {"dialogue_open": False, "dialogue_position": None}
        original_root = self.root
        for native_active in (False, True):
            with self.subTest(native_active=native_active):
                self.root = original_root / str(native_active)
                self.root.mkdir()
                self.write_gameplay(snapshot if native_active else None,
                                    None if native_active else snapshot, same_pixels=True)
                status, report = self.report_gameplay()
                self.assertEqual(status, 1)
                logic = report["logic"]
                self.assertEqual(logic["gameplay_updates_compared"], 0)
                self.assertEqual(logic["first_gameplay_difference"]["fields"], {
                    "gameplay_active": {"native": native_active, "clone": not native_active}})
                self.assertIsNone(report["first_divergence"])

    def test_early_prologue_is_not_hidden_by_later_matching_gameplay(self):
        snapshot = dict.fromkeys(INTEGER_FIELDS, 0) | {"dialogue_open": False, "dialogue_position": None}
        self.write_gameplay(snapshot, snapshot, same_pixels=True, prologue=(None, False))
        status, report = self.report_gameplay()
        self.assertEqual(status, 1)
        self.assertEqual(report["logic"]["first_prologue_difference"]["dialogue_open"],
                         {"native": None, "clone": False})

    def test_boot_only_is_not_a_gameplay_pass(self):
        self.write_gameplay(None, None, same_pixels=True)
        status, report = self.report_gameplay()
        self.assertEqual(status, 2)
        self.assertEqual(report["logic"]["gameplay_updates_compared"], 0)

    def test_headless_gate_needs_only_update_traces(self):
        snapshot = dict.fromkeys(INTEGER_FIELDS, 0) | {"dialogue_open": False, "dialogue_position": None}
        self.write_gameplay(snapshot, snapshot)
        for side in ("native", "clone"):
            (self.root / side / f"{side}.rgb.gz").unlink()
            (self.root / side / f"{side}.jsonl").unlink()
        with contextlib.redirect_stdout(io.StringIO()):
            status = compare(self.root / "native", self.root / "clone", self.root / "report",
                             "updates", gate="state", state_only=True, verify_slots=False)
        self.assertEqual(status, 0)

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
