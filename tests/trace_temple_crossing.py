"""Trace the native Seasons round trip between spring Temple Remains crossroads."""

import argparse
from hashlib import md5, sha256
from importlib.metadata import version
from pathlib import Path
import re
import tempfile

from pyboy import PyBoy

from trace_ground_walking import BASE, LINK, PINS


def trace(rom, symbols, south=False):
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
            if routine == "walking_bank":
                code.extend((0x3e, 5, 0xe0, 0x97, 0xea, 0, 0x20))
                continue
            if routine == "boundary_bank":
                code.extend((0x3e, 1, 0xe0, 0x97, 0xea, 0, 0x20))
                continue
            if routine == "link_object":
                code.extend((0x16, 0xd0))
                continue
            if routine == "copy_angle":
                angle = labels["wLinkAngle"]
                code.extend((0xfa, angle & 255, angle >> 8, 0xea, 9, 0xd0))
                continue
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
        memory[1, LINK] = 1  # enabled
        memory[1, LINK + 10:LINK + 14] = [0x80, 0x38, 0x80, 0x96]
        write("wScreenTransitionState", 2)
        write("wScrollMode", 1)
        if south:
            # Follow the same stair approach the player takes in Godot.
            memory[1, LINK + 4] = 1  # normal state
            write("wActiveRing", 0xff)
            write("wLinkHealth", 12)
            write("wLinkMaxHealth", 12)
            run("resetCamera")
            for buttons, ticks in ((0x20, 46), (0x80, 78)):
                for _ in range(ticks):
                    write("wKeysPressed", buttons)
                    run("walking_bank", "updateSpecialObjects")
            print("Stair approach exit position", bytes(memory[1, LINK + 10:LINK + 14]).hex())
        route = (((0x80, 0x14, 0x24, 2), (0x40, 0x24, 0x14, 0)) if south else
                 ((0x10, 0x14, 0x15, 1), (0x20, 0x15, 0x14, 3)))
        for buttons, source, destination, direction in route:
            approach = bytearray()
            for step in range(1, 12):
                write("wKeysPressed", buttons)
                run("walking_bank", "updateGameKeysPressed", "copy_angle",
                    "link_object", "specialObjectUpdateAdjacentWallsBitset",
                    "link_object", "updateLinkSpeed_standard", "link_object", "specialObjectUpdatePosition",
                    "boundary_bank", "screenTransitionState2")
                approach.extend(bytes(memory[1, LINK + 10:LINK + 14]) + bytes((read("wScrollMode"),)))
                if read("wScrollMode") == 4:
                    break
            else:
                raise RuntimeError(f"Native walking did not reach the 00{source:02x} edge.")
            if read("wScreenTransitionDirection") != direction:
                raise RuntimeError("Unexpected native edge request.")
            print(f"Approach {source:02x}: ticks={step} sha256={sha256(approach).hexdigest()} trace={approach.hex()}")

            run("getNextActiveRoom", "loadScreenMusic", "loadTilesetData")
            if read("wActiveRoom") != destination or read("wRoomPack") != read("wLoadingRoomPack"):
                raise RuntimeError(f"The native request did not admit Seasons 00{destination:02x} in the current room pack.")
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
                scroll = read("wGfxRegs2.SCY" if south else "wGfxRegs2.SCX")
                position = bytes(memory[1, LINK + 10:LINK + 14])
                records.extend(bytes((scroll,)) + position + bytes((state, read("wScrollMode"))))
                if state == 2:
                    break
            else:
                raise RuntimeError("Native scroll did not complete.")
            print(f"Seasons {source:02x} → {destination:02x}: ticks={tick} final={records[-7:].hex()} sha256={sha256(records).hexdigest()}")
            print(records.hex())
    finally:
        emulator.stop(save=False)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("seasons", type=Path)
    parser.add_argument("--south", action="store_true")
    args = parser.parse_args()
    source = args.seasons
    if version("pyboy") != "2.9.0":
        raise RuntimeError("Install the pinned PyBoy 2.9.0 dependency.")
    data = source.read_bytes()
    if len(data) != 0x100000 or md5(data, usedforsecurity=False).hexdigest() != PINS["seasons"]:
        raise ValueError("Seasons ROM does not match the pinned build.")
    symbols = source.with_suffix(".sym").read_text(encoding="utf-8")
    with tempfile.TemporaryDirectory() as work:
        rom = Path(work) / "seasons.gbc"
        rom.write_bytes(data)
        trace(rom, symbols, args.south)


if __name__ == "__main__":
    main()
