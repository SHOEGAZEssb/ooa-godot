"""Measure the Ages Maku Tree/Lynna City screen-edge warp in the pinned ROM."""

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
                write("wActiveRoom", 0x38)
                write("wLinkObjectIndex", 0xd0)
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

    def row():
        return bytes(memory[1, LINK + 10:LINK + 14]) + bytes((
            read("wActiveRoom"), memory[1, LINK + 8], read("wScrollMode"),
            read("wWarpTransition"), read("wWarpTransition2"), memory[1, LINK + 6]))

    route = bytearray()

    def finish_phase(entering):
        data = bytearray()
        for tick in range(1, 40):
            run("linkState0a")
            frame = row()
            data.extend(frame)
            finished = (memory[1, LINK + 4] != 0x0a if entering else bool(read("wWarpTransition2")))
            phase = (0 if finished else 2) if entering else (2 if finished else 1)
            route.extend(frame[:5] + bytes((phase,)))
            if finished:
                print(f"{'Entry' if entering else 'Exit'} ticks={tick} first={data[:10].hex()} final={frame.hex()} SHA-256={sha256(data).hexdigest()}")
                return bytes(data)
        raise RuntimeError(f"Native {'entry' if entering else 'exit'} did not end.")

    try:
        emulator.set_emulation_speed(0)
        run(*LOAD_ROOM, "specialObjectSetOamVariables", boot=True)
        memory[1, LINK] = 1
        memory[1, LINK + 4] = 1
        memory[1, LINK + 10:LINK + 14] = [0, 0x68, 0, 0x50]
        run("animateLinkStanding")
        write("wScreenTransitionState", 2)
        write("wScrollMode", 1)
        for buttons, source, selector, destination in ((0x80, 0x38, 6, 0x48), (0x40, 0x48, 7, 0x38)):
            approach = bytearray()
            for step in range(1, 60):
                write("wKeysPressed", buttons)
                run("updateGameKeysPressed", "copy_angle", "specialObjectUpdateAdjacentWallsBitset",
                    "updateLinkSpeed_standard", "specialObjectUpdatePosition", "screenTransitionState2", "func_60e9")
                approach.extend(bytes(memory[1, LINK + 10:LINK + 14]) + bytes((
                    read("wScrollMode"), read("wWarpTransition"), read("wWarpDestRoom"))))
                activated = not read("wScrollMode")
                route.extend(approach[-7:-3] + bytes((source, int(activated))))
                if activated:
                    break
            else:
                raise RuntimeError(f"Could not initiate a Maku edge warp from ${source:02x}.")
            if read("wWarpDestRoom") != selector:
                raise RuntimeError("The ROM selected a different warp record.")
            print(f"Approach ${source:02x}: ticks={step} final={approach[-7:].hex()} SHA-256={sha256(approach).hexdigest()}")
            memory[1, LINK + 4] = 0x0a  # apply the forced warp state
            memory[1, LINK + 5:LINK + 7] = [0, 0]
            finish_phase(entering=False)

            # Isolate the load and entry routines; palette fade scheduling is not traced.
            run("applyWarpDest", *LOAD_ROOM)
            if read("wActiveRoom") != destination:
                raise RuntimeError("The native warp led to a different room.")
            address = labels["wRoomCollisions"][1]
            print(f"Admission ${destination:02x}: pos=${read('wWarpDestPos'):02x} transition=${read('wWarpTransition'):02x} " +
                  f"collision SHA-256={sha256(bytes(memory[address:address + 192])).hexdigest()}")
            write("wWarpTransition2", 0)
            write("wLinkForceState", 0)
            write("wScreenTransitionState", 2)
            write("wScrollMode", 1)
            memory[1, LINK + 4] = 0x0a
            memory[1, LINK + 5:LINK + 7] = [0, 0]
            memory[1, LINK + 10] = memory[1, LINK + 12] = 0
            finish_phase(entering=True)
            respawn = labels["wDeathRespawnBuffer.room"][1]
            print("Respawn:", bytes(memory[respawn:respawn + 5]).hex())
        print(f"Native route: {len(route) // 6} ticks SHA-256={sha256(route).hexdigest()}")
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
