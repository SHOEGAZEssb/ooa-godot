import ctypes as C
import io
import json
import unittest

from native import OBJECT_POOLS, NativeSlotSnapshot, UpdateTrace, native_object_slots
from slot_state import compare_slots, decode_native_fields
from inspect_slots import inventory as diagnostic_inventory


class NativeSlotsTests(unittest.TestCase):
    def test_all_slots_snapshot_physical_bank_one_and_keep_empty_bytes(self):
        wram = bytearray(0x8000)
        wram[0x2080] = 0xff  # another bank must never shadow bank 1
        wram[0x1081] = 9    # stale ID does not imply occupancy
        start = 0x1FC0
        data = bytes(range(0x40))
        wram[start:start + 0x40] = data
        wram[start] = 0x80
        wram[start + 0x0F] = 0xff
        wram[start + 0x1A] = 0x82
        wram[start + 0x2A] = 0x94
        pools = native_object_slots(wram)
        self.assertEqual([len(pool) for pool in pools.values()], [6, 10, 16, 16, 16])
        self.assertEqual(sorted(slot["address"] for pool in pools.values() for slot in pool),
                         list(range(0xD000, 0xE000, 0x40)))
        self.assertFalse(pools["enemy"][0]["occupied"])
        self.assertEqual(pools["enemy"][0]["fields"]["id"], 9)
        slot = pools["part"][-1]
        self.assertTrue(slot["occupied"])
        self.assertEqual(slot["raw"], wram[start:start + 0x40].hex())
        self.assertTrue(slot["fields"]["visible"])
        self.assertEqual(slot["fields"]["visible_flags"], 0x82)
        self.assertEqual(slot["fields"]["x_fixed"], 0x0D0C)
        self.assertEqual(slot["fields"]["z_fixed"], -242)
        self.assertEqual(slot["fields"]["var30"], 0x30)
        self.assertTrue(slot["fields"]["hit_pending"])
        self.assertEqual(slot["fields"]["var33"], 0x33)

    def test_compact_empty_slots_are_lossless_for_comparison_and_inspection(self):
        wram = bytearray(0x8000)
        for offset in range(0x1000, 0x2000, 0x40):
            wram[offset:offset+0x40] = bytes((offset+i) % 256 for i in range(0x40))
        wram[0x1080] = 0  # empty with stale data
        full = {"object_slots": native_object_slots(wram)}
        compact = {"object_slots": native_object_slots(wram, compact=True)}
        self.assertEqual(compact["object_slots"]["enemy"][0]["fields"], {})
        self.assertEqual(full["object_slots"]["enemy"][0]["raw"], compact["object_slots"]["enemy"][0]["raw"])
        self.assertEqual(compare_slots(full, full, 0), compare_slots(compact, full, 0))
        self.assertEqual(diagnostic_inventory(full, "native"), diagnostic_inventory(compact, "native"))

    def test_unchanged_native_raw_bytes_reuse_only_identical_observations(self):
        wram = bytearray(0x8000)
        first = native_object_slots(wram, compact=True)
        wram[0x1081] = 9  # stale raw byte on an empty slot is still observable
        wram[0x1fc0] = 1  # another slot becomes occupied
        second = native_object_slots(wram, compact=True, previous=first)
        self.assertEqual(second, native_object_slots(wram, compact=True))
        self.assertIs(first["special"][0], second["special"][0])
        self.assertIsNot(first["enemy"][0], second["enemy"][0])
        self.assertIsNot(first["part"][-1], second["part"][-1])

    def test_ctypes_snapshot_matches_independent_slot_reads(self):
        wram = (C.c_ubyte * 0x8000)()
        for compact in (False, True):
            previous = None
            for update in range(12):
                # Change occupancy, raw stale bytes and signed fields, including
                # another bank that must never appear in the physical-slot view.
                offset = 0x1000 + (update * 0x40)
                wram[offset] = 0 if update % 3 == 0 else 0x80
                wram[offset + 1] = update + 1
                wram[offset + 0x0F] = 0xff
                wram[offset + 0x1000] = 0xff
                result = native_object_slots(wram, compact=compact, previous=previous)
                for pool, addresses in OBJECT_POOLS.items():
                    for index, address in enumerate(addresses):
                        start = address - 0xc000
                        raw = bytes(wram[start:start + 0x40])
                        expected = dict(address=address, occupied=raw[0] != 0, raw=raw.hex(),
                                        fields={} if compact and raw[0] == 0 else decode_native_fields(raw))
                        self.assertEqual(result[pool][index], expected)
                        if previous is not None and previous[pool][index]["raw"] == expected["raw"]:
                            self.assertIs(result[pool][index], previous[pool][index])
                previous = result
            last = previous["special"][0]["raw"]
            wram[0x1000] ^= 0xff
            self.assertEqual(previous["special"][0]["raw"], last)
        with self.assertRaisesRegex(RuntimeError, "incomplete Gambatte"):
            native_object_slots((C.c_ubyte * 0x1fff)())

    def test_incremental_bank_capture_preserves_every_slot_and_delta(self):
        from slot_transport import SlotDeltaEncoder
        wram = (C.c_ubyte * 0x8000)()
        snapshot, actual = NativeSlotSnapshot(), SlotDeltaEncoder()
        expected = SlotDeltaEncoder()
        previous = None
        for update in range(129):
            if update and update <= 64:
                # Cover all physical slots, including changing stale bytes on empty ones.
                offset = 0x1000 + ((update - 1) * 0x40)
                wram[offset] = 0x80 if update % 2 else 0
                wram[offset + 0x3f] = update
            elif update > 64:
                offset = 0x1000 + ((update - 65) * 0x40)
                wram[offset] ^= 0x80
                wram[offset + 0xf] = 0xff
            reference = native_object_slots(wram, compact=True)
            result = snapshot.capture(wram)
            self.assertEqual(reference, result)
            self.assertEqual(expected.encode(reference, update), actual.encode(result, update))
            if previous is not None:
                for pool in OBJECT_POOLS:
                    if previous[pool] == result[pool]:
                        self.assertIs(previous[pool], result[pool])
            previous = result
        wram[0x2080] ^= 0xff
        self.assertIs(previous, snapshot.capture(wram))
        self.assertEqual(previous, native_object_slots(wram, compact=True))
        with self.assertRaisesRegex(RuntimeError, "incomplete Gambatte"):
            snapshot.capture((C.c_ubyte * 0x1fff)())

    def test_trace_always_writes_rng_and_slots_only_when_requested(self):
        class FakeCore:
            marker = 0
            wram = bytes(0x8000)

            def read(self, address):
                return {0xFF94: 42, 0xFF95: 93}.get(address, 0)

        for enabled in (False, True):
            with self.subTest(enabled=enabled):
                writer = io.StringIO()
                trace = UpdateTrace(writer, {0: "intro"}, object_slots=enabled)
                trace.visit(FakeCore(), 1)
                row = json.loads(writer.getvalue())
                self.assertEqual("object_slots" in row, enabled)
                self.assertEqual(row.get("rng"), {"h_rng1": 42, "h_rng2": 93})


if __name__ == "__main__":
    unittest.main()
