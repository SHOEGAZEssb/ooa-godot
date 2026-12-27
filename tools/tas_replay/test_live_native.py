import base64
import io
import json
import unittest
from unittest.mock import Mock

from live_native import LiveComparison, LiveTransport, Sink, StopPlayback
from native import capture, UpdateTrace, native_object_slots
from test_native import FakeClockCore, frame
from timeline import Timeline, write_capture_plan
from ui_state import HUD_ABSENT


def data(index, **changes):
    return dict(update=index, held=0, pressed=0, gameplay=None,
                prologue_dialogue_open=None, prologue_dialogue_position=None,
                rng={"h_rng1": 0, "h_rng2": 0}, hud=HUD_ABSENT, text_content=None,
                object_slots=native_object_slots(bytes(0x8000))) | changes


def command(op, **fields):
    return json.dumps(dict(op=op, **fields)) + "\n"


class LiveNativeTests(unittest.TestCase):
    def test_paint_protocol_keeps_same_sample_marker_and_raw_continuation(self):
        def core():
            return FakeClockCore([
                (frame(0, 0), [], 1, 10, -1),
                (frame(1, 1), [], None, 70, 70),
                (frame(1, 1, 16, 8, lcdc=0), [], None, 40, 40),
                (frame(1, 1, 8, 8), [8], 1, 11, -1),
                (frame(1, 1, 8, 0), [], 2, 20, 20),
                (frame(1, 1), [], 2, 10, -1),
                (frame(1, 1), [], None, 40, 40),
            ])
        pixels, trace, inputs, updates = io.BytesIO(), io.StringIO(), io.StringIO(), io.StringIO()
        markers = {1: "intro", 2: "file_select"}
        capture(core(), [(1000, 0)], 4, pixels, trace, inputs, updates=UpdateTrace(updates, markers))
        reference_rows = [json.loads(row) for row in trace.getvalue().splitlines()]
        entries = [json.loads(row) for row in updates.getvalue().splitlines()]
        plan = io.StringIO()
        write_capture_plan(reference_rows, Timeline(entries), plan)
        requests = command("next")
        previous = 0
        for picture in reference_rows:
            for i in range(previous, picture["update_count"]):
                requests += command("compare", update=i, state={}, held=entries[i]["held"], pressed=entries[i]["pressed"])
            requests += command("next")
            previous = picture["update_count"]
        target = io.StringIO()
        transport = LiveTransport(io.StringIO(requests), target)
        transport.comparison = Mock()
        def compared(native, *_):
            transport.comparison.compared += 1
            return dict(kind="compared", update=native["update"])
        transport.comparison.compared = 0
        transport.comparison.compare.side_effect = compared
        transport.request([])
        result = capture(core(), [(1000, 0)], 4, Sink(transport.pixels), Sink(transport.picture),
                         Sink(lambda _: None), updates=UpdateTrace(Sink(transport.update), markers))
        transport.finish(result)
        output = [json.loads(line) for line in target.getvalue().splitlines()]
        paints = [row for row in output if row["kind"] == "paint"]
        self.assertEqual([row["picture"] for row in paints], reference_rows)
        self.assertEqual([entry for row in paints for entry in row["updates"]], entries)
        self.assertEqual(b"".join(base64.b64decode(row["rgb"]) for row in paints), pixels.getvalue())
        self.assertEqual([line for row in paints for line in row["rows"]], plan.getvalue().splitlines())
        self.assertEqual(paints[1]["rows"], ["16\t8\t0\t1"])
        self.assertEqual(len(paints[-1]["updates"]), 2)
        self.assertEqual(output[-1]["kind"], "end")

    def test_next_refused_while_an_update_is_uncompared(self):
        transport = LiveTransport(io.StringIO(command("next")), io.StringIO())
        with self.assertRaisesRegex(ValueError, "before comparing"):
            transport.request([data(0)])

    def test_close_releases_paused_producer(self):
        transport = LiveTransport(io.StringIO(command("close")), io.StringIO())
        with self.assertRaises(StopPlayback):
            transport.request([])

    def test_tail_updates_have_no_invented_paint(self):
        native = data(0)
        requests = command("compare", update=0, held=0, pressed=0, state=native) + command("next")
        target = io.StringIO()
        transport = LiveTransport(io.StringIO(requests), target)
        transport.pending = [native]
        transport.finish({"frames": 1})
        rows = [json.loads(line) for line in target.getvalue().splitlines()]
        self.assertEqual([r["kind"] for r in rows], ["tail", "compared", "end"])
        self.assertEqual(rows[0]["rows"], ["0\t0\t1\t0"])

    def test_every_entry_keeps_transient_rng_mismatch_and_unknown_slots(self):
        comparison = LiveComparison()
        first = data(0)
        clone = first | {"rng": {"h_rng1": 1, "h_rng2": 0}, "object_slots": None}
        a = comparison.compare(first, clone, 0, 0)
        b = comparison.compare(data(1), data(1), 0, 0)
        self.assertEqual(a["first_difference"], {"update": 0, "categories": ["RNG"],
            "detail": {"rng": {"h_rng1": {"native": 0, "clone": 1}}}})
        self.assertEqual(a["slots"]["unknown"], 64)
        self.assertEqual(b["compared"], 2)
        self.assertEqual(b["mismatched_updates"], 1)
        self.assertEqual(b["first_difference"], a["first_difference"])
        self.assertEqual(b["total_slots"], {"match": 64, "difference": 0, "unknown": 64})


if __name__ == "__main__":
    unittest.main()
