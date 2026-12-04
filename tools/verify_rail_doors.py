"""Replay a native dungeon cart through an actual rail door and vertical room scroll."""

import argparse
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS
from verify_dungeon_treasure import load_room

# Source, destination, initial x/y, entry door tiles, facing, button, request update.
CASES = {
    "ages": (0x0433, 0x042F, 0xD8, 0x38, 0x0C, 0xAC, 3, 0x20, 86),
    "seasons": (0x0415, 0x040F, 0x88, 0x28, 0x07, 0xA7, 3, 0x20, 70),
}


def verify(game, rom):
    room, target, x, y, door, incoming, facing, key, departure = CASES[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        def run(*labels):
            for label in labels:
                native.run(label, argument=0)

        read, write, memory = native.read, native.write, native.memory
        load_room(native, game, room)
        run("initializeDungeonStuff", "parseStaticObjects")
        for offset, value in ((0, 1), (4, 1), (8, facing), (11, y), (13, x), (0x1a, 0xc1),
                              (0x24, 0xc0), (0x26, 6), (0x27, 6), (0x29, 1)):
            memory[1, 0xd000 + offset] = value
        run("animateLinkStanding", "resetCamera")
        write("wScreenTransitionState", 2)
        write("wEnteredWarpPosition", 0xff)
        layout, collision = (native.labels[label][1] for label in ("wRoomLayout", "wRoomCollisions"))

        def position(active):
            return bytes(memory[1, active + 10:active + 14])

        approach = bytearray()
        for tick in range(1, departure + 1):
            write("wFrameCounter", tick - 1)
            write("wKeysPressed", key if tick < 34 else 0)
            run("updateAllObjects", "screenTransitionState2", "func_60e9")
            request = bool(read("wScrollMode") & 4)
            assert request == (tick == departure)
            active = read("wLinkObjectIndex") << 8
            tile, solid = memory[layout + door], memory[collision + door]
            assert tile == (0x5E if tick >= departure - 17 else 0x7C)
            assert solid == (0x17 if tick >= departure - 11 else 0x0F)
            approach.extend(position(active) + bytes((tile, solid, request)))

        assert read("wScreenTransitionDirection") == 0
        run("getNextActiveRoom", "loadScreenMusic", "loadTilesetData")
        assert read("wActiveRoom") == (target & 255)
        write("wLoadingRoom", target & 255)
        write("wScrollMode", 8)
        run("loadTilesetAndRoomLayout", "loadRoomCollisions", "generateVramTilesWithRoomChanges")
        assert memory[layout + incoming] == 0x5E

        scroll = bytearray()
        for tick in range(1, 45):
            memory[0xffa3] = 0
            if read("wPaletteThread_mode") > 0x0e:
                write("wPaletteThread_mode", 0)
            run(f"screenTransitionState{read('wScreenTransitionState')}")
            state, mode = read("wScreenTransitionState"), read("wScrollMode")
            assert state == (2 if tick == 44 else 5)
            scroll.extend(position(0xd100) + bytes((read("hCameraX"), read("hCameraY"), read("wGfxRegs2.SCY"), state, mode)))

        arrival = bytearray()
        for tick in range(1, 29):
            run("updateAllObjects")
            assert read("wLinkObjectIndex") == 0xD1
            tile, solid = memory[layout + incoming], memory[collision + incoming]
            assert (tile, solid) == ((0x5E, 0x17) if tick < 23 else (0x7E, 0x0F))
            arrival.extend(position(0xd100) + bytes((tile, solid)))
        print(f"{game} ${room:04x} to ${target:04x}: {departure} approach, 44 scroll, 28 arrival updates")
        for name, result in (("approach", approach), ("scroll", scroll), ("arrival", arrival)):
            print(f"  {name} SHA256={sha256(result).hexdigest()}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom)
