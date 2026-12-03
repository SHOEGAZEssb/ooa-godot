"""Capture static backgrounds and collision maps using the pinned ROM room loader."""

import argparse
from hashlib import md5, sha256
from importlib.metadata import version
from pathlib import Path
import re
import sys
import tempfile

from pyboy import PyBoy

PINS = {
    "ages": ("c4639cc61c049e5a085526bb6cac03bb", 1, 0x38, 4),
    "seasons": ("d109f98637a19c57af16c5e5396a8d51", 2, 0x14, 8),
}

# Direction and source Link X/Y for captures that actually enter by scrolling.
SCROLL_ENTRIES = {("ages", 16): (1, 0xea, 0x52), ("ages", 18): (0, 0x78, 6), ("ages", 19): (1, 0xea, 0x88)}


def capture(rom, symbols, game, variant, room=None, group=0):
    _, game_id, default_room, _ = PINS[game]
    room = default_room if room is None else room
    # This is the logical room group, not the physical layout-pack group.
    large = (group & 4) != 0
    columns, rows = (30, 22) if large else (20, 16)
    labels = dict((name, (int(bank, 16), int(address, 16)))
                  for bank, address, name in re.findall(
                      r"^([0-9a-f]{2}):([0-9a-f]{4}) (\S+)$", symbols, re.M))

    def address(name):
        return labels[name][1]

    # Bypass retail startup, then execute the native room-load routines.
    # Unlike the cutscene forceLoadRoom wrapper, a normal transition prepares
    # collisions before applying room-specific graphics/collision changes.
    base = 0xc2c0
    season = 3 if (game, variant) == ("seasons", 11) else 0 if game == "ages" or variant >= 8 else variant & 3
    program = [
        0xf3,                    # di
        0x31, 0x10, 0xc1,        # ld sp,wMainStackTop
        0xaf, 0xe0, 0x40,        # xor a; ldh [LCDC],a
        0x3e, 1, 0xe0, 0x97,     # ld a,1; ldh [hRomBank],a
        0xea, 0, 0x20,           # ld [$2000],a
    ]
    if (game == "ages" and variant >= 4) or large or (game, variant) == ("seasons", 11):
        # The normal game initializes shared palette 0 before loading a room.
        target = address("loadPaletteHeader")
        program.extend((0x3e, 0x0f, 0xcd, target & 255, target >> 8))
    routines = ["loadScreenMusicAndSetRoomPack", "loadTilesetData", "loadTilesetGraphics"]
    if large:
        routines.append("loadDungeonLayout")
    routines += ["loadTilesetAndRoomLayout", "loadRoomCollisions", "generateVramTilesWithRoomChanges"]
    for routine in routines:
        target = address(routine)
        program.extend((0xcd, target & 255, target >> 8))
    program.extend((0x18, 0xfe))   # jr to itself, preserving the completed state
    finished = base + len(program) - 2
    emulator = PyBoy(str(rom), window="null", cgb=True,
                     sound_emulated=False, log_level="ERROR")
    memory = emulator.memory

    def start(_):
        memory[address("wRoomStateModifier")] = season
        memory[address("wActiveGroup")] = group
        memory[address("wActiveRoom")] = room
        memory[address("wLoadedTilesetLayout")] = 0xff
        if entry := SCROLL_ENTRIES.get((game, variant)):
            # The native tile loader substitutes only the shutter Link enters.
            direction, x, y = entry
            memory[address("wScrollMode")] = 8
            memory[address("wScreenTransitionDirection")] = direction
            memory[address("wLinkObjectIndex")] = 0xd0
            memory[1, 0xd00b] = y
            memory[1, 0xd00d] = x
        if game == "ages":
            # Room flag bit 0 for the corresponding past Maku room means saved.
            if variant & 1 or variant >= 4:
                memory[address("wGroup1RoomFlags") + 0x48] = 1
            if variant >= 4:
                memory[address("wGlobalFlags") + 2] = 0x04  # GLOBALFLAG_MAKU_TREE_SAVED
            elif variant & 2:
                memory[address("wGroup0RoomFlags") + room] = 1
        elif variant < 8 and variant & 4:
            # GLOBALFLAG_TEMPLE_REMAINS_FILLED_WITH_LAVA = $15.
            memory[address("wGlobalFlags") + 2] = 0x20
        memory[base:base + len(program)] = list(program)
        emulator.register_file.PC = base

    def read_label(name, length):
        bank, start_address = labels[name]
        return bytes(memory[bank, start_address:start_address + length])

    def compact(tilemap):
        return b"".join(tilemap[y * 32:y * 32 + columns] for y in range(rows))

    try:
        emulator.set_emulation_speed(0)
        emulator.hook_register(0, 0x100, start, None)
        for _ in range(120):
            emulator.tick(1, False)
            if emulator.register_file.PC == finished:
                break
        else:
            raise RuntimeError(f"{game}/{variant}: native room loader did not return")

        # Bank 3 tilemaps include the native room-specific overrides. Bank 2 is
        # the palette before presentation fades. Capture both CGB tile banks.
        tiles = read_label("w3VramTiles", 32 * rows)
        attributes = read_label("w3VramAttributes", 32 * rows)
        palette = read_label("w2TilesetBgPalettes", 64)
        graphics = b"".join(bytes(memory[bank, 0x8800:0x9800]) for bank in (0, 1))
        if not any(graphics) or not any(palette):
            raise RuntimeError(f"{game}/{variant}: native loader produced empty graphics or palettes")

        header = b"ORBG" + bytes([
            1, game_id,
            memory[address("wTilesetLayoutGroup")], memory[address("wLoadingRoom")], variant,
            memory[address("wTilesetLayout")], memory[address("wTilesetGfx")],
            memory[address("wTilesetPalette")],
        ])
        # Capture the post-load collisions, including room-specific changes.
        collisions = read_label("wRoomCollisions", 192)
        if any(value > 0x1f and value not in (0xfe, 0xff) for value in collisions):
            raise RuntimeError(f"{game}/{variant}: unrecognized native collision byte")
        collisions = b"ORCL" + header[4:] + collisions
        # Classify native room tiles separately from the wall masks. The
        # active collision set selects a terminated tile-index/type table.
        table_bank, table = labels["tileTypesTable"]
        collision_set = memory[address("wActiveCollisions")]
        pointer = memory[table_bank, table + collision_set * 2]
        pointer |= memory[table_bank, table + collision_set * 2 + 1] << 8
        types = bytearray(256)
        for _ in range(256):
            tile, terrain = memory[table_bank, pointer:pointer + 2]
            if tile == 0:
                break
            types[tile] = terrain
            pointer += 2
        else:
            raise RuntimeError("The native tile-type table did not terminate.")
        _, layout = labels["wRoomLayout"]
        terrain = bytes(types[tile] for tile in memory[layout:layout + 192])
        terrain = b"ORTR" + header[4:] + terrain
        background_header = header if not large else header[:4] + bytes((2,)) + header[5:] + bytes((columns, rows))
        pack = background_header + compact(tiles) + compact(attributes) + graphics + palette

        # Independently ask the emulator PPU for RGB pixels, rather than
        # calculating the expected reference with the C# rendering algorithm.
        memory[0, 0x9800:0x9800 + len(tiles)] = list(tiles)
        memory[1, 0x9800:0x9800 + len(attributes)] = list(attributes)
        memory[0xff68] = 0x80     # BG palette index, auto-increment
        for byte in palette:
            memory[0xff69] = byte
        memory[0xff40] = 0x81    # LCD on, signed BG tile mode, sprites/windows off
        width, height = columns * 8, rows * 8
        screen = bytearray(width * height * 3)
        seen = set()
        for y in sorted({0, height - 128}):
            for x in sorted({0, width - 160}):
                memory[0xff42] = y
                memory[0xff43] = x
                emulator.tick(3, True)
                view = emulator.screen.ndarray[:128, :160, :3].tobytes()
                for row in range(128):
                    at = ((y + row) * width + x) * 3
                    pixels = view[row * 480:(row + 1) * 480]
                    for column in range(160):
                        pixel = at + column * 3
                        expected = pixels[column * 3:column * 3 + 3]
                        if pixel in seen and screen[pixel:pixel + 3] != expected:
                            raise RuntimeError("The original PPU views disagree in their overlap.")
                        screen[pixel:pixel + 3] = expected
                        seen.add(pixel)
        if len(seen) != width * height:
            raise RuntimeError("The PPU views did not cover the full background.")
        return pack, sha256(screen).hexdigest(), collisions, terrain
    finally:
        emulator.stop(save=False)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ages", type=Path)
    parser.add_argument("seasons", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    if version("pyboy") != "2.9.0":
        raise RuntimeError("Install the pinned PyBoy 2.9.0 dependency.")

    captures = {}
    with tempfile.TemporaryDirectory() as work:
        for game, source in (("ages", args.ages), ("seasons", args.seasons)):
            expected, _, _, variants = PINS[game]
            data = source.read_bytes()
            if len(data) != 0x100000 or md5(data, usedforsecurity=False).hexdigest() != expected:
                raise ValueError(f"{game}: ROM does not match the pinned build")
            rom = Path(work) / (game + ".gbc")
            rom.write_bytes(data)
            # Do not let the emulator create or load a save next to the source ROM.
            symbols = source.with_suffix(".sym").read_text(encoding="utf-8")
            for variant in range(variants):
                name = f"{game}-bg-{variant}.orbg"
                background, digest, collisions, terrain = capture(rom, symbols, game, variant)
                captures[name] = background, digest
                captures[f"{game}-collision-{variant}.orcl"] = collisions, sha256(collisions[12:]).hexdigest()
                captures[f"{game}-terrain-{variant}.ortr"] = terrain, sha256(terrain[12:]).hexdigest()

            extra = ((4, 0x38, 0), (5, 0x48, 0), (6, 0x04, 4), (7, 0x03, 4), (8, 0x02, 4), (9, 0x01, 4), (10, 0x05, 6), (11, 0x09, 4), (12, 0x48, 1), (13, 0x0d, 4), (14, 0x0c, 4), (15, 0x0a, 4), (16, 0x0b, 4), (17, 0x08, 4), (18, 0x06, 4), (19, 0x07, 4), (20, 0x38, 1)) if game == "ages" else ((8, 0x15, 0), (9, 0x24, 0), (10, 0x06, 4), (11, 0xd4, 0), (12, 0x04, 4))
            for variant, room, group in extra:
                background, digest, collisions, terrain = capture(rom, symbols, game, variant, room, group)
                captures[f"{game}-bg-{variant}.orbg"] = background, digest
                captures[f"{game}-collision-{variant}.orcl"] = collisions, sha256(collisions[12:]).hexdigest()
                captures[f"{game}-terrain-{variant}.ortr"] = terrain, sha256(terrain[12:]).hexdigest()

    args.output.mkdir(parents=True, exist_ok=True)
    for name, (payload, digest) in captures.items():
        path = args.output / name
        temporary = path.with_suffix(".tmp")
        temporary.write_bytes(payload)
        temporary.replace(path)
        print(f"{name} {digest}")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (OSError, ValueError, RuntimeError, KeyError) as error:
        sys.exit(str(error))
