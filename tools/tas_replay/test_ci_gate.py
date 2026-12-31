import copy
import gzip
import io
import json
import struct
from pathlib import Path
import tempfile
import unittest

from ci_gate import complete_report, DIFFERENCES, COUNTS, MISMATCH_COUNTS
from coverage_mask import ADDRESSES, ROW, ROW32, ROW64, SCHEMA, CoverageWriter, check_masks, check_rows, read_header, append_coverage_fields, identity
from native import ROM_HASHES, read_movie, native_object_slots
from run import bundled_movie
from slot_state import COVERAGE_BITS, COVERAGE_FIELDS, FIELDS, SLOT_COUNT, SlotComparisonCache, compare_slots


def report():
    game = "ages"
    ref = {"game": game, "frames": 2, "updates": 2, "last_painted_update_count": 2,
           "whole_log": False, "boot": "game-boy-player-agb-bios",
           "rom_sha256": next(iter(ROM_HASHES[game])), "movie_sha256": read_movie(bundled_movie(game))[1]}
    logic = {**dict.fromkeys(DIFFERENCES), **dict.fromkeys(COUNTS, 2),
             **dict.fromkeys(MISMATCH_COUNTS, 0), "object_slots_per_update": SLOT_COUNT,
             "object_slot_fields": FIELDS, "object_slot_counts": {"match": 2, "difference": 0, "unknown": 126},
             "object_slot_fields_compared": 1, "gameplay_updates_compared": 1, "object_slot_coverage": "incomplete"}
    return {"clock": "updates", "gate": "state", "object_slot_gate": "required",
            "visual_capture": False, "reference": ref, "logic": logic}


