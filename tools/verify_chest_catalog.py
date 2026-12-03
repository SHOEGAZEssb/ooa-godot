"""Run native chest lookup for every logical room, plus its treasure descriptor."""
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
PROGRAM = 0xc2c0
RESULT = 0xc2b0
ACTOR = 0xd240


def verify(name, source):
    rom = source.read_bytes()
    if md5(rom, usedforsecurity=False).hexdigest() != PINS[name]:
        raise ValueError(f"{name}: ROM does not match the pinned build.")
    symbols = source.with_suffix(".sym").read_text(encoding="utf-8")
    labels = {symbol: (int(bank, 16), int(address, 16)) for bank, address, symbol in re.findall(
        r"^([0-9a-f]{2}):([0-9a-f]{4}) (\S+)$", symbols, re.M)}

    with tempfile.TemporaryDirectory() as work:
        path = Path(work) / (name + ".gbc")
        path.write_bytes(rom)
        emulator = PyBoy(str(path), window="null", cgb=True, sound_emulated=False, log_level="ERROR")
        emulator.set_emulation_speed(0)
        memory = emulator.memory

        def run(label, suffix=(), boot=False):
            bank, address = labels[label]
            code = [0xf3, 0x31, 0x10, 0xc1, 0xaf, 0xe0, 0x40, 0x3e, 1, 0xe0, 0x70]
            code.extend((0x3e, bank or 1, 0xe0, 0x97, 0xea, 0, 0x20, 0x16, ACTOR >> 8))
            code.extend((0xcd, address & 255, address >> 8, *suffix, 0x18, 0xfe))
            memory[PROGRAM:PROGRAM + len(code)] = code
            if boot:
                emulator.hook_register(0, 0x100, lambda _: setattr(emulator.register_file, "PC", PROGRAM), None)
            else:
                emulator.register_file.PC = PROGRAM
            for _ in range(120):
                emulator.tick(1, False)
                if emulator.register_file.PC == PROGRAM + len(code) - 2:
                    return
            raise RuntimeError(f"{name}: {label} did not return to the test harness.")

        def store_output(register_to_a, offset):
            return (register_to_a, 0xea, (RESULT + offset) & 255, (RESULT + offset) >> 8)

        # Save the function's E tile and BC treasure/subtype before this harness changes banks.
        lookup = (*store_output(0x7b, 0), *store_output(0x78, 1), *store_output(0x79, 2))
        trace = bytearray()
        try:
            run("getChestData", lookup, boot=True)
            for group in range(8):
                for room in range(256):
                    memory[labels["wActiveGroup"][1]] = group
                    memory[labels["wActiveRoom"][1]] = room
                    run("getChestData", lookup)
                    tile, treasure, subtype = memory[RESULT:RESULT + 3]
                    if tile == 0xff:
                        if (treasure, subtype) != (0x28, 0):
                            raise RuntimeError("Unexpected native missing-chest fallback.")
                        continue
                    memory[1, ACTOR + 2] = treasure
                    memory[1, ACTOR + 3] = subtype
                    run("interactionLoadTreasureData")
                    spawn, collect, flags, parameter, text = memory[1, ACTOR + 0x31:ACTOR + 0x36]
                    graphics = memory[1, ACTOR + 2]
                    trace.extend((room, group, tile, treasure, subtype, spawn << 4 | flags | collect,
                                  parameter, text, graphics))
        finally:
            emulator.stop(save=False)
    print(f"{name}: 2048 native lookups, {len(trace) // 9} chests, SHA-256 {sha256(trace).hexdigest()}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ages", type=Path)
    parser.add_argument("seasons", type=Path)
    args = parser.parse_args()
    if version("pyboy") != "2.9.0":
        raise RuntimeError("Install the pinned PyBoy 2.9.0 dependency.")
    for name in PINS:
        verify(name, getattr(args, name))
