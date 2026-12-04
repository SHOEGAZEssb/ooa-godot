"""Trace an ordinary native heart part on stable floor in both ROMs."""

import argparse
from hashlib import md5, sha256
from importlib.metadata import version
from pathlib import Path
import re
import tempfile

from pyboy import PyBoy

from trace_ground_walking import BASE, LINK, PINS


def trace(game, rom, symbols, overlap, slot):
    labels = {name: (int(bank, 16), int(address, 16)) for bank, address, name in re.findall(
        r"^([0-9a-f]{2}):([0-9a-f]{4}) (\S+)$", symbols, re.M)}
    emulator = PyBoy(str(rom), window="null", cgb=True,
                     sound_emulated=False, log_level="ERROR")
    memory = emulator.memory

    def write(name, value):
        memory[labels[name][1]] = value

    def run(*routines, boot=False):
        code = [
            0xf3, 0x31, 0x10, 0xc1,       # di; ld sp,wMainStackTop
            0xaf, 0xe0, 0x40,             # LCD off
            0x3e, 1, 0xe0, 0x70,          # WRAM bank 1
        ]
        for routine, arg in routines:
            bank, address = labels[routine]
            code.extend((0x3e, bank or 1, 0xe0, 0x97, 0xea, 0, 0x20, 0x3e, arg,
                         0xcd, address & 255, address >> 8))
        code.extend((0x18, 0xfe))
        memory[BASE:BASE + len(code)] = code
        if boot:
            def start(_):
                write("wActiveRoom", 0x63 if game == "ages" else 0x1d)
                write("wLoadedTilesetLayout", 0xff)
                write("wLinkObjectIndex", 0xd0)
                emulator.register_file.PC = BASE
            emulator.hook_register(0, 0x100, start, None)
        else:
            emulator.register_file.PC = BASE
        for _ in range(120):
            emulator.tick(1, False)
            if emulator.register_file.PC == BASE + len(code) - 2:
                return
        raise RuntimeError(f"{game}: native part routine did not return")

    try:
        emulator.set_emulation_speed(0)
        run(("loadScreenMusicAndSetRoomPack", 0), ("loadTilesetData", 0),
            ("loadTilesetAndRoomLayout", 0), ("loadRoomCollisions", 0), ("loadCommonGraphics", 0), boot=True)
        position = (0x78, 0x48) if game == "ages" else (0x68, 0x58)
        x, y = position
        for offset, value in ((0, 1), (4, 1), (11, y), (13, x if overlap else x - 0x20),
                              (0x24, 0x80), (0x26, 6), (0x27, 6)):
            memory[1, LINK + offset] = value
        write("wLinkHealth", 4)
        write("wLinkMaxHealth", 12)
        write("wActiveRing", 0xff)
        write("wScrollMode", 1)
        part = 0xd0c0 + slot * 0x100
        memory[1, part:part + 0x40] = [0] * 0x40
        memory[1, part:part + 3] = [1, 1, 1]   # enabled, PART_ITEM_DROP, ITEM_DROP_HEART
        memory[1, part + 11] = y
        memory[1, part + 13] = x
        rows = bytearray()
        for tick in range(1, 560):
            write("wFrameCounter", tick & 255)
            run(("updateParts", 0))
            data = bytes(memory[1, part:part + 0x40])
            row = bytes(data[i] for i in (0, 4, 6, 14, 15, 20, 21, 0x1a, 0x24, 0x26, 0x27))
            row += bytes((memory[labels["wLinkHealth"][1]],))
            rows += row
            if tick <= 50 or not data[0]:
                print(f"{tick:03d} {row.hex()}")
            if not data[0]:
                break
        print(f"{game} heart part slot {slot} ({'pickup' if overlap else 'expiry'}) {tick} {sha256(rows).hexdigest()}")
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
            symbols = reference.with_suffix(".sym").read_text(encoding="utf-8")
            for slot in (0, 1):
                for overlap in (False, True):
                    trace(game, rom, symbols, overlap, slot)


if __name__ == "__main__":
    main()
