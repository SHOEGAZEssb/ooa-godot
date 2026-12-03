"""Trace the native default Seasons $14 → $15 horizontal room scroll."""

import argparse
from hashlib import md5, sha256
from importlib.metadata import version
from pathlib import Path
import re
import tempfile

from pyboy import PyBoy

from trace_ground_walking import BASE, LINK, PINS


def trace(rom, symbols):
    labels = {name: int(address, 16) for address, name in re.findall(
        r"^[0-9a-f]{2}:([0-9a-f]{4}) (\S+)$", symbols, re.M)}
    emulator = PyBoy(str(rom), window="null", cgb=True,
                     sound_emulated=False, log_level="ERROR")
    memory = emulator.memory

    def read(name):
        return memory[labels[name]]

    def write(name, value):
        memory[labels[name]] = value

    def run(*routines, boot=False):
        code = [
            0xf3, 0x31, 0x10, 0xc1, 0xaf, 0xe0, 0x40,   # DI, stack, LCD off
            0x3e, 1, 0xe0, 0x97, 0xea, 0, 0x20,          # ROM bank 1
            0x3e, 1, 0xe0, 0x70,                        # WRAM bank 1
        ]
        for routine in routines:
            target = labels[routine]
            code.extend((0xcd, target & 255, target >> 8))
        code.extend((0x18, 0xfe))
        memory[BASE:BASE + len(code)] = code
        if boot:
            def start(_):
                write("wActiveRoom", 0x14)
                write("wLinkObjectIndex", 0xd0)
                emulator.register_file.PC = BASE
            emulator.hook_register(0, 0x100, start, None)
        else:
            emulator.register_file.PC = BASE
        for _ in range(120):
            emulator.tick(1, False)
            if emulator.register_file.PC == BASE + len(code) - 2:
                return
        raise RuntimeError(f"Native room-scroll call did not return: {routines}")

    try:
        emulator.set_emulation_speed(0)
        run("loadScreenMusicAndSetRoomPack", "loadTilesetData", "loadTilesetGraphics",
            "loadTilesetAndRoomLayout", "loadRoomCollisions", "generateVramTilesWithRoomChanges",
            "initializeRoomBoundaryAndLoadAnimations", boot=True)
        for actual, loaded in (("wTilesetUniqueGfx", "wLoadedTilesetUniqueGfx"),
                               ("wTilesetPalette", "wLoadedTilesetPalette"),
                               ("wTilesetAnimation", "wLoadedTilesetAnimation")):
            write(loaded, read(actual))
        write("wScreenTransitionDirection", 1)
        write("wScrollMode", 4)
        write("wScreenTransitionState", 3)
        memory[1, LINK + 10:LINK + 14] = [0x80, 0x38, 0x80, 0x9a]
        run("getNextActiveRoom", "loadScreenMusic", "loadTilesetData")
        if read("wActiveRoom") != 0x15 or read("wRoomPack") != read("wLoadingRoomPack"):
            raise RuntimeError("The native request did not admit Seasons $0015 in the current room pack.")
        write("wLoadingRoom", read("wActiveRoom"))
        write("wScrollMode", 8)
        run("loadTilesetAndRoomLayout", "loadRoomCollisions", "generateVramTilesWithRoomChanges")
        collision = labels["wRoomCollisions"]
        print("Destination collision", sha256(bytes(memory[collision:collision + 192])).hexdigest())
        records = bytearray()
        for tick in range(1, 90):
            state = read("wScreenTransitionState")
            # Isolated calls omit the LCD interrupt, which drains this queue every frame.
            memory[0xffa3] = 0  # hVBlankFunctionQueueTail
            run(f"screenTransitionState{state}")
            state = read("wScreenTransitionState")
            scroll = read("wGfxRegs2.SCX")
            position = bytes(memory[1, LINK + 10:LINK + 14])
            records.extend(bytes((scroll,)) + position + bytes((state, read("wScrollMode"))))
            if state == 2:
                break
        else:
            raise RuntimeError("Native scroll did not complete.")
        # SCX remains $a0 after the room origin changes. It does not snap back to zero.
        print(f"Seasons $14 → $15: ticks={tick} final={records[-7:].hex()} sha256={sha256(records).hexdigest()}")
        print(records.hex())
    finally:
        emulator.stop(save=False)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("seasons", type=Path)
    source = parser.parse_args().seasons
    if version("pyboy") != "2.9.0":
        raise RuntimeError("Install the pinned PyBoy 2.9.0 dependency.")
    data = source.read_bytes()
    if len(data) != 0x100000 or md5(data, usedforsecurity=False).hexdigest() != PINS["seasons"]:
        raise ValueError("Seasons ROM does not match the pinned build.")
    symbols = source.with_suffix(".sym").read_text(encoding="utf-8")
    with tempfile.TemporaryDirectory() as work:
        rom = Path(work) / "seasons.gbc"
        rom.write_bytes(data)
        trace(rom, symbols)


if __name__ == "__main__":
    main()
