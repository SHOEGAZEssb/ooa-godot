import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest


SCRIPT = Path(__file__).with_name("inspect_slots.py")


def jsonl(path, rows):
    path.write_text("".join(json.dumps(row) + "\n" for row in rows), encoding="utf-8")


class InspectSlotsTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.native, self.clone = (Path(temp.name) / side for side in ("native", "clone"))
        for directory in (self.native, self.clone):
            directory.mkdir()
        common = {"held": 0, "pressed": 0}
        for i, (side, directory) in enumerate((("native", self.native), ("clone", self.clone))):
            state = {"gameplay": None, "prologue_dialogue_open": None, "prologue_dialogue_position": None, "rng": {"h_rng1": 0, "h_rng2": 0}, "object_slots": {"enemy": [
                {"address": 0xd080, "occupied": False, "fields": {"enabled": 0, "id": 9 + i}},
                {"address": 0xd180, "occupied": True, "fields": {"id": 9 + i, "state": i},
                 "raw": ("ab" if i else "cd") * 64},
            ]}}
            rows = [{"update": n, **common, **(state if i == 0 else {"state": state})} for n in range(2)]
            jsonl(directory / ("updates.jsonl" if i == 0 else "clone-updates.jsonl"), rows)
            jsonl(directory / f"{side}.jsonl", [
                {"frame": 0, "update_count": 1 + i, **common},
                {"frame": 1, "update_count": 2, **common},
            ])

    def invoke(self, *args):
        return subprocess.run([sys.executable, SCRIPT, self.native, self.clone, *args],
                              capture_output=True, text=True, check=True)

    def test_inventory_compares_canonical_fields_not_raw(self):
        data = json.loads(self.invoke("--update", "1", "--json").stdout)
        empty, occupied = data["slots"]
        self.assertEqual(empty["fields"]["occupied"]["clone"], False)
        self.assertEqual(empty["fields"]["fields.id"]["status"], "unknown")
        self.assertEqual(occupied["fields"]["fields.id"]["status"], "difference")
        self.assertEqual(occupied["fields"]["fields.state"]["status"], "unknown")
        self.assertEqual(occupied["fields"]["raw[00]"], {"native": 0xcd, "clone": 0xab, "status": "unknown"})
        differences = json.loads(self.invoke("--update", "1", "--differences-only", "--json").stdout)
        self.assertEqual(list(differences["slots"][0]["fields"]), ["fields.id"])

    def test_projection_only_clone_does_not_invent_raw_diagnostics(self):
        rows = [json.loads(line) for line in (self.clone / "clone-updates.jsonl").read_text().splitlines()]
        for row in rows:
            row["state"]["object_slots"]["enemy"][1].pop("raw", None)
        jsonl(self.clone / "clone-updates.jsonl", rows)
        report = json.loads(self.invoke("--update", "1", "--json").stdout)
        raw_field = report["slots"][1]["fields"]["raw[00]"]
        self.assertEqual(raw_field["native"], 0xcd)
        self.assertIsNone(raw_field["clone"])
        self.assertEqual(raw_field["status"], "unknown")

    def test_picture_uses_matching_update_for_each_side(self):
        data = json.loads(self.invoke("--frame", "0", "--address", "D180", "--json").stdout)
        self.assertEqual((data["native_update"], data["clone_update"]), (0, 1))
        self.assertEqual(data["counts"]["difference"], 0)
        self.assertFalse(data["aligned"])
        self.assertIn("fields.id=0x09/0x0A !", self.invoke("--frame", "1", "--address", "D180").stdout)

    def test_partial_identity_uses_strict_gate_including_link_and_seed_exceptions(self):
        examples = [
            # Unknown or conflicting identity does not score equal or unequal coordinates.
            (0xd080, {"id": 9, "subid": 2}, {"id": 9}, None, "unknown"),
            (0xd180, {"id": 9, "subid": 2}, {"subid": 2, "x_fixed": 30}, None, "unknown"),
            (0xd280, {"id": 9, "subid": 2}, {"id": 9, "subid": 3}, None, "unknown"),
            (0xd380, {"id": 9, "subid": 2}, {"id": 9, "subid": 2}, None, "match"),
            # Missing native identity in a legacy inventory stays unknown, too.
            (0xd480, {"id": 9}, {"id": 9, "subid": 2}, None, "unknown"),
            (0xd000, {}, {}, None, "match"),
            (0xd800, {"id": 0x20, "subid": 0x73, "ages_seed_shooter_origin": True},
             {"id": 0x20, "ages_seed_shooter_origin": True}, "EmberSeedRoomEntity", "match"),
            (0xd900, {"id": 0x20, "subid": 0x73, "ages_seed_shooter_origin": True},
             {"id": 0x20, "ages_seed_shooter_origin": False}, "EmberSeedRoomEntity", "unknown"),
            (0xda00, {"id": 0x20, "subid": 0x73, "ages_seed_shooter_origin": True},
             {"id": 0x20, "ages_seed_shooter_origin": True}, "other", "unknown"),
        ]
        def slot(address, identity, owner=None):
            return {"address": address, "occupied": True, "owner": owner,
                    "fields": {"enabled": 1, "x_fixed": 10, "x": 10, **identity}}
        for side, directory in enumerate((self.native, self.clone)):
            slots = [slot(a, right if side else left, owner if side else None)
                     for a, left, right, owner, _ in examples]
            row = {"update": 0, "held": 0, "pressed": 0, "object_slots": slots}
            jsonl(directory / ("clone-updates.jsonl" if side else "updates.jsonl"),
                  [{"update": 0, "held": 0, "pressed": 0, "state": row} if side else row])
        report = json.loads(self.invoke("--update", "0", "--json").stdout)
        actual = {int(slot["address"], 16): slot["fields"] for slot in report["slots"]}
        for address, _, _, _, expected in examples:
            with self.subTest(address=hex(address)):
                self.assertEqual(actual[address]["fields.x_fixed"]["status"], expected)
                self.assertEqual(actual[address]["fields.enabled"]["status"], "match")
                self.assertEqual(actual[address]["fields.x"]["status"], "unknown")
        self.assertEqual(actual[0xd900]["fields.ages_seed_shooter_origin"]["status"], "difference")
