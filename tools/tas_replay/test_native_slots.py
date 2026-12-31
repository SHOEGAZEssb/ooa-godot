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
        wram[start + 0x14] = 0x40
        wram[start + 0x15] = 0xff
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
        self.assertEqual(slot["fields"]["speed_tmp"], 0x11)
        self.assertEqual(slot["fields"]["var12"], 0x12)
        self.assertEqual(slot["fields"]["var13"], 0x13)
        self.assertEqual(slot["fields"]["oam_flags_backup"], 0x1B)
        self.assertEqual(slot["fields"]["oam_flags"], 0x1C)
        self.assertEqual(slot["fields"]["oam_tile_base"], 0x1D)
        self.assertEqual(slot["fields"]["sprite_tile_offset"], 0x1D)
        # Native loadGraphics's relocation changes the absolute VRAM
        # address by 32 tiles without changing the source-relative index.
        for absolute in (0x0A, 0x2A, 0xCA):
            data = bytearray(0x40); data[0x1D] = absolute
            fields = decode_native_fields(data)
            self.assertEqual(fields["oam_tile_base"], absolute)
            self.assertEqual(fields["sprite_tile_offset"], 0x0A)

        self.assertEqual(slot["fields"]["x_fixed"], 0x0D0C)
        self.assertEqual(slot["fields"]["z_fixed"], -242)
        self.assertEqual(slot["fields"]["speed_z"], -192)
        self.assertEqual(slot["fields"]["collision_radius_y"], 0x26)
        self.assertEqual(slot["fields"]["collision_radius_x"], 0x27)
        self.assertEqual(slot["fields"]["collision_type"], 0x24)
        self.assertEqual(slot["fields"]["collision_mode"], 0x25)
        self.assertEqual(slot["fields"]["damage"], 0x28)
        self.assertEqual(slot["fields"]["related_obj1"], 0x1716)
        self.assertEqual(slot["fields"]["related_obj2"], 0x1918)
        self.assertEqual(slot["fields"]["related_obj2_page"], 0x19)
        self.assertEqual(slot["fields"]["var18"], 0x18)
        self.assertEqual(slot["fields"]["var19"], 0x19)
        self.assertEqual(slot["fields"]["animation_pointer"], 0x2322)
        self.assertEqual(slot["fields"]["var30"], 0x30)
        self.assertEqual(slot["fields"]["var3d"], 0x3D)
        self.assertEqual(slot["fields"]["var3e"], 0x3E)
        self.assertEqual(slot["fields"]["var3f"], 0x3F)
        self.assertEqual(slot["fields"]["var2a"], 0x94)
        self.assertEqual(slot["fields"]["var3a"], 0x3A)
        self.assertTrue(slot["fields"]["hit_pending"])
        for offset in range(0x31, 0x3A):
            self.assertEqual(slot["fields"][f"var{offset:02x}"], offset)

    def test_seed_origin_is_a_boolean_from_the_physical_item_page(self):
        for subtype in (0, 1, 0x02, 0x43, 0x73):
            raw = bytearray(64)
            raw[0:3] = bytes((1, 0x20, subtype))
            self.assertIs(decode_native_fields(raw, 0xd700)["ages_seed_shooter_origin"], subtype != 0)
            self.assertIs(decode_native_fields(raw, 0xd080)["ages_seed_shooter_origin"], False)

    def test_link_contact_signal_checks_whole_byte_not_enemy_just_hit_bit(self):
        wram = bytearray(0x8000)
        wram[0x1000] = wram[0x1080] = 1
        wram[0x102a] = wram[0x10aa] = 1
        wram[0x1025] = 0xfe  # Link's pending damage shares the mode byte
        wram[0x10a5] = 0x4e
        pools = native_object_slots(wram, compact=True)
        self.assertEqual(pools["special"][0]["fields"]["collision_mode"], 0xfe)
        self.assertEqual(pools["enemy"][0]["fields"]["collision_mode"], 0x4e)
        self.assertTrue(pools["special"][0]["fields"]["hit_pending"])
        self.assertFalse(pools["enemy"][0]["fields"]["hit_pending"])
        self.assertEqual(NativeSlotSnapshot().capture(wram), pools)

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
                                        fields={} if compact and raw[0] == 0 else decode_native_fields(raw, address))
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
