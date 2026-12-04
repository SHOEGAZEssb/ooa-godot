"""Verify cues on the original cold-boot new-file and text-speed route."""
import argparse
from hashlib import md5
from pathlib import Path

from native_lookup import PINS
from native_startup import NativeStartup


# Real controller events on a blank save: slot arrows, new game, name editing,
# Start to OK, save, reopen, choose text speed, and launch the new file.
ACTIONS = {
    5200: ("start", b"\x56\xfa"), 5265: ("down", b"\x84"), 5280: ("up", b"\x84"),
    5300: ("a", b"\x56"), 5320: ("down", b"\x84"), 5330: ("up", b"\x84"),
    5350: ("a", b"\x56"), 5370: ("right", b"\x84"), 5380: ("a", b"\x56"),
    5393: ("down", b"\x84"), 5410: ("a", b"\x56"), 5430: ("b", b"\x50"),
    5450: ("start", b"\x56"), 5470: ("a", b"\x56"), 5540: ("a", b"\x56"),
    5570: ("right", b"\x84"), 5600: ("left", b"\x84"), 5650: ("a", b"\x56"),
}

# Real move, confirm, and backspace presses; each takes over square 1 only.
EFFECT_PRIORITIES = {5265: 1, 5300: 1, 5430: 10}



def verify(game, rom, core):
    if md5(rom.read_bytes(), usedforsecurity=False).hexdigest() != PINS[game]:
        raise ValueError("The ROM does not match the pinned build.")
    tail_index = 0x1b5 if game == "ages" else 0x1b3
    with NativeStartup(core, rom) as native:
        for _ in range(5199):
            native.tick()
        tail = native.state_sections("hram")["hram"][tail_index]
        for tick in range(5200, 5651):
            action = ACTIONS.get(tick)
            native.tick(*((action[0],) if action else ()))
            ram = native.memory()
            next_tail = native.state_sections("hram")["hram"][tail_index]
            assert 0xa0 <= tail <= 0xaf and 0xa0 <= next_tail <= 0xaf
            new = bytearray()
            while tail != next_tail:
                new.append(ram[tail])
                tail = (tail + 1) & 0xaf
            expected = action[1] if action else b"\x11" if tick == 5237 else b""
            assert new == expected, (game, tick, action, new.hex())
            if tick in EFFECT_PRIORITIES:
                owners = tuple(ram[0x6d + slot] for slot in (2, 3, 5, 7))
                assert owners == (EFFECT_PRIORITIES[tick], 0, 0, 0), (game, tick, owners)
        assert (ram[0xbb3], ram[0xbb4]) == (1, 3), (game, "launch fade did not start")
    print(f"{game}: original file route matches all {len(ACTIONS)} controller cue frames and square-channel priority")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("core", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, args.core)
