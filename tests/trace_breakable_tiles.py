"""Trace the original breakable-tile query in both pinned ROMs."""

import argparse
from hashlib import md5, sha256
from importlib.metadata import version
from itertools import product
from pathlib import Path
import tempfile
import re

from pyboy import PyBoy

from trace_ground_walking import BASE, PINS


def trace(game, rom, symbols):
    labels = {name: (int(bank, 16), int(address, 16)) for bank, address, name in re.findall(
        r"^([0-9a-f]{2}):([0-9a-f]{4}) (\S+)$", symbols, re.M)}
    bank, routine = labels["tryToBreakTile"]
    active = labels["wActiveCollisions"][1]
    cell = labels["wRoomLayout"][1] + 0x22
    source = BASE + 5
    output = BASE + 6
    program = BASE + 16
    code = [
        0xf3, 0x31, 0x10, 0xc1,       # disable interrupts; set stack
        0xaf, 0xe0, 0x40,             # LCD off
        0x3e, bank or 1, 0xe0, 0x97, 0xea, 0, 0x20,
        0x3e, 1, 0xe0, 0x70,          # WRAM bank 1
        0x01, 0x28, 0x28,             # BC = center of metatile $22
        0xfa, source & 255, source >> 8,
        0xcd, routine & 255, routine >> 8,
        0x3e, 0, 0xce, 0,             # turn the returned carry into a byte
        0xea, output & 255, output >> 8,
        0x18, 0xfe,
    ]
    emulator = PyBoy(str(rom), window="null", cgb=True,
                     sound_emulated=False, log_level="ERROR")
    memory = emulator.memory

    def wait(limit):
        for _ in range(limit):
            emulator.tick(1, False)
            if emulator.register_file.PC == program + len(code) - 2:
                return
        raise RuntimeError(f"{game}: native tile query did not return")

    try:
        emulator.set_emulation_speed(0)
        memory[program:program + len(code)] = code
        emulator.hook_register(0, 0x100, lambda _: setattr(emulator.register_file, "PC", program), None)
        wait(120)
        rows = bytearray()
        for profile, tile, operation in product(range(6), range(256), range(20)):
            memory[active] = profile
            memory[cell] = tile
            memory[source] = 0x80 | operation
            emulator.register_file.PC = program
            wait(1)
            if memory[cell] != tile:
                raise RuntimeError(f"{game}: non-destructive probe changed profile {profile} tile {tile:02x}")
            rows.append(memory[output])
        print(f"{game} breakable tiles {len(rows)} {sha256(rows).hexdigest()}")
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
