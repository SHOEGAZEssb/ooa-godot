"""Trace a block entering water in each ROM, including all 13 splash frames."""

import argparse
from hashlib import sha256
from pathlib import Path
import struct

from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprite
from verify_dungeon_treasure import load_room
from verify_flipper_acquisition import place_link
from verify_statue_spin_puzzle import verify as capture_puzzle


def verify(game, rom, directory):
    sword = game == "seasons"
    room, start_tile, facing, target, water, back = ((0x05bc, 0x47, 3, 0x29, 0xfd, 0x28) if sword
                                                     else (0x04bc, 0x56, 0, 0x36, 0xfa, 0x46))
    splash_start = 955 if sword else 61
    if sword:
        route = directory / "seasons-statue-spin.orqp"
        if not route.is_file():
            capture_puzzle(rom, directory)
        pads = list(route.read_bytes()[11::10]) + [0x10] * 108 + [0] * 16
    else:
        pads = [0] * 3 + [0x40] * 58 + [0] * 16

    rows = bytearray()
    splash_art = []
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        for label, value in (("wScreenTransitionState", 2), ("wInventoryA", 5), ("wSwordLevel", 1), ("wActiveRing", 0xff)):
            native.write(label, value)
        place_link(native, (start_tile & 15) * 16 + 8, (start_tile & 0xf0) + 8, direction=facing)
        layout, collision, link = (native.labels[x][1] for x in ("wRoomLayout", "wRoomCollisions", "w1Link"))
        mem = native.memory
        if not sword:
            # Ages has no natural candidate among the ordinary block rooms;
            # supply one original water metatile in this otherwise untouched test room.
            mem[layout + target], mem[collision + target] = water, 0x10
        assert mem[layout + target] == water and mem[collision + target] == 0x10
        previous = 0
        for frame, pad in enumerate(pads, 1):
            native.write("wFrameCounter", frame & 255)
            native.write("wKeysPressed", pad)
            native.write("wKeysJustPressed", pad & ~previous)
            previous = pad
            for label in ("updateSpecialObjects", "updateItems", "updateInteractions", "updateParts",
                          "loadLinkAndCompanionAnimationFrame", "updateItemsPost", "updateChangedTileQueue"):
                native.run(label)
            native.write("hVBlankFunctionQueueTail", 0)
            splash = next((slot for slot in range(0xd040, 0xe000, 0x100)
                           if mem[1, slot] and mem[1, slot + 1] == 3 and mem[1, slot + 2] == 0), None)
            assert bool(splash) == (splash_start <= frame < splash_start + 13), (game, frame, splash)
            assert mem[layout + target] == water and mem[collision + target] == 0x10
            impact = bytes(mem[1, splash + 10:splash + 14]) if splash is not None else bytes(4)
            if splash is not None:
                splash_art.append(capture_sprite(native, splash))
            rows.extend(bytes((pad,)) + bytes(mem[1, link + 10:link + 14]) + impact +
                        bytes((mem[layout + back], mem[collision + back], mem[layout + target], mem[collision + target])))

    pack = directory / f"{game}-flipper-diving.orda"
    if pack.is_file():
        art = pack.read_bytes()
        size = 24 * 24 * 4
        timeline_end = 8 + 4*(64+48) + 13
        expected = [art[timeline_end+index*size:timeline_end+(index+1)*size] for index in art[timeline_end - 13:timeline_end]]
        assert splash_art == expected, "The object's splash must use exactly the same artwork as diving."
    directory.mkdir(parents=True, exist_ok=True)
    file = directory / f"{game}-block-water.orhb"
    temp = file.with_suffix(".tmp")
    temp.write_bytes(b"ORHB\x01" + struct.pack("<BHBBBBBH", 2 if sword else 1, room, start_tile, facing, back, target, water, len(pads)) + rows)
    temp.replace(file)
    print(f"{game}: water unchanged, native splash starts at {splash_start} for 13 updates; SHA-256={sha256(rows).hexdigest()}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("directory", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, args.directory)
