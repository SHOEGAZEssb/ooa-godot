from contextlib import redirect_stdout
import io
import json
from pathlib import Path
import tempfile
import unittest
from types import SimpleNamespace
from unittest.mock import patch

from run import finish_run, playback_command, write_input_admission_report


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

    def test_rejected_input_must_match_the_reference_update(self):
        self.event["pressed"] = 0
        self.write_event()
        with self.assertRaisesRegex(ValueError, "does not match native update"):
            write_input_admission_report(self.out, "updates", "state", {})
        self.assertFalse((self.out / "diff").exists())


class LocalPlaybackTest(unittest.TestCase):
    def test_preserves_validation_exit_status_after_viewing_partial_prefix(self):
        with tempfile.TemporaryDirectory() as tmp:
            out = Path(tmp)
            for side in ("native", "clone"):
                (out / side).mkdir()
                (out / side / f"{side}.rgb.gz").touch()
            args = SimpleNamespace(play=True, clock="updates", ffplay="custom-ffplay",
                                   play_from_frame=12, play_slots=False, play_scale=2)
            with patch("run.subprocess.run") as launch:
                launch.return_value.returncode = 0
                self.assertEqual(finish_run(out, args, 1), 1)
                launch.assert_called_once_with(playback_command(out, args))
                command = launch.call_args.args[0]
                self.assertIn("--play", command)
                self.assertIn("--trim-to-shorter", command)
                self.assertIn("--summary-only", command)
                self.assertIn("12", command)
                self.assertIn("custom-ffplay", command)
                self.assertNotIn(".mp4", " ".join(command))
            with patch("run.subprocess.run") as launch:
                self.assertEqual(finish_run(out, args, 2), 2)
                launch.assert_not_called()
