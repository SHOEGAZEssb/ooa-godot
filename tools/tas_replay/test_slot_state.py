import copy
import gzip
import json
from pathlib import Path
import tempfile
import unittest

from compare import logical_comparison, state_result
from ui_state import HUD_ABSENT
from game_state import INTEGER_FIELDS
from native import native_object_slots
from slot_state import SLOT_COUNT, FIELDS, COVERAGE_BITS, SlotComparisonCache, compare_slots, slot_comparison, slot_table
from view_state import slot_rows


def state(slots):
    return {"object_slots": slots, "gameplay": {
        **dict.fromkeys(INTEGER_FIELDS, 0), "dialogue_open": False, "dialogue_position": None},
        "prologue_dialogue_open": None, "prologue_dialogue_position": None, "hud": HUD_ABSENT, "text_content": None,
        "rng": {"h_rng1": 0, "h_rng2": 0}}


class ObjectSlotGateTests(unittest.TestCase):
    def setUp(self):
        memory = bytearray(0x8000)
        self.native = native_object_slots(memory)
        self.clone = copy.deepcopy(self.native)

    def compare(self):
        return compare_slots(state(self.native), state(self.clone), 42)

    def occupy(self, pool, index):
        slot = self.native[pool][index]
        slot["occupied"] = True
        slot["fields"]["enabled"] = 1
        self.clone[pool][index] = copy.deepcopy(slot)
        return slot, self.clone[pool][index]

    def test_empty_slots_match_without_scoring_stale_payload_or_raw(self):
        self.clone["enemy"][0]["fields"]["id"] = 7
        self.clone["enemy"][0]["raw"] = "ff" * 64
        result = self.compare()
        self.assertEqual(result["slots"], {"match": SLOT_COUNT, "difference": 0, "unknown": 0})
        self.assertEqual(result["fields_compared"], 0)

    def test_projection_only_clone_keeps_exact_strict_field_results_and_masks(self):
        for pool in self.native:
            _, right = self.occupy(pool, 0)
            right["fields"].pop("var3e")
        self.clone["enemy"][0]["fields"]["x_fixed"] = 27
        expected = compare_slots(state(self.native), state(self.clone), 42,
                                 cache=SlotComparisonCache(capture_coverage=True))
        for slots in self.clone.values():
            for slot in slots:
                slot.pop("raw", None)
        actual = compare_slots(state(self.native), state(self.clone), 42,
                               cache=SlotComparisonCache(capture_coverage=True))
        self.assertEqual(expected, actual)

    def test_allocation_and_deallocation_are_strict_in_every_pool(self):
        for pool in self.native:
            with self.subTest(pool=pool):
                left, right = self.occupy(pool, 0)
                right["occupied"] = False
                result = self.compare()
                self.assertEqual(result["differences"][0]["fields"],
                                 {"occupied": {"native": True, "clone": False}})
                left["occupied"], right["occupied"] = False, True
                self.assertEqual(self.compare()["differences"][0]["fields"],
                                 {"occupied": {"native": False, "clone": True}})
                right["occupied"] = False

    def test_live_fields_are_strict_and_uncovered_fields_are_not_matches(self):
        left, right = self.occupy("part", 15)
        right["fields"] = {"id": 0, "subid": 0, "x_fixed": 27}
        result = self.compare()
        self.assertEqual(result["slots"]["difference"], 1)
        self.assertEqual(result["differences"][0]["address"], 0xDFC0)
        self.assertEqual(result["differences"][0]["fields"], {"x_fixed": {"native": 0, "clone": 27}})
        self.assertEqual(result["fields_compared"], 3)
        self.assertEqual(result["unknown_fields"]["state"], 1)
        right["fields"]["x_fixed"] = 0
        result = self.compare()
        self.assertEqual(result["slots"]["unknown"], 1)
        self.assertFalse(result["differences"])
        self.assertEqual(result["first_uncovered"]["address"], 0xDFC0)
        row = slot_table(state(self.native), state(self.clone), True, 42)[-1]
        self.assertEqual(row["fields"]["x_fixed"], "match")
        self.assertEqual(row["fields"]["state"], "unknown")
        self.assertEqual(row["status"], "unknown")

    def test_other_identity_never_matches_unpaired_state(self):
        _, right = self.occupy("enemy", 0)
        right["fields"]["id"] = 1
        right["fields"]["state"] = 10
        result = self.compare()
        self.assertEqual(set(result["differences"][0]["fields"]), {"id"})
        self.assertEqual(result["unknown_fields"]["state"], 1)

    def test_unconfirmed_identity_is_not_a_payload_match(self):
        _, right = self.occupy("interaction", 0)
        right["fields"] = {"id": 0, "x_fixed": 0, "y_fixed": 45}
        result = self.compare()
        self.assertFalse(result["differences"])
        row = next(row for row in slot_table(state(self.native), state(self.clone), True, 42)
                   if row["address"] == 0xD040)
        self.assertEqual(row["fields"]["occupied"], "match")
        self.assertEqual(row["fields"]["id"], "match")
        self.assertEqual(row["fields"]["x_fixed"], "unknown")
        self.assertEqual(row["fields"]["y_fixed"], "unknown")
        _, fixed = self.occupy("special", 0)
        fixed["fields"] = {"x_fixed": 5}
        result = self.compare()
        self.assertEqual(result["differences"][0]["address"], 0xD000)
        self.assertEqual(result["differences"][0]["fields"]["x_fixed"], {"native": 0, "clone": 5})

    def test_identity_gate_preserves_field_order_types_and_exact_mask(self):
        left, right = self.occupy("enemy", 0)
        right["fields"] = {"enabled": 1, "id": False, "subid": 0, "x_fixed": 90}
        delta, missing, covered = slot_comparison(left, right)
        self.assertEqual(delta, {"id": {"native": 0, "clone": False}})
        self.assertEqual(missing, list(FIELDS[3:]))
        self.assertEqual(covered, 3)
        result = compare_slots(state(self.native), state(self.clone), 42,
                               cache=SlotComparisonCache(capture_coverage=True))
        self.assertEqual(result["first_uncovered"]["fields"], list(FIELDS[3:]))
        self.assertEqual(result["coverage_masks"][32], sum(COVERAGE_BITS[f] for f in ("occupied", *FIELDS[:3])))
        right["fields"] = {"subid": 0, "x_fixed": 90}
        delta, missing, covered = slot_comparison(left, right)
        self.assertEqual((delta, missing, covered), ({}, ["enabled", "id", *FIELDS[3:]], 1))
        fixed, clone = self.occupy("special", 0)
        clone["fields"] = {"x_fixed": 90}
        delta, missing, covered = slot_comparison(fixed, clone)
        self.assertEqual(delta, {"x_fixed": {"native": 0, "clone": 90}})
        self.assertEqual(missing, [f for f in FIELDS if f != "x_fixed"])
        self.assertEqual(covered, 1)

    def test_ages_seed_origin_adds_only_source_proven_identity(self):
        left, right = self.occupy("item", 1)
        left["fields"].update(id=0x20, subid=0x73, ages_seed_shooter_origin=True, x_fixed=90)
        right["owner"] = "EmberSeedRoomEntity"
        right["fields"] = {"id": 0x20, "ages_seed_shooter_origin": True, "x_fixed": 90}
        delta, missing, covered = slot_comparison(left, right)
        self.assertEqual(delta, {})
        self.assertEqual(covered, 3)
        self.assertIn("subid", missing) # raw subtype is still unknown
        self.assertNotIn("x_fixed", missing)
        right["fields"]["ages_seed_shooter_origin"] = False
        delta, missing, covered = slot_comparison(left, right)
        self.assertEqual(delta, {"ages_seed_shooter_origin": {"native": True, "clone": False}})
        self.assertIn("x_fixed", missing)
        right["fields"].update(ages_seed_shooter_origin=True, subid=0x43)
        delta, missing, _ = slot_comparison(left, right)
        self.assertEqual(delta, {"subid": {"native": 0x73, "clone": 0x43}})
        self.assertIn("x_fixed", missing) # never relax exact earlier subtype bits
        right["fields"].pop("subid")
        right["owner"] = "UnrelatedRoomEntity"
        self.assertIn("x_fixed", slot_comparison(left, right)[1])
        right["owner"] = "EmberSeedRoomEntity"
        left["fields"]["id"] = right["fields"]["id"] = 0x25
        self.assertIn("x_fixed", slot_comparison(left, right)[1])

    def test_link_height_and_live_animation_registers_are_strict(self):
        left, right = self.occupy("special", 0)
        left["fields"].update(z_fixed=-0x1300, anim_counter=4, anim_parameter=0x24)
        right["fields"] = {"z_fixed": -0x1200, "anim_counter": 5, "anim_parameter": 0x20}
        result = self.compare()
        self.assertEqual(result["differences"][0]["fields"], {
            name: {"native": left["fields"][name], "clone": right["fields"][name]}
            for name in ("z_fixed", "anim_counter", "anim_parameter")})
        self.assertEqual(result["fields_compared"], 3)

    def test_relative_sprite_selection_does_not_change_absolute_oam_gate(self):
        left, right = self.occupy("enemy", 0)
        left["fields"].update(oam_tile_base=0xca, sprite_tile_offset=0x0a)
        right["fields"] = {"enabled": 1, "id": 0, "subid": 0, "sprite_tile_offset": 0x0a}
        delta, missing, _ = slot_comparison(left, right)
        self.assertEqual(delta, {})
        self.assertIn("oam_tile_base", missing)
        self.assertNotIn("sprite_tile_offset", missing)
        # Previously scored exact absolute tile bytes remain strict, with
        # independent relative-field bits. No normalization of old checks.
        right["fields"]["oam_tile_base"] = 0x2a
        delta, missing, _ = slot_comparison(left, right)
        self.assertEqual(delta["oam_tile_base"], {"native": 0xca, "clone": 0x2a})
        right["fields"].pop("oam_tile_base")
        right["fields"]["sprite_tile_offset"] = 0x0b
        delta, _, _ = slot_comparison(left, right)
        self.assertEqual(delta["sprite_tile_offset"], {"native": 0x0a, "clone": 0x0b})

    def test_all_represented_active_fields_can_match(self):
        self.occupy("interaction", 0)
        result = self.compare()
        self.assertEqual(result["slots"]["match"], SLOT_COUNT)
        self.assertEqual(result["fields_compared"], len(FIELDS))
        self.assertFalse(result["unknown_fields"])

    def test_absent_phase_is_unknown_and_truncated_inventory_is_invalid(self):
        result = compare_slots(state(self.native), state(None), 2)
        self.assertEqual(result["slots"]["unknown"], SLOT_COUNT)
        self.assertFalse(result["coverage_available"])
        self.clone["special"][0]["occupied"] = None
        result = self.compare()
        self.assertEqual(result["slots"]["unknown"], 1)
        self.assertFalse(result["occupancy_complete"])
        self.assertEqual(result["first_uncovered"]["address"], 0xD000)
        self.clone["item"].pop()
        with self.assertRaisesRegex(ValueError, "incomplete item"):
            self.compare()
        with self.assertRaisesRegex(ValueError, "missing object_slots"):
            compare_slots(state(self.native), {}, 42)

    def test_strict_gate_and_compressed_traces(self):
        with tempfile.TemporaryDirectory() as path:
            a, b = [Path(path) / name for name in ("native", "clone")]
            a.mkdir(); b.mkdir()
            _, right = self.occupy("enemy", 0)
            right["fields"] = {"id": 0}
            def write():
                metadata = {"update": 0, "held": 0, "pressed": 0}
                with gzip.open(a / "updates.jsonl.gz", "wt") as stream:
                    stream.write(json.dumps({**metadata, "samples": 1, "phase": "gameplay", **state(self.native)}) + "\n")
                with gzip.open(b / "clone-updates.jsonl.gz", "wt") as stream:
                    stream.write(json.dumps({**metadata, "state": state(self.clone)}) + "\n")
            write()
            report = logical_comparison(a, b, verify_state=True)
            self.assertEqual(state_result(report), 2)
            self.assertEqual(report["object_slot_coverage"], "incomplete")
            self.assertEqual(report["first_object_slot_uncovered"]["address"], 0xD080)
            self.assertIsNone(report["first_object_slot_difference"])
            right["fields"]["id"] = 2
            write()
            report = logical_comparison(a, b, verify_state=True)
            self.assertEqual(state_result(report), 1)
            self.assertEqual(report["first_object_slot_difference"]["slots"][0]["address"], 0xD080)
            self.assertEqual(report["first_difference_by_slot"]["D080"]["update"], 0)
            right["fields"] = copy.deepcopy(self.native["enemy"][0]["fields"])
            write()
            report = logical_comparison(a, b, verify_state=True)
            self.assertEqual(state_result(report), 0)

    def test_viewer_uses_the_same_comparison_and_neutral_missing_coverage(self):
        _, right = self.occupy("enemy", 0)
        right["occupied"] = False
        rows = list(slot_rows(state(self.native), state(self.clone), True, 0))
        self.assertEqual(rows[0][1], ("DIFF", "1", "1", "difference"))
        self.assertEqual(rows[2][0], ("FIRST", "D080", "D080", "difference"))
        rows = list(slot_rows(state(self.native), state(None), True, 0))
        self.assertEqual(rows[1][0], ("N/A", "64", "64", "unknown"))
        self.assertEqual(rows[1][1][-1], "unknown")
