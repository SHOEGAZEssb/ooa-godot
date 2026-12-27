#!/usr/bin/env python3
"""Demand-driven Gambatte reference for interactive playback, with no capture files."""
import argparse
import base64
import hashlib
import json
from pathlib import Path
import sys

from game_state import differences, rng_differences, validate_dialogue_position
from native import (Gambatte, ROM_HASHES, UPDATE_MARKERS, RETURN_MARKERS, UpdateTrace,
                    capture, read_movie)
from slot_state import SlotComparisonCache, compare_slots
from timeline import picture_plan_rows
from ui_state import ui_differences

MAX_UPDATES_PER_PAINT = 256


class StopPlayback(Exception):
    pass


class LiveComparison:
    def __init__(self):
        self.cache = SlotComparisonCache()
        self.compared = self.mismatched_updates = 0
        self.first_difference = None
        self.slot_counts = {"match": 0, "difference": 0, "unknown": 0}

    def compare(self, native, clone, held, pressed):
        index = native["update"]
        if index != self.compared:
            raise ValueError(f"Expected comparison entry {self.compared}, got {index}")
        gameplay = differences(native["gameplay"], clone["gameplay"], index)
        for side, snapshot in (("ROM", native), ("clone", clone)):
            if "prologue_dialogue_open" not in snapshot or not (snapshot["prologue_dialogue_open"] is None
                    or type(snapshot["prologue_dialogue_open"]) is bool):
                raise ValueError(f"{side}: invalid prologue state at update {index}")
            validate_dialogue_position(snapshot, side, index, "prologue_")
        prologue = {field: {"native": native[field], "clone": clone[field]}
                    for field in ("prologue_dialogue_open", "prologue_dialogue_position")
                    if native[field] != clone[field]}
        rng = rng_differences(native, clone, index)
        hud, content = ui_differences(native, clone, index)
        slots = compare_slots(native, clone, index, cache=self.cache)
        categories = [name for name, different in (
            ("input", (held, pressed) != (native["held"], native["pressed"])),
            ("gameplay", gameplay), ("prologue", prologue), ("RNG", rng),
            ("HUD", hud), ("text", content), ("slots", slots["differences"])) if different]
        if categories:
            self.mismatched_updates += 1
            if self.first_difference is None:
                detail = dict(gameplay=gameplay, prologue=prologue, rng=rng, hud=hud, text=content,
                              slots=slots["differences"][:1])
                if "input" in categories:
                    detail["input"] = {"native": [native["held"], native["pressed"]], "clone": [held, pressed]}
                self.first_difference = {"update": index, "categories": categories,
                                         "detail": {key: value for key, value in detail.items() if value}}
        self.compared += 1
        for key in self.slot_counts:
            self.slot_counts[key] += slots["slots"][key]
        return dict(kind="compared", update=index, compared=self.compared,
                    mismatched_updates=self.mismatched_updates, first_difference=self.first_difference,
                    slots=slots["slots"], total_slots=self.slot_counts)


class LiveTransport:
    """One paint in flight. A request is required before the emulator can advance."""
    def __init__(self, source, target):
        self.source, self.target = source, target
        self.pending = []
        self.rgb = None
        self.comparison = LiveComparison()

    def send(self, message):
        self.target.write(json.dumps(message, separators=(",", ":")) + "\n")
        self.target.flush()

    def request(self, due):
        matched = 0
        while True:
            line = self.source.readline()
            if not line:
                raise StopPlayback
            message = json.loads(line)
            if message["op"] == "close":
                raise StopPlayback
            if message["op"] == "next":
                if matched != len(due):
                    raise ValueError("Next paint requested before comparing every native update")
                return
            if (message["op"] != "compare" or matched >= len(due)
                    or message["update"] != due[matched]["update"]):
                raise ValueError("Out-of-order live comparison request")
            self.send(self.comparison.compare(due[matched], message["state"], message["held"], message["pressed"]))
            matched += 1

    def update(self, line):
        self.pending.append(json.loads(line))
        if len(self.pending) > MAX_UPDATES_PER_PAINT:
            raise ValueError("Native updates exceeded bounded LCD interval")

    def pixels(self, rgb):
        self.rgb = base64.b64encode(rgb).decode("ascii")

    def picture(self, line):
        picture = json.loads(line)
        due, self.pending = self.pending, []
        if picture["update_count"] != self.comparison.compared + len(due):
            raise ValueError("Native paint update count does not match pending entries")
        self.send(dict(kind="paint", picture=picture, rgb=self.rgb, updates=due,
                       rows=picture_plan_rows(picture, due)))
        self.rgb = None
        # capture() handles a same-sample marker *after* this callback returns.
        self.request(due)

    def finish(self, result):
        if self.pending:
            due, self.pending = self.pending, []
            self.send(dict(kind="tail", updates=due,
                rows=[f"{row['held']}\t{row['pressed']}\t1\t0" for row in due]))
            self.request(due)
        self.send(dict(kind="end", result=result))


class Sink:
    def __init__(self, write):
        self.write = write


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game", choices=ROM_HASHES, required=True)
    for key in ("rom", "core", "movie"):
        parser.add_argument("--" + key, type=Path, required=True)
    boot = parser.add_mutually_exclusive_group(required=True)
    boot.add_argument("--bios", type=Path)
    boot.add_argument("--experimental-no-bios", action="store_true")
    parser.add_argument("--frames", type=int, required=True)
    args = parser.parse_args()
    transport = LiveTransport(sys.stdin, sys.stdout)
    try:
        if args.frames < 0:
            raise ValueError("frames must be nonnegative")
        rom = args.rom.read_bytes()
        if hashlib.sha256(rom).hexdigest() not in ROM_HASHES[args.game]:
            raise ValueError(f"Unsupported clean US {args.game} ROM")
        events, _ = read_movie(args.movie)
        markers, returns = UPDATE_MARKERS[args.game], RETURN_MARKERS[args.game]
        transport.request([])
        with Gambatte(args.core, rom, args.bios, (*markers, *returns)) as core:
            result = capture(core, events, args.frames, Sink(transport.pixels), Sink(transport.picture),
                Sink(lambda _: None), group_address=0xCC2D if args.game == "ages" else 0xCC49,
                updates=UpdateTrace(Sink(transport.update), markers, returns, game=args.game, object_slots=True))
        transport.finish(result)
    except (StopPlayback, BrokenPipeError):
        return 0
    except Exception as error:
        transport.send(dict(kind="error", message=str(error)))
        return 2
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
