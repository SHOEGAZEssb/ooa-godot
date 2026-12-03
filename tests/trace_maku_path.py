"""Trace the Ages Maku Path entrance, arrival, and large-room camera in the pinned ROM."""

import argparse
from hashlib import md5, sha256
from importlib.metadata import version
from pathlib import Path
import re
import tempfile

from pyboy import PyBoy

from trace_ground_walking import BASE, LINK, PINS

LOAD_ROOM = ("loadScreenMusicAndSetRoomPack", "loadTilesetData", "loadTilesetGraphics",
             "loadTilesetAndRoomLayout", "loadRoomCollisions", "generateVramTilesWithRoomChanges",
             "initializeRoomBoundaryAndLoadAnimations")


def trace(rom, symbols):
    labels = {name: (int(bank, 16), int(address, 16)) for bank, address, name in re.findall(
        r"^([0-9a-f]{2}):([0-9a-f]{4}) (\S+)$", symbols, re.M)}
    labels.update({name: (0, int(address, 16))
                   for address, name in re.findall(r"^0000([0-9a-f]{4}) (\S+)$", symbols, re.M)})
    emulator = PyBoy(str(rom), window="null", cgb=True,
                     sound_emulated=False, log_level="ERROR")
    memory = emulator.memory

    def read(name):
        return memory[labels[name][1]]

    def write(name, value):
        memory[labels[name][1]] = value

    def run(*routines, boot=False):
        code = [0xf3, 0x31, 0x10, 0xc1, 0xaf, 0xe0, 0x40, 0x3e, 1, 0xe0, 0x70]
        for routine in routines:
            if routine == "copy_angle":
                _, address = labels["wLinkAngle"]
                code.extend((0xfa, address & 255, address >> 8, 0xea, 9, 0xd0))
            else:
                bank, address = labels[routine]
                code.extend((0x3e, bank or 1, 0xe0, 0x97, 0xea, 0, 0x20, 0x16, 0xd0,
                             0xcd, address & 255, address >> 8))
        code.extend((0x18, 0xfe))
        memory[BASE:BASE + len(code)] = code
        if boot:
            def start(_):
                write("wActiveRoom", 0x48)
                write("wLinkObjectIndex", 0xd0)
                write("wEnteredWarpPosition", 0xff)
                memory[labels["wGroup1RoomFlags"][1] + 0x48] = 1  # Maku rescued
                memory[labels["wGlobalFlags"][1] + 2] = 4  # GLOBALFLAG_MAKU_TREE_SAVED
                write("wLoadedTilesetLayout", 0xff)
                emulator.register_file.PC = BASE
            emulator.hook_register(0, 0x100, start, None)
        else:
            emulator.register_file.PC = BASE
        for _ in range(120):
            emulator.tick(1, False)
            if emulator.register_file.PC == BASE + len(code) - 2:
                return
        raise RuntimeError(f"Native Maku warp call did not return: {routines}")

    def position():
        return bytes(memory[1, LINK + 10:LINK + 14])

    def camera():
        return bytes((read("hCameraX"), read("hCameraY")))

    def walking(buttons):
        write("wKeysPressed", buttons)
        run("updateGameKeysPressed", "copy_angle", "specialObjectUpdateAdjacentWallsBitset",
            "updateLinkSpeed_standard", "specialObjectUpdatePosition", "screenTransitionState2")

    try:
        emulator.set_emulation_speed(0)
        run(*LOAD_ROOM, "specialObjectSetOamVariables", boot=True)
        memory[1, LINK] = 1
        memory[1, LINK + 4] = 1
        memory[1, LINK + 10:LINK + 14] = [0, 0x36, 0, 0x18]
        write("wScreenTransitionState", 2)
        write("wScrollMode", 1)
        approach = bytearray()
        for tick in range(1, 25):
            walking(0x40)
            run("func_60e9")
            approach.extend(position() + bytes((read("wScrollMode"),)))
            if not read("wScrollMode"):
                break
        else:
            raise RuntimeError("The native left door in Lynna City did not trigger.")
        print(f"Lynna doorway: {tick} ticks, Link={position().hex()}, SHA-256={sha256(approach).hexdigest()}")
        if (read("wWarpDestGroup"), read("wWarpDestRoom"), read("wWarpTransition")) != (4, 0, 4):
            raise RuntimeError("The original door selected an unexpected warp.")
        print("Door request: group=4 index=0 source transition=4")

        memory[1, LINK + 4] = 0x0a
        run("linkState0a")
        if read("wWarpTransition2") != 1:
            raise RuntimeError("The door did not hand off to the native room loader.")
        run("applyWarpDest", "loadTilesetData", "loadTilesetGraphics", "loadDungeonLayout",
            "loadTilesetAndRoomLayout", "loadRoomCollisions", "generateVramTilesWithRoomChanges",
            "initializeRoomBoundaryAndLoadAnimations")
        selected = (read("wActiveGroup"), read("wActiveRoom"), read("wWarpTransition"))
        if selected != (4, 4, 0x93):
            raise RuntimeError(f"The native doorway selected an invalid destination: {selected}.")
        collisions = labels["wRoomCollisions"][1]
        print("Collision SHA-256:", sha256(bytes(memory[collisions:collisions + 192])).hexdigest())
        write("wWarpTransition2", 0)
        write("wLinkForceState", 0)
        write("wScreenTransitionState", 2)
        write("wScrollMode", 1)
        memory[1, LINK + 4] = 0x0a
        memory[1, LINK + 5:LINK + 7] = [0, 0]
        memory[1, LINK + 10] = memory[1, LINK + 12] = 0
        entering = bytearray()
        for tick in range(1, 40):
            run("linkState0a")
            entering.extend(position())
            if memory[1, LINK + 4] != 0x0a:
                break
        else:
            raise RuntimeError("The original large-room entry never returned control.")
        print(f"Maku Path arrival: {tick} ticks, Link={position().hex()}, SHA-256={sha256(entering).hexdigest()}")
        run("resetCamera")
        print("Settled-camera origin:", camera().hex())

        # Independent native motion and camera trace from the original entrance.
        route = bytearray()
        for buttons, duration in ((0x40, 54), (0x20, 32), (0x10, 23), (0x40, 42)):
            for _ in range(duration):
                walking(buttons)
                run("updateCameraPosition")
                route.extend(position() + camera())
            print(f"Walk {buttons:02x} for {duration}: Link={position().hex()}, camera={camera().hex()}")
        print(f"Native large-room walk: {len(route) // 6} ticks SHA-256={sha256(route).hexdigest()}")

        # Change the subject's target abruptly, to catch one-pixel easing and
        # edge clipping rather than just a matching steady-state formula.
        write("hCameraX", 0)
        write("hCameraY", 0)
        timing = bytearray()
        for x, y, duration in ((235, 169, 90), (6, 6, 82), (124, 101, 48)):
            memory[1, LINK + 11] = y
            memory[1, LINK + 13] = x
            for _ in range(duration):
                run("updateCameraPosition")
                timing.extend(camera())
        print(f"Native camera easing: {len(timing) // 2} ticks SHA-256={sha256(timing).hexdigest()}")
    finally:
        emulator.stop(save=False)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ages", type=Path)
    args = parser.parse_args()
    if version("pyboy") != "2.9.0":
        raise RuntimeError("Install the pinned PyBoy 2.9.0 dependency.")
    source = args.ages.read_bytes()
    if len(source) != 0x100000 or md5(source, usedforsecurity=False).hexdigest() != PINS["ages"]:
        raise ValueError("Ages ROM does not match the pinned build.")
    symbols = args.ages.with_suffix(".sym").read_text(encoding="utf-8")
    with tempfile.TemporaryDirectory() as work:
        rom = Path(work) / "ages.gbc"
        rom.write_bytes(source)
        trace(rom, symbols)


if __name__ == "__main__":
    main()
