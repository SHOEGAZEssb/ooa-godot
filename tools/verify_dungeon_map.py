"""Compare native dungeon map cell selection for visitation, Map and Compass in both games."""
import argparse
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS
from verify_dungeon_treasure import load_room
from verify_equipment_menu import picture

CASES = {"ages": (0x0434, 2), "seasons": (0x043f, 3)}


def verify(game, rom, art_directory=None):
    room, dungeon = CASES[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        read, write, memory = native.read, native.write, native.memory
        assert read("wDungeonIndex") == dungeon
        count = read("wDungeonNumFloors")
        assert count == 2
        layout = native.labels["w2DungeonLayout"][1]
        rooms = bytes(memory[2, layout:layout + count * 64])
        flags = read("wDungeonFlagsAddressH") << 8
        trace = bytearray()
        for show_map, compass in ((False, False), (True, False), (False, True), (True, True)):
            write("wDungeonMaps", (1 << dungeon) if show_map else 0)
            write("wDungeonCompasses", (1 << dungeon) if compass else 0)
            for entry in (0, 0x10, 0x20, 0x30):
                memory[flags:flags + 256] = [entry] * 256
                for index in rooms:
                    native.run("dungeonMap_getTileForRoom", argument=index, suffix=(0xea, 0x80, 0xc2))
                    trace.append(memory[0xc280])
        assert all(tile in (0x83, 0xac, 0xae, 0xaf) or 0xb0 <= tile <= 0xbf for tile in trace)
        expected = {
            "ages": "b8ba3059bd53f6bf6bb5fbc92ce149559f3dbb8e4ce8200f6a8abf7091d30626",
            "seasons": "8892958d933b7ca01a54772d3f61f407165b20714cc73e7ecf77e640a18a0869",
        }
        assert sha256(trace).hexdigest() == expected[game]
        print(f"{game} dungeon ${dungeon:02x}: {len(trace)} cells, SHA256={sha256(trace).hexdigest()}")

    if art_directory is not None:
        capture_art(game, rom, art_directory, room, dungeon)


def capture_art(game, rom, directory, room, dungeon):
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        read, write, memory = native.read, native.write, native.memory
        write("wMinimapGroup", room >> 8)
        write("wMinimapRoom", room & 255)
        write("wDungeonMaps", 1 << dungeon)
        write("wDungeonCompasses", 1 << dungeon)
        flags = read("wDungeonFlagsAddressH") << 8
        memory[flags + (room & 255)] = 0x10
        native.run("mapMenu_state0")
        assert read("wMapMenu.mode") == 2 and read("wMapMenu.currentRoom") == (room & 255)

        tilemap = native.labels["w4TileMap"][1]
        attrmap = native.labels["w4AttributeMap"][1]
        for row in range(18):
            for col in range(10, 18):
                memory[4, tilemap + row * 32 + col] = 0xad
                memory[4, attrmap + row * 32 + col] = 0
        shell = picture(native, "wGfxRegs1").tobytes()

        # Use the same positions and palette assignments as dungeonMap_updateScroll.
        glyphs = [0x83, 0xac, 0xad, 0xae, 0xaf, *range(0xb0, 0xc0)]
        for index, tile in enumerate(glyphs):
            cell = (5 + index // 8) * 32 + 10 + index % 8
            memory[4, tilemap + cell] = tile
            memory[4, attrmap + cell] = {0x83: 0, 0xad: 0, 0xae: 2, 0xaf: 4}.get(tile, 5)
        image = picture(native, "wGfxRegs1")
        atlas = bytearray()
        for index, tile in enumerate(glyphs):
            x, y = 80 + index % 8 * 8, 40 + index // 8 * 8
            atlas.append(tile)
            atlas.extend(image[y:y + 8, x:x + 8, :].tobytes())
        _, marks = native.labels["dungeonMapSymbolPositions"]
        floor_marks = bytes(native.memory[2, marks + dungeon * 2:marks + dungeon * 2 + 2])
        icons = b"".join(sprite(native, start, palette, count) for start, palette, count in
                         ((0x80, 0, 1), (0x84, 4, 1), (0x82, 5, 1), (0, 3, 2),
                          (4, 1, 2), (8, 5, 2), (0x0c, 5, 1)))
        assert len(shell) == 160 * 144 * 3 and len(set(shell)) > 2 and len(atlas) == len(glyphs) * 193
        directory.mkdir(parents=True, exist_ok=True)
        target = directory / f"{game}-dungeon-{dungeon:02x}.ordv"
        temporary = target.with_suffix(".tmp")
        temporary.write_bytes(b"ORDV\x02" + bytes((1 if game == "ages" else 2, dungeon, len(glyphs))) + shell + atlas + floor_marks + icons)
        temporary.replace(target)


def sprite(native, start, palette, count):
    """Decode native Game Boy color 8×16 OAM art without the background."""
    bank, offset = native.labels["w2TilesetSprPalettes"]
    colors = native.memory[bank, offset + palette * 8:offset + palette * 8 + 8]
    colors = [int.from_bytes(bytes(colors[i:i + 2]), "little") for i in range(0, 8, 2)]
    rgba = [bytes(4)] + [bytes(((color & 31) << 3, (color >> 5 & 31) << 3, (color >> 10 & 31) << 3, 255))
                          for color in colors[1:]]
    pixels = bytearray()
    for row in range(16):
        for index in range(count):
            at = 0x8000 + (start + index * 2) * 16 + row * 2
            lo, hi = native.memory[0, at:at + 2]
            for bit in range(7, -1, -1):
                pixels.extend(rgba[((lo >> bit) & 1) | (((hi >> bit) & 1) << 1)])
    return bytes(pixels)



if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, args.art_directory)
