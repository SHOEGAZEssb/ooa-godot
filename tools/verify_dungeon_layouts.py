"""Verify every imported dungeon grid and all occupied neighbor pairs in both ROMs."""
import argparse
from pathlib import Path

from native_lookup import NativeLookup, PINS

def verify(game, rom, directory):
    data = (directory / (game + ".ordl")).read_bytes()
    if data[:6] != b"ORDL" + bytes((1, 1 if game == "ages" else 2)):
        raise ValueError(f"{game}: invalid packed floors")
    cursor, floor_count, links = 6, 0, 0
    with NativeLookup(game, rom, PINS[game]) as native:
        native.run("getChestData")
        bank, layout = native.labels["w2DungeonLayout"]
        for dungeon in range(16 if game == "ages" else 12):
            group, floors = data[cursor:cursor+2]
            cursor += 2
            floor_count += floors
            cells = data[cursor:cursor+floors*64]
            cursor += len(cells)
            native.write("wDungeonIndex", dungeon)
            native.write("wActiveGroup", group)
            first = next(room for room in cells if room)
            native.write("wActiveRoom", first)
            native.write("wTilesetFlags", 8)
            native.run("loadDungeonLayout")
            actual = bytes(native.memory[bank, layout:layout+len(cells)])
            if actual != cells or native.read("wDungeonNumFloors") != floors:
                raise RuntimeError(f"{game}: dungeon ${dungeon:02x} native floor data differs.")
            for floor in range(floors):
                values = cells[floor*64:(floor+1)*64]
                for pos, room in enumerate(values):
                    if room == 0:
                        continue
                    y, x = divmod(pos, 8)
                    for direction, (nx, ny) in enumerate(((x,y-1), (x+1,y), (x,y+1), (x-1,y))):
                        if not (0 <= nx < 8 and 0 <= ny < 8) or not values[ny*8+nx]:
                            continue
                        native.write("wActiveRoom", room)
                        native.write("wDungeonFloor", floor)
                        native.write("wDungeonMapPosition", pos)
                        native.write("wScreenTransitionDirection", direction)
                        native.run("updateActiveRoom")
                        if native.read("wActiveRoom") != values[ny*8+nx] or native.read("wDungeonMapPosition") != ny*8+nx:
                            raise RuntimeError(f"{game}: dungeon ${dungeon:02x} {floor=} {pos=} {direction=} native neighbor differs.")
                        links += 1
    if cursor != len(data):
        raise RuntimeError(f"{game}: extra bytes in the dungeon layout catalog.")
    print(f"{game}: {floor_count} native dungeon floors and {links} nonempty directional links match")

if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ages", type=Path)
    parser.add_argument("seasons", type=Path)
    parser.add_argument("packs", type=Path)
    args = parser.parse_args()
    for game in PINS:
        verify(game, getattr(args, game), args.packs)
