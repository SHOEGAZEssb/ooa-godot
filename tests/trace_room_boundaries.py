"""Call the original grounded dry-land boundary routine in both pinned ROMs."""

import argparse
from hashlib import md5, sha256
from importlib.metadata import version
from itertools import product
from pathlib import Path
import re
import tempfile

from pyboy import PyBoy

from trace_ground_walking import BASE, LINK, PINS


def trace(game, rom, symbols):
    labels = {name: int(address, 16) for address, name in re.findall(
        r"^[0-9a-f]{2}:([0-9a-f]{4}) (\S+)$", symbols, re.M)}
    routine = labels["screenTransitionState2"]
    code = [
        0xf3, 0x31, 0x10, 0xc1,       # di; ld sp,wMainStackTop
        0xaf, 0xe0, 0x40,             # LCD off
        0x3e, 1, 0xe0, 0x97,          # hRomBank = 1
        0xea, 0, 0x20,                # native transition bank
        0x3e, 1, 0xe0, 0x70,          # select WRAM bank 1
        0xcd, routine & 255, routine >> 8,
        0x18, 0xfe,
    ]
    emulator = PyBoy(str(rom), window="null", cgb=True,
                     sound_emulated=False, log_level="ERROR")
    memory = emulator.memory

    def write(name, value):
        memory[labels[name]] = value

    def start(_):
        emulator.register_file.PC = BASE

    def wait(limit):
        for _ in range(limit):
            emulator.tick(1, False)
            if emulator.register_file.PC == BASE + len(code) - 2:
                return
        raise RuntimeError(f"{game}: native room boundary routine did not return")

    def sample(x, y, angle, delay, room, flags):
        memory[1, LINK] = 0 if flags & 2 else 1
        memory[1, LINK + 0x2d] = 1 if flags & 8 else 0
        memory[1, LINK + 10:LINK + 14] = [0x53, y, 0xa6, x]
        write("wDisableScreenTransitions", int(bool(flags & 4)))
        write("wTilesetFlags", flags & 1)
        write("wActiveRoom", room)
        write("wLinkAngle", angle)
        write("wScreenTransitionDelay", delay)
        write("wScreenTransitionDirection", 0x7f)
        write("wScreenTransitionState", 2)
        write("wScrollMode", 1)
        emulator.register_file.PC = BASE
        wait(1)
        return bytes(memory[1, LINK + 10:LINK + 14]) + bytes(memory[labels[name]] for name in (
            "wScreenTransitionDelay", "wScreenTransitionDirection", "wScreenTransitionState", "wScrollMode"))

    try:
        emulator.set_emulation_speed(0)
        memory[BASE:BASE + len(code)] = code
        emulator.hook_register(0, 0x100, start, None)
        wait(120)
        write("wLinkObjectIndex", 0xd0)
        write("wLinkInAir", 0)
        write("wcc92", 0)
        memory[1, LINK + 1] = 0
        memory[1, 0xd101] = 0  # w1Companion.id
        layout = labels["wRoomLayout"]
        memory[layout:layout + 192] = [0] * 192   # dry, flat tile fixture
        table = labels["initializeRoomBoundaryAndLoadAnimations@data_406d"]
        results = bytearray()
        for row in (table + 4, table):
            right, bottom = memory[1, row + 2:row + 4]
            write("wScreenTransitionBoundaryX", right)
            write("wScreenTransitionBoundaryY", bottom)
            for x, y, angle, delay, room, flags in product(
                    (5, 6, 80, right, right + 1), (5, 6, 64, bottom, bottom + 1),
                    (0, 4, 8, 12, 16, 20, 24, 28, 255), (0, 1, 2),
                    (0x30, 0x38, 0x3d, 0xd8), (0, 1, 3, 5, 9)):
                results.extend(sample(x, y, angle, delay, room, flags))
        print(f"{game} boundary {len(results) // 8} {sha256(results).hexdigest()}")
    finally:
        emulator.stop(save=False)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ages", type=Path)
    parser.add_argument("seasons", type=Path)
    args = parser.parse_args()
    if version("pyboy") != "2.9.0":
        raise RuntimeError("Install the pinned PyBoy 2.9.0 dependency.")

    with tempfile.TemporaryDirectory() as work:
        for game, reference in (("ages", args.ages), ("seasons", args.seasons)):
            data = reference.read_bytes()
            if len(data) != 0x100000 or md5(data, usedforsecurity=False).hexdigest() != PINS[game]:
                raise ValueError(f"{game}: ROM does not match the pinned build")
            rom = Path(work) / (game + ".gbc")
            rom.write_bytes(data)
            trace(game, rom, reference.with_suffix(".sym").read_text(encoding="utf-8"))


if __name__ == "__main__":
    main()
