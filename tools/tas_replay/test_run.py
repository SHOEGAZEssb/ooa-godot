from contextlib import redirect_stdout
import io
import json
from pathlib import Path
import tempfile
import unittest

from run import bundled_movie, live_playback_args, streaming_playback_args, write_input_admission_report
import hashlib
import zipfile


class InputAdmissionReportTest(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory()
        self.addCleanup(scratch.cleanup)
        self.out = Path(scratch.name)
        for side in ("clone", "native"):
            (self.out / side).mkdir()
        self.event = {"reason": "object_pass_suspended", "update": 1, "plan_line": 3,
                      "capture_frame": None, "held": 0x11, "pressed": 1, "state": {}}
        self.write_event()
        native = [{"update": 0, "samples": 90, "held": 0, "pressed": 0},
                  {"update": 1, "samples": 120, "held": 0x11, "pressed": 1}]
        (self.out / "native/updates.jsonl").write_text(
            "".join(json.dumps(row) + "\n" for row in native), encoding="utf-8")

    def write_event(self):
        (self.out / "clone/input-admission-mismatch.json").write_text(
            json.dumps(self.event), encoding="utf-8")

    def test_report_is_a_mismatch_not_a_completed_capture(self):
        with redirect_stdout(io.StringIO()):
            self.assertEqual(write_input_admission_report(self.out, "updates", "state", {}), 1)
        report = json.loads((self.out / "diff/report.json").read_text(encoding="utf-8"))
        self.assertEqual(report["status"], "timing_mismatch")
        self.assertFalse(report["capture_complete"])
        self.assertEqual(report["logic"]["first_input_admission_difference"],
                         self.event | {"samples": 120})

    def test_concurrent_partial_report_preserves_the_full_compared_prefix(self):
        logic = {"native_updates": 2, "clone_updates": 1,
                 "first_input_difference": {"update": 1,
                    "native": {"update": 1, "samples": 120, "held": 0x11, "pressed": 1},
                    "clone": None},
                 "first_gameplay_difference": None}
        # A concurrent comparison has already validated this native input.
        (self.out / "native/updates.jsonl").unlink()
        with redirect_stdout(io.StringIO()):
            self.assertEqual(write_input_admission_report(self.out, "updates", "state", {}, logic), 1)
        result = json.loads((self.out / "diff/report.json").read_text(encoding="utf-8"))
        self.assertFalse(result["capture_complete"])
        self.assertEqual({key: result["logic"][key] for key in logic}, logic)
        self.assertEqual(result["logic"]["first_input_admission_difference"]["samples"], 120)

    def test_rejected_input_must_match_the_reference_update(self):
        self.event["pressed"] = 0
        self.write_event()
        with self.assertRaisesRegex(ValueError, "does not match native update"):
            write_input_admission_report(self.out, "updates", "state", {})
        self.assertFalse((self.out / "diff").exists())


class LocalPlaybackTest(unittest.TestCase):
    def test_published_movies_are_exact_archives(self):
        for game, expected in (
            ("ages", "6e86bc9a4cf8330e2d4918d4807905377316230771f704dea4fd74c86b0a6978"),
            ("seasons", "25cff7b4fda96793eb3bb47e42ec79b3006080c0ba48a064b74007a3fe22fc9a"),
        ):
            movie = bundled_movie(game)
            self.assertEqual(hashlib.sha256(movie.read_bytes()).hexdigest(), expected)
            with zipfile.ZipFile(movie) as archive:
                self.assertIsNone(archive.testzip())
                self.assertTrue(any(name.endswith(".txt") for name in archive.namelist()))

    def test_live_playback_uses_godot_arguments(self):
        args = live_playback_args(Path("native"), 123, 3)
        self.assertIn("--tas-live-native=native", args)
        self.assertIn("--tas-capture-start=123", args)
        self.assertIn("--", args)
        self.assertNotIn("ffplay", " ".join(args))

    def test_streaming_playback_requires_only_command_config(self):
        args = streaming_playback_args(Path("live-native.json"), 123, 3)
        self.assertIn("--tas-live-stream=live-native.json", args)
        self.assertIn("--tas-capture-start=123", args)
        self.assertNotIn("--tas-live-native", " ".join(args))
