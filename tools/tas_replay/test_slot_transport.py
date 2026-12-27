import copy
import gzip
import json
from pathlib import Path
import tempfile
import threading
import time
import unittest

from native import native_object_slots
from slot_state import SlotComparisonCache, compare_slots
from slot_transport import SlotDeltaDecoder, SlotDeltaEncoder, exact
from timeline import read_updates, read_streaming_updates


class SlotTransportTests(unittest.TestCase):
    def states(self):
        empty = native_object_slots(bytearray(0x8000), compact=True)
        changed = copy.deepcopy(empty)
        changed["item"][1]["raw"] = "01" + "00" * 63
        changed["item"][1]["occupied"] = True
        changed["item"][1]["fields"] = {"id": 0, "subid": 0, "counter1": 1}
        stale = copy.deepcopy(changed)
        stale["enemy"][0]["raw"] = "00" + "a1" * 63
        typed = copy.deepcopy(stale)
        typed["item"][1]["fields"]["counter1"] = True
        return [None, empty, empty, changed, stale, typed, None, empty]

    def test_lossless_round_trip_preserves_raw_null_and_scalar_types(self):
        encoder, decoder = SlotDeltaEncoder(), SlotDeltaDecoder()
        states = self.states()
        decoded = []
        encoded = []
        for index, slots in enumerate(states):
            row = encoder.encode(slots, index)
            encoded.append(row)
            decoded.append(decoder.decode(json.loads(json.dumps(row)), index))
        self.assertTrue(all(exact(a, b) for a, b in zip(states, decoded)))
        self.assertEqual(encoded[2], {"delta_from": 1, "changed": []})
        self.assertEqual(len(encoded[4]["changed"]), 1)
        self.assertEqual(len(encoded[5]["changed"]), 1)
        self.assertIs(decoded[2], decoded[1])
        self.assertIs(decoded[3]["enemy"], decoded[2]["enemy"])
        self.assertIsNone(decoded[6])

    def test_missing_base_duplicate_and_invalid_addresses_are_rejected(self):
        slots = self.states()[1]
        decoder = SlotDeltaDecoder()
        with self.assertRaisesRegex(ValueError, "delta base"):
            decoder.decode({"delta_from": 0, "changed": []}, 1)
        decoder.decode(slots, 0)
        record = slots["special"][0]
        for changed in ([record, record], [{**record, "address": 42}], [False]):
            with self.assertRaisesRegex(ValueError, "delta"):
                decoder.decode({"delta_from": 0, "changed": changed}, 1)
        with self.assertRaisesRegex(ValueError, "delta base"):
            decoder.decode({"delta_from": 2, "changed": []}, 1)

    def test_cached_comparison_is_identical_including_errors_and_unknowns(self):
        encoder, decoder = SlotDeltaEncoder(), SlotDeltaDecoder()
        mem = bytearray(0x8000)
        mem[0xd600 - 0xc000] = 1
        native = native_object_slots(mem, compact=True)
        native_encoder, native_decoder = SlotDeltaEncoder(), SlotDeltaDecoder()
        cache = SlotComparisonCache()
        for index, slots in enumerate(self.states()):
            n = native_decoder.decode(native_encoder.encode(native, index), index)
            c = decoder.decode(encoder.encode(slots, index), index)
            a, b = {"object_slots": n}, {"object_slots": c}
            self.assertEqual(compare_slots(a, b, index), compare_slots(a, b, index, cache=cache))
        malformed = copy.deepcopy(native)
        malformed["enemy"].pop()
        with self.assertRaisesRegex(ValueError, "incomplete enemy"):
            compare_slots({"object_slots": malformed}, {"object_slots": None}, 8, cache=cache)

    def test_slot_cache_reuses_only_unchanged_pairs_inside_changed_pool(self):
        mem = bytearray(0x8000)
        first_address, second_address = 0xd080, 0xd180
        for address in (first_address, second_address):
            mem[address - 0xc000] = 1
            mem[address - 0xc000 + 1] = 9
        native = native_object_slots(mem, compact=True)
        clone = copy.deepcopy(native)
        # One occupied slot's payload remains unknown across adjacent changes.
        clone["enemy"][1]["fields"].pop("var33")
        native_decoder, clone_decoder = SlotDeltaDecoder(), SlotDeltaDecoder()
        cache = SlotComparisonCache(capture_coverage=True)

        def compare(n, c, update):
            a = {"object_slots": native_decoder.decode(n, update)}
            b = {"object_slots": clone_decoder.decode(c, update)}
            expected = compare_slots(a, b, update, cache=SlotComparisonCache(capture_coverage=True))
            self.assertEqual(expected, compare_slots(a, b, update, cache=cache))

        compare(native, clone, 0)
        unchanged = cache.slots["enemy"][1]
        previous = cache.slots["enemy"][0]
        changed_native = copy.deepcopy(native["enemy"][0])
        changed_native["fields"]["counter1"] = 4
        changed_clone = copy.deepcopy(clone["enemy"][0])
        changed_clone["fields"]["counter1"] = 4
        compare({"delta_from": 0, "changed": [changed_native]},
                {"delta_from": 0, "changed": [changed_clone]}, 1)
        self.assertIs(cache.slots["enemy"][1], unchanged)
        self.assertIsNot(cache.slots["enemy"][0], previous)

        # A new owner at the same address must recalculate exact field types,
        # unknowns and coverage; a null phase resets the clone delta base.
        compare({"delta_from": 1, "changed": []}, None, 2)
        new_clone = copy.deepcopy(clone)
        new_clone["enemy"][0]["fields"]["id"] = 99
        new_clone["enemy"][1]["fields"]["visible"] = 0
        compare({"delta_from": 2, "changed": []}, new_clone, 3)

    def test_streaming_reader_waits_for_complete_rows_and_gzip_trailer(self):
        slots = self.states()
        encoder = SlotDeltaEncoder()
        complete = threading.Event()
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "trace.jsonl.gz"
            def produce():
                try:
                    with gzip.open(path, "wt", encoding="utf-8", compresslevel=1) as file:
                        for index, value in enumerate(slots):
                            row = {"update": index, "held": 0, "pressed": 0,
                                   "state": {"object_slots": encoder.encode(value, index)}}
                            payload = json.dumps(row) + "\n"
                            midpoint = len(payload) // 2
                            file.write(payload[:midpoint])
                            file.flush()
                            time.sleep(0.002)
                            file.write(payload[midpoint:])
                            file.flush()
                finally:
                    complete.set()
            writer = threading.Thread(target=produce)
            writer.start()
            try:
                streamed = list(read_streaming_updates(path, lambda: not complete.is_set()))
            finally:
                writer.join()
            self.assertEqual(streamed, list(read_updates(path)))
            damaged = Path(tmp) / "damaged.jsonl.gz"
            damaged.write_bytes(path.read_bytes()[:-3])
            with self.assertRaisesRegex(ValueError, "incomplete gzip"):
                list(read_streaming_updates(damaged, lambda: False))

    def test_delta_reader_preserves_strict_full_and_windowed_decoding(self):
        slots = self.states()
        encoder = SlotDeltaEncoder()
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "clone-updates.jsonl"
            with gzip.open(str(path) + ".gz", "wt", encoding="utf-8") as file:
                for index, value in enumerate(slots):
                    row = {"update": index, "held": 0, "pressed": 0,
                           "state": {"object_slots": encoder.encode(value, index)}}
                    file.write(json.dumps(row) + "\n")
            full = list(read_updates(path))
            self.assertTrue(all(exact(row["state"]["object_slots"], value)
                                for row, value in zip(full, slots)))
            self.assertEqual(full[3:], list(read_updates(path, start_index=3)))


if __name__ == "__main__":
    unittest.main()
