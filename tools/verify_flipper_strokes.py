"""Measure ordinary flipper strokes and the Swimmer's Ring in both pinned US ROMs."""

import argparse
from pathlib import Path
import struct

from native_lookup import NativeLookup, PINS
from verify_flipper_diving import setup, step, save


def verify(game, rom):
    cases = (
        (0xff, {8, 24, 25, 26, 38, 61}, set()),
        (0xff, {24, 60}, {24, 40}),
        (0x15, {24}, set()),
        (0x15, set(), set()),
    )
    records = bytearray(b"ORZU\x01" + bytes((1 if game == "ages" else 2, len(cases))))
    for ring, a_buttons, b_buttons in cases:
        with NativeLookup(game, rom, PINS[game]) as native:
            setup(native, game)
            native.write("wActiveRing", ring)
            memories = native.labels
            records.extend(struct.pack("<BH", ring, 100))
            previous = 0
            started = []
            stage_before = 0
            for tick in range(1, 101):
                keys = (16 if tick <= 32 else 0) | (1 if tick in a_buttons else 0) | (2 if tick in b_buttons else 0)
                state = step(native, tick, keys, previous)
                previous = keys
                phase = native.memory[1, memories["w1Link.var35"][1]] if state & 0x0f == 3 else 0
                speed = native.memory[1, memories["w1Link.speed"][1]]
                if phase == 1 and stage_before == 0:
                    started.append(tick)
                stage_before = phase
                records.extend(bytes((keys, state & 0x83, phase, speed)) + bytes(native.memory[1, 0xd00a:0xd00e]))
            assert started == ([24, 61] if 61 in a_buttons else [24, 60] if 60 in a_buttons else [24] if a_buttons else []), (
                game, ring, started)
            print(f"{game}: ring=${ring:02x}, accepted A strokes {started}")
    return records


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--trace", type=Path)
    args = parser.parse_args()
    records = verify(args.game, args.rom)
    if args.trace is not None:
        save(args.trace, records)
