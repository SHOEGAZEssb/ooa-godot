"""Verify the native boomerang/crystal/linked-tile update order in both Oracle games."""
import argparse
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS
from verify_dungeon_treasure import load_room

CASES = {"ages": (0x042F, 0x79, 0x6C, 2), "seasons": (0x040F, 0x33, 0x74, 1)}


def verify(game, rom):
    room, cell, linked, mask = CASES[game]
    x, y = (cell & 15) * 16 + 8, (cell & 240) + 8
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        memory = native.memory
        native.write("wInventoryA", 6)
        if "wBoomerangLevel" in native.labels:
            native.write("wBoomerangLevel", 1)
        for offset, value in ((0, 1), (4, 1), (8, 1), (11, y), (13, x - 24), (0x1a, 0xc1),
                              (0x24, 0x80), (0x26, 6), (0x27, 6), (0x29, 1)):
            memory[1, 0xd000 + offset] = value
        native.run("animateLinkStanding")
        layout = native.labels["wRoomLayout"][1]
        trace = bytearray()

        for tick in range(1, 145):
            for key, value in (("wFrameCounter", tick - 1), ("wKeysPressed", int(tick in (1, 90))),
                               ("wKeysJustPressed", int(tick in (1, 90))), ("wGameKeysJustPressed", int(tick in (1, 90)))):
                native.write(key, value)
            for label in ("updateSpecialObjects", "updateInteractions", "updateItems", "updateParts",
                          "loadLinkAndCompanionAnimationFrame", "updateItemsPost", "checkEnemyAndPartCollisionsIfTextInactive"):
                native.run(label)
            active = 11 <= tick < 100
            state = (native.read("wSwitchState"), memory[layout + cell], memory[layout + linked])
            assert state == (mask if active else 0, 11 if active else 10, 0x5a if 12 <= tick < 101 else 0x5c)
            trace.extend(state)
            item = 0xd700
            trace.extend(bytes(memory[1, item + offset] for offset in (4, 6, 9, 10, 11, 12, 13))
                         if memory[1, item] and memory[1, item + 1] == 6 else bytes(7))
        print(f"{game} ${room:04x}: 144 updates SHA256={sha256(trace).hexdigest()}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom)
