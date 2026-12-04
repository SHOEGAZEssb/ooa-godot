"""Verify the entry/exit audio cues in both original full-screen opening illustrations."""
import argparse
from hashlib import md5
from pathlib import Path

from native_lookup import PINS
from native_startup import NativeStartup
from trace_camp_conversations import verify as camp
from trace_meadow_conversations import verify as meadow


def verify(game, rom, core):
    if md5(rom.read_bytes(), usedforsecurity=False).hexdigest() != PINS[game]:
        raise ValueError("The ROM does not match the pinned build.")
    ages = game == "ages"
    tail_index = 0x1b5 if ages else 0x1b3
    with NativeStartup(core, rom) as native:
        # Reach the original first illustration with an actual new save and controller input.
        (meadow if ages else camp)(native)
        tail = native.state_sections("hram")["hram"][tail_index]
        seen = []
        for tick in range(1, 650):
            native.tick()
            next_tail = native.state_sections("hram")["hram"][tail_index]
            assert 0xa0 <= tail <= 0xaf and 0xa0 <= next_tail <= 0xaf, (game, tail, next_tail)
            ram = native.memory()
            while tail != next_tail:
                if ram[tail] == 0x55:
                    seen.append((tick, ram[0xc03]))
                tail = (tail + 1) & 0xaf
        assert seen == [(1, 1), (622 if ages else 623, 3)], (game, seen)
    print(f"{game}: native $55 at illustration input/exit: {seen}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("core", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, args.core)
