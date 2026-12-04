"""Verify reciprocal dungeon passage flags and native room reloads in both Oracle games."""

import argparse
from pathlib import Path

from native_lookup import NativeLookup, PINS
from verify_dungeon_treasure import load_room

CASES = {
    # Source, north neighbor, source doorway cell, south doorway cell in neighbor.
    "ages": (0x048d, 0x0487, 0x02, 0xa2),
    "seasons": (0x0410, 0x040c, 0x07, 0xa7),
}


def verify(game, rom):
    source, neighbor, door, outside_door = CASES[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, source)
        memory = native.memory
        labels = native.labels
        floors = labels["w2DungeonLayout"][1]
        for floor_index in range(8):
            floor = floors + floor_index * 64
            cells = list(memory[2, floor:floor + 64])
            if source & 255 in cells:
                position = cells.index(source & 255)
                if position >= 8 and cells[position - 8] == neighbor & 255:
                    native.write("wDungeonFloor", floor_index)
                    native.write("wDungeonMapPosition", position)
                    break
        else:
            raise RuntimeError(f"No original dungeon edge from {source:04x} to {neighbor:04x}")

        start = door + 16
        for field, value in (("enabled", 1), ("state", 1), ("direction", 0), ("yh", (start & 0xf0) + 8),
                             ("xh", (start & 15) * 16 + 8), ("collisionType", 0xc1), ("visible", 0x80),
                             ("collisionRadiusY", 6), ("collisionRadiusX", 6)):
            memory[1, labels[f"w1Link.{field}"][1]] = value
        memory[1, 0xd029] = 1
        for name, value in (("wInventoryA", 3), ("wNumBombs", 3), ("wDisabledObjects", 0)):
            native.write(name, value)
        native.run("animateLinkStanding")

        tilemap = labels["wRoomLayout"][1]
        collision = labels["wRoomCollisions"][1]
        flags = labels["wGroup4RoomFlags"][1]
        for tick in range(1, 152):
            pressed = int(tick in (1, 24))
            for key, value in (("wFrameCounter", tick - 1), ("wKeysPressed", pressed),
                               ("wKeysJustPressed", pressed), ("wGameKeysJustPressed", pressed)):
                native.write(key, value)
            memory[1, labels["w1Link.invincibilityCounter"][1]] = 30
            for label in ("updateSpecialObjects", "updateItems", "updateInteractions", "updateParts"):
                native.run(label)
            if native.read("wLinkGrabState") & 0x80:
                native.run("updateGrabbedObjectPosition")
            for label in ("loadLinkAndCompanionAnimationFrame", "updateItemsPost", "updateChangedTileQueue"):
                native.run(label)
            actual = (memory[tilemap + door], memory[collision + door],
                      memory[flags + (source & 255)] & 15, memory[flags + (neighbor & 255)] & 15)
            expected = (0x30, 15, 0, 0) if tick < 118 else (0x34, 0, 1, 4)
            assert actual == expected, (game, source, tick, actual, expected)

        for room, cell, opened in ((neighbor, outside_door, 0x36), (source, door, 0x34)):
            load_room(native, game, room)
            assert (memory[tilemap + cell], memory[collision + cell]) == (opened, 0), (game, room, cell)

    print(f"{game} ${source:04x} ↔ ${neighbor:04x}: opens at update 118; reciprocal flags and reloads match")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom)
