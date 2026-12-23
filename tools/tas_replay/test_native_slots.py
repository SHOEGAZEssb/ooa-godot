import io
import json
import unittest

from native import UpdateTrace, native_object_slots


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