class CiGateTest(unittest.TestCase):
    def test_incomplete_coverage_is_not_blanket_exit_2(self):
        value = report()
        complete_report(value, "ages", 2, 2)
        for key, bad in (("native_updates", 1), ("clone_updates", 1), ("first_rng_difference", {}),
                         ("first_input_difference", {}), ("first_object_slot_difference", {}),
                         ("text_content_updates_compared", 1), ("gameplay_updates_compared", 0)):
            broken = copy.deepcopy(value)
            broken["logic"][key] = bad
            with self.subTest(key=key), self.assertRaises(ValueError):
                complete_report(broken, "ages", 2, 2)
        for code in (0, 1, 3):
            with self.assertRaises(ValueError):
                complete_report(value, "ages", 2, code)
        with self.assertRaises(ValueError):
            complete_report(value, "ages", 3, 2)
        value["capture_complete"] = False
        with self.assertRaises(ValueError):
            complete_report(value, "ages", 2, 2)

    def test_lcd_count_is_derived_and_unpainted_tail_is_valid(self):
        value = report()
        value["reference"].update(frames=5, last_painted_update_count=1)
        complete_report(value, "ages", 2, 2)
        for key, bad in (("frames", 0), ("frames", True), ("last_painted_update_count", 3),
                         ("last_painted_update_count", -1), ("updates", 1), ("whole_log", True)):
            broken = copy.deepcopy(value)
            broken["reference"][key] = bad
            with self.subTest(key=key), self.assertRaises(ValueError):
                complete_report(broken, "ages", 2, 2)

    def test_slot_mask_has_distinct_occupancy_and_identity_gate(self):
        slots = native_object_slots(bytearray(0x8000))
        clone = copy.deepcopy(slots)
        slots["enemy"][0]["occupied"] = clone["enemy"][0]["occupied"] = True
        clone["enemy"][0]["fields"] = {"x_fixed": 0, "id": 0}
        summary = compare_slots({"object_slots": slots}, {"object_slots": clone}, 0,
                                cache=SlotComparisonCache(capture_coverage=True))
        masks = summary["coverage_masks"]
        self.assertEqual(masks[ADDRESSES.index(0xd080)], COVERAGE_BITS["occupied"] | COVERAGE_BITS["id"])
        self.assertEqual(masks[ADDRESSES.index(0xd000)], COVERAGE_BITS["occupied"])
        missing = compare_slots({"object_slots": slots}, {"object_slots": None}, 0,
                                cache=SlotComparisonCache(capture_coverage=True))
        self.assertEqual(missing["coverage_masks"], (0,) * SLOT_COUNT)

    def test_coverage_floor_detects_same_count_loss_and_accepts_gains(self):
        ref = report()["reference"]
        with tempfile.TemporaryDirectory() as path:
            baseline, candidate = [Path(path) / name for name in ("baseline.gz", "candidate.gz")]
            def write(target, *rows):
                with CoverageWriter(target, ref, "bios-sha", "plan-sha") as out:
                    for index, row in enumerate(rows):
                        out.write(index, row)
            empty = (0,) * SLOT_COUNT
            known = (1 | COVERAGE_BITS["x_fixed"],) + empty[1:]
            shifted = (0, known[0]) + empty[2:]
            write(baseline, known, empty)
            write(candidate, shifted, empty)
            with self.assertRaisesRegex(ValueError, "update 0, slot 0xD000"):
                check_masks(candidate, baseline, reference=ref, bios_sha256="bios-sha", plan_sha256="plan-sha")
            write(candidate, known, shifted)
            check_masks(candidate, baseline, reference=ref, bios_sha256="bios-sha", plan_sha256="plan-sha")
            with self.assertRaisesRegex(ValueError, "identity"):
                check_masks(candidate, baseline, reference=ref, bios_sha256="bios-sha", plan_sha256="changed")
            write(candidate, known)
            with self.assertRaisesRegex(ValueError, "truncated"):
                check_masks(candidate, baseline, reference=ref, bios_sha256="bios-sha", plan_sha256="plan-sha")
            write(candidate, known, shifted, empty)
            with self.assertRaisesRegex(ValueError, "trailing"):
                check_masks(candidate, baseline, reference=ref, bios_sha256="bios-sha", plan_sha256="plan-sha")

    def test_append_field_migration_keeps_exact_floor_rows_and_identity(self):
        ref = report()["reference"]
        header = identity(ref, "bios-sha", "plan-sha")
        previous_fields = COVERAGE_FIELDS[:-1]
        previous_schema = 1 if len(previous_fields) <= 32 else 2
        old_row = ROW32 if previous_schema == 1 else ROW64
        previous = {**header, "schema": previous_schema, "fields": list(previous_fields)}
        values = (1 | COVERAGE_BITS["x_fixed"] | (1 << (len(previous_fields) - 1)), *([1] * (SLOT_COUNT - 1)))
        rows = old_row.pack(*values) * ref["updates"]
        def source(h, raw):
            return io.BytesIO(json.dumps(h).encode() + b"\n" + raw)
        output = io.BytesIO()
        append_coverage_fields(source(previous, rows), output)
        output.seek(0)
        self.assertEqual(read_header(output), header)
        self.assertEqual(output.read(), ROW.pack(*values) * ref["updates"])
        output.seek(0)
        read_header(output)
        self.assertEqual(check_rows(output, ref["updates"]), (SLOT_COUNT * ref["updates"], 2 * ref["updates"]))
        invalid_prefix = {**previous, "fields": list(previous_fields[:-1])}
        for invalid in (
            source(header, rows),
            source({**previous, "schema": 3 - previous_schema}, rows),
            source({**previous, "fields": list(reversed(previous["fields"]))}, rows),
            source(previous, rows[:-1]),
            source(previous, rows + b"x"),
            source(invalid_prefix, rows),
            source(previous, old_row.pack(1 << (len(previous_fields) - 1), *([1] * (SLOT_COUNT - 1))) * ref["updates"]),
        ):
            with self.assertRaises(ValueError):
                append_coverage_fields(invalid, io.BytesIO())
        # No implicit backwards-compatible acceptance in the strict CI gate.
        with self.assertRaises(ValueError):
            read_header(source(previous, rows))

    def test_legacy_32_bit_floor_survives_later_wide_schema_expansions(self):
        ref = report()["reference"]
        header = identity(ref, "bios-sha", "plan-sha")
        legacy = {**header, "schema": 1, "fields": list(COVERAGE_FIELDS[:32])}
        values = (0x80000001, *([1] * (SLOT_COUNT - 1)))
        original = ROW32.pack(*values) * ref["updates"]
        source = io.BytesIO(json.dumps(legacy).encode() + b"\n" + original)
        migrated = io.BytesIO()
        append_coverage_fields(source, migrated)
        migrated.seek(0)
        self.assertEqual(read_header(migrated), header)
        self.assertEqual(migrated.read(), ROW64.pack(*values) * ref["updates"])
        migrated.seek(0)
        read_header(migrated)
        self.assertEqual(check_rows(migrated, ref["updates"]), (SLOT_COUNT * ref["updates"], ref["updates"]))

    def test_wide_mask_scores_high_bit_and_rejects_moved_coverage(self):
        self.assertGreaterEqual(len(COVERAGE_FIELDS), 33)
        self.assertEqual(SCHEMA, 2)
        advanced = COVERAGE_BITS["damage"]
        self.assertGreater(advanced, 0xffffffff)
        values = (1 | advanced, *([1] * (SLOT_COUNT - 1)))
        baseline = ROW.pack(*values)
        self.assertEqual(check_rows(io.BytesIO(baseline), 1), (SLOT_COUNT, 1))
        moved = ROW.pack(1, 1 | advanced, *values[2:])
        with self.assertRaisesRegex(ValueError, "slot 0xD000"):
            check_rows(io.BytesIO(moved), 1, io.BytesIO(baseline))

    def test_buffered_coverage_preserves_every_row_and_validation(self):
        class MutableIndex:
            value = 1

            def __index__(self):
                return self.value

        reference = report()["reference"]
        immutable = (1,) * SLOT_COUNT
        mutable = MutableIndex()
        mutable_tuple = (mutable, *immutable[1:])
        changed = (1 | COVERAGE_BITS["x_fixed"], *immutable[1:])
        with tempfile.TemporaryDirectory() as path:
            target = Path(path) / "buffered.gz"
            with CoverageWriter(target, reference, "bios-sha", "plan-sha") as out:
                for index in range(300):  # crosses the 64 KiB buffer boundary
                    out.write(index, immutable)
                out.write(300, mutable_tuple)
                mutable.value = changed[0]
                out.write(301, mutable_tuple)
                # Same numeric value, but invalid struct.pack type; no equality shortcut.
                with self.assertRaises(struct.error):
                    out.write(302, (1.0, *immutable[1:]))
                with self.assertRaisesRegex(ValueError, "expected update 302"):
                    out.write(303, immutable)
                out.write(302, changed)
            with gzip.open(target, "rb") as stream:
                self.assertEqual(read_header(stream)["reference"], {k: reference[k] for k in ("game", "frames", "updates", "rom_sha256", "movie_sha256", "boot")})
                self.assertEqual(stream.read(), ROW.pack(*immutable) * 301 + ROW.pack(*changed) * 2)

    def test_coverage_reader_checks_errors_across_block_boundaries(self):
        count = 514
        known = ROW.pack(*([1] * SLOT_COUNT))
        more = ROW.pack(1 | COVERAGE_BITS["x_fixed"], *([1] * (SLOT_COUNT - 1)))
        invalid = ROW.pack(COVERAGE_BITS["x_fixed"], *([1] * (SLOT_COUNT - 1)))
        raw = known * count
        self.assertEqual(check_rows(io.BytesIO(raw), count, io.BytesIO(raw)), (count * SLOT_COUNT, 0))
        for index in (255, 256, 511, 512, 513):
            prefix, suffix = known * index, known * (count - index - 1)
            with self.subTest(index=index):
                with self.assertRaisesRegex(ValueError, f"coverage regression at update {index}, slot 0xD000"):
                    check_rows(io.BytesIO(raw), count, io.BytesIO(prefix + more + suffix))
                with self.assertRaisesRegex(ValueError, f"invalid candidate coverage bits at update {index}"):
                    check_rows(io.BytesIO(prefix + invalid + suffix), count, io.BytesIO(raw))
                with self.assertRaisesRegex(ValueError, f"candidate coverage truncated at update {index}"):
                    check_rows(io.BytesIO(prefix + known[:-1]), count, io.BytesIO(raw))
                with self.assertRaisesRegex(ValueError, f"baseline coverage truncated at update {index}"):
                    check_rows(io.BytesIO(raw), count, io.BytesIO(prefix + known[:-1]))
        for candidate, baseline in ((raw + b"x", raw), (raw, raw + b"x")):
            with self.assertRaisesRegex(ValueError, "trailing updates"):
                check_rows(io.BytesIO(candidate), count, io.BytesIO(baseline))

    def test_repeated_coverage_rows_keep_counts_and_check_every_baseline_update(self):
        known = (1 | COVERAGE_BITS["x_fixed"],) + (1,) * (SLOT_COUNT - 1)
        more = (known[0] | COVERAGE_BITS["y_fixed"],) + known[1:]
        encoded = ROW.pack(*known)
        candidate = encoded * 4
        self.assertEqual(check_rows(io.BytesIO(candidate), 4, io.BytesIO(candidate)), (4 * SLOT_COUNT, 4))
        self.assertEqual(check_rows(io.BytesIO(candidate), 4), (4 * SLOT_COUNT, 4))
        # The candidate is unchanged, but the third baseline row requires a new bit.
        baseline = encoded * 2 + ROW.pack(*more) + encoded
        with self.assertRaisesRegex(ValueError, "update 2, slot 0xD000"):
            check_rows(io.BytesIO(candidate), 4, io.BytesIO(baseline))
        invalid = ROW.pack(COVERAGE_BITS["x_fixed"], *known[1:])
        with self.assertRaisesRegex(ValueError, "invalid candidate coverage bits at update 2"):
            check_rows(io.BytesIO(encoded * 2 + invalid * 2), 4)
