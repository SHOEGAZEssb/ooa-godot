"""Reproduce the original Seasons statue puzzle from untouched room geometry."""

import argparse
from hashlib import sha256
from pathlib import Path
import struct

from capture_tileset_atlas import FIELDS
from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprite
from verify_dungeon_treasure import load_room
from verify_flipper_acquisition import place_link

ROUTE = "LLULLUrrrLDDLlDLuLUrrrURR"
ROOM = 0x05bc
SPAWN = 0x47
FACING = 3
STAIRS = 0x2a


def verify(rom, directory):
    game = "seasons"
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, ROOM)
        key = bytes(native.read(field) for field in FIELDS)
        for label, value in (("wScreenTransitionState", 2), ("wSwordLevel", 1), ("wInventoryA", 5), ("wActiveRing", 0xff)):
            native.write(label, value)
        place_link(native, 0x78, 0x48, direction=FACING)
        mem = native.memory
        layout = native.labels["wRoomLayout"][1]
        link = native.labels["w1Link"][1]
        flags = native.labels["wGroup5RoomFlags"][1] + (ROOM & 255)
        inputs = []
        trace = bytearray()
        puffs = []
        keys = {"U": (0x40, -16), "R": (0x10, 1), "D": (0x80, 16), "L": (0x20, -1)}

        def position():
            return mem[1, link + 13], mem[1, link + 11]

        def tile():
            x, y = position()
            return (y & 0xf0) | x >> 4

        def statues():
            return [index for index in range(176) if mem[layout + index] == 0x2a]

        def step(pad):
            old = inputs[-1] if inputs else 0
            inputs.append(pad)
            native.write("wFrameCounter", len(inputs) & 255)
            native.write("wKeysPressed", pad)
            native.write("wKeysJustPressed", pad & ~old)
            for label in ("updateSpecialObjects", "updateItems", "updateInteractions", "updateParts",
                          "loadLinkAndCompanionAnimationFrame", "updateItemsPost", "updateChangedTileQueue"):
                native.run(label)
            # With LCD off, drain the pending presentation queue as VBlank normally would.
            native.write("hVBlankFunctionQueueTail", 0)
            puff = next((slot for slot in range(0xd040, 0xe000, 0x100)
                         if mem[1, slot] == 0x81 and mem[1, slot + 1] == 5), None)
            trace.extend(bytes((pad,)) + bytes(mem[1, link + 10:link + 14]) +
                         bytes((mem[layout + STAIRS], mem[flags], bool(native.read("wDisabledObjects")),
                                native.read("wcc63") == 2, puff is not None)))
            if directory is not None and puff is not None:
                puffs.append(capture_sprite(native, puff))

        def center(cell):
            tx, ty = (cell & 15) * 16 + 8, (cell & 0xf0) + 8
            for axis, target in ((0, tx), (1, ty)):
                negative, positive = ((0x20, 0x10), (0x40, 0x80))[axis]
                for _ in range(22):
                    here = position()[axis]
                    if here == target:
                        break
                    step(negative if here > target else positive)
                else:
                    raise RuntimeError(f"Original route cannot center Link on ${cell:02x}.")

        for _ in range(3):
            step(0)
        for index, code in enumerate(ROUTE):
            pad, delta = keys[code.upper()]
            goal = tile() + delta
            if code.islower():
                before = statues()
                assert goal in before
                expected = sorted(cell if cell != goal else goal + delta for cell in before)
                for _ in range(80):
                    step(pad)
                    if statues() == expected:
                        break
                else:
                    raise RuntimeError(f"Original route could not push statue ${goal:02x}.")
                assert tile() == goal
                if index + 1 == len(ROUTE) or ROUTE[index + 1] != code:
                    center(goal)
            else:
                center(goal)

        assert len(inputs) == 727 and tile() == 0x26 and statues() == [0x27, 0x35, 0x36]
        assert mem[layout + 0x17] == 0x2b and mem[layout + STAIRS] == 0xb1 and mem[flags] == 0
        for pad in [1] * 75 + [0] * 45:
            step(pad)
        frames = [trace[index:index + 10] for index in range(0, len(trace), 10)]
        assert next(i for i, row in enumerate(frames, 1) if row[5] == 0x53) == 823
        assert next(i for i, row in enumerate(frames, 1) if row[6] & 0x40) == 824
        assert [i for i, row in enumerate(frames, 1) if row[7]] == [822, 823, 824]
        assert [i for i, row in enumerate(frames, 1) if row[9]] == list(range(823, 842))
        load_room(native, game, ROOM)
        assert mem[layout + STAIRS] == 0xb1 and mem[flags] == 0x40
        mem[flags] = 0x20
        load_room(native, game, ROOM)
        assert mem[layout + STAIRS] == 0x53 and mem[flags] == 0x20

    print(f"Seasons ${ROOM:04x}: {len(inputs)} original updates, stairs 823, room flag 824, SHA-256={sha256(trace).hexdigest()}")
    if directory is not None:
        directory.mkdir(parents=True, exist_ok=True)
        for filename, payload in (
            ("seasons-statue-spin.orqp", b"ORQP\x01" + struct.pack("<HBBH", ROOM, SPAWN, FACING, len(inputs)) + trace),
            ("seasons-statue-puff.orqa", b"ORQA\x01" + key + b"".join(puffs)),
        ):
            target = directory / filename
            temporary = target.with_suffix(".tmp")
            temporary.write_bytes(payload)
            temporary.replace(target)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    options = parser.parse_args()
    verify(options.rom, options.art_directory)
