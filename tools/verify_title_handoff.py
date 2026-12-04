"""Measure title confirmation against the original palette and audio driver."""
import argparse
from hashlib import md5
from pathlib import Path

from native_lookup import PINS
from native_startup import NativeStartup


def verify(game, rom, core):
    if md5(rom.read_bytes(), usedforsecurity=False).hexdigest() != PINS[game]:
        raise ValueError("The ROM does not match the pinned build.")
    tail_index = 0x1b5 if game == "ages" else 0x1b3
    with NativeStartup(core, rom) as native:
        for _ in range(5199):
            native.tick()
        tail = native.state_sections("hram")["hram"][tail_index]
        for update in range(38):
            native.tick(*(("start",) if update == 0 else ()))
            ram = native.memory()
            next_tail = native.state_sections("hram")["hram"][tail_index]
            assert 0xa0 <= tail <= 0xaf and 0xa0 <= next_tail <= 0xaf
            new = []
            while tail != next_tail:
                new.append(ram[tail])
                tail = (tail + 1) & 0xaf
            expected = [0x56, 0xfa] if update == 0 else [0x11] if update == 37 else []
            assert new == expected, (game, update, new)
            level = 7 if update == 37 else 7 - (update + 2) // 8
            assert ram[0x024] == 0x11 * level, (game, update, ram[0x024])
            assert ram[0x2ff] == (update + 1 if update < 31 else 0), (game, update, ram[0x2ff])
        assert ram[0xbb3] == 1, (game, "original file menu did not start")
    print(f"{game}: native title confirmation, palette ramp, stepped audio, and file menu at update 37")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("core", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, args.core)
