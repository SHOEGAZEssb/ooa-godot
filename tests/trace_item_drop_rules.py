"""Call the native item-drop roll and compare the selected item and RNG state."""

import argparse
from hashlib import md5, sha256
from importlib.metadata import version
from itertools import product
from pathlib import Path
import re
import tempfile

from pyboy import PyBoy

from trace_ground_walking import BASE, PINS


def trace(game, rom, symbols):
    labels = {name: int(address, 16) for address, name in re.findall(
        r"^[0-9a-f]{2}:([0-9a-f]{4}) (\S+)$", symbols, re.M)}
    labels.update({name: int(address, 16) for address, name in re.findall(
        r"^0000([0-9a-f]{4}) (\S+)$", symbols, re.M)})
    routine = labels["decideItemDrop"]
    source, result, program = BASE + 5, BASE + 6, BASE + 16
    code = [
        0xf3, 0x31, 0x10, 0xc1,
        0xaf, 0xe0, 0x40,               # LCD off
        0x3e, 1, 0xe0, 0x97, 0xea, 0, 0x20,
        0x3e, 1, 0xe0, 0x70,            # WRAM bank 1
        0x16, 0xd0,                     # item-producing enemy destruction part
        0x3e, 0xc0, 0xe0, labels["hActiveObjectType"] & 255,
        0xfa, source & 255, source >> 8,
        0xcd, routine & 255, routine >> 8,
        0xea, result & 255, result >> 8,
        0x18, 0xfe,
    ]
    emulator = PyBoy(str(rom), window="null", cgb=True,
                     sound_emulated=False, log_level="ERROR")
    memory = emulator.memory

    def write(name, value):
        memory[labels[name]] = value

    def wait(limit):
        for _ in range(limit):
            emulator.tick(1, False)
            if emulator.register_file.PC == program + len(code) - 2:
                return
        raise RuntimeError(f"{game}: native drop routine did not return")

    try:
        emulator.set_emulation_speed(0)
        memory[program:program + len(code)] = code
        emulator.hook_register(0, 0x100, lambda _: setattr(emulator.register_file, "PC", program), None)
        wait(120)
        output = bytearray()
        for gear, minimap, ordinal, trial in product(range(2), range(2), range(0x90), range(64)):
            if ordinal == 0x80:
                continue                # native source zero means enemy, not terrain
            write("wMinimapGroup", minimap)
            write("wc608", 0xff)         # normal always-available drop family
            treasure = labels["wObtainedTreasureFlags"]
            memory[treasure] = 8 if gear else 0
            memory[treasure + 4] = 0xff if gear else 0
            state = (trial * 0x3c6d + ordinal * 0xa13 + 0x100) & 0xffff
            write("hRng1", state & 255)
            write("hRng2", state >> 8)
            memory[1, 0xd0c2] = ordinal if ordinal < 0x80 else 0
            memory[source] = 0 if ordinal < 0x80 else ordinal & 0x7f
            emulator.register_file.PC = program
            wait(1)
            output.extend((memory[result], memory[labels["hRng1"]], memory[labels["hRng2"]]))
        print(f"{game} drop rules {len(output)//3} {sha256(output).hexdigest()}")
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
