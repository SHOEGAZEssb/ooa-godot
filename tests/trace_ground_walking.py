"""Measure ordinary Link movement by calling native routines in both pinned ROMs."""

import argparse
from hashlib import md5, sha256
from importlib.metadata import version
from pathlib import Path
import re
import tempfile

from pyboy import PyBoy

PINS = {
    "ages": "c4639cc61c049e5a085526bb6cac03bb",
    "seasons": "d109f98637a19c57af16c5e5396a8d51",
}
BASE = 0xc2c0  # unused thread state area in this isolated call
LINK = 0xd000  # bank-1 Link special object record


def trace(game, rom, symbols):
    labels = {name: int(address, 16) for address, name in re.findall(
        r"^[0-9a-f]{2}:([0-9a-f]{4}) (\S+)$", symbols, re.M)}

    def call(name):
        address = labels[name]
        return [0xcd, address & 255, address >> 8]

    def driver(scan_collision):
        code = [
            0xf3, 0x31, 0x10, 0xc1,       # di; ld sp,wMainStackTop
            0xaf, 0xe0, 0x40,             # LCD off
            0x3e, 5, 0xe0, 0x97,          # hRomBank = 5
            0xea, 0, 0x20,                # select native Link bank 5
            0x3e, 1, 0xe0, 0x70,          # select WRAM bank 1
        ]
        if scan_collision:
            code += [0x16, 0xd0] + call("specialObjectUpdateAdjacentWallsBitset")
        code += [0x16, 0xd0] + call("updateLinkSpeed_standard")
        code += [0x16, 0xd0] + call("specialObjectUpdatePosition")
        return code + [0x18, 0xfe]         # idle after both calls return

    emulator = PyBoy(str(rom), window="null", cgb=True,
                     sound_emulated=False, log_level="ERROR")
    memory = emulator.memory

    def start(_):
        emulator.register_file.PC = BASE

    def wait_for_return(code, limit):
        for _ in range(limit):
            emulator.tick(1, False)
            if emulator.register_file.PC == BASE + len(code) - 2:
                return
        raise RuntimeError(f"{game}: native walk driver did not return")

    def step(code, angle):
        memory[1, LINK + 9] = angle
        emulator.register_file.PC = BASE
        wait_for_return(code, 1)
        return bytes(memory[1, LINK + 10:LINK + 14]) + bytes([emulator.register_file.A])

    try:
        emulator.set_emulation_speed(0)
        code = driver(False)
        memory[BASE:BASE + len(code)] = code
        emulator.hook_register(0, 0x100, start, None)
        wait_for_return(code, 120)
        vectors = bytearray()
        for angle in [*range(32), 255]:
            for walls in range(256):
                memory[1, LINK + 10:LINK + 14] = [192, 47, 128, 63]  # Y 47.c0, X 63.80
                memory[1, LINK + 0x33] = walls
                vectors.extend(step(code, angle))
        if memory[1, LINK + 0x10] != 0x28:
            raise RuntimeError(f"{game}: expected normal native walking speed")

        # A synthetic ordinary wall fixture. The actual ROM samples the four
        # collision quadrants at each of its eight adjacent probe positions.
        code = driver(True)
        memory[BASE:BASE + len(code)] = code
        wall = bytearray(192)
        wall[0x24] = wall[0x34] = 15
        collisions = labels["wRoomCollisions"]
        memory[collisions:collisions + len(wall)] = list(wall)
        memory[1, LINK + 10:LINK + 14] = [192, 47, 128, 59]
        sequence = bytearray()
        for angle in [8] * 8 + [255] + [24] * 3 + [4] * 4:
            sequence.extend(step(code, angle))
            sequence.append(memory[1, LINK + 0x33])
        print(f"{game} masks {sha256(vectors).hexdigest()}")
        print(f"{game} wall  {sha256(sequence).hexdigest()}")
        print(f"{game} wall trace {sequence.hex()}")
        # Vary solid quadrants independently of angle filtering.
        quadrants = [(i * 73 ^ (i >> 1) ^ (i >> 3)) & 15 for i in range(192)]
        memory[collisions:collisions + len(quadrants)] = quadrants
        scans = bytearray()
        for y in range(24, 97, 3):
            for x in range(16, 145, 3):
                memory[1, LINK + 10:LINK + 14] = [0, y, 0, x]
                step(code, 255)
                scans.append(memory[1, LINK + 0x33])
        print(f"{game} scans {sha256(scans).hexdigest()}")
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
