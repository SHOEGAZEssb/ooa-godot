"""Extract Link's original foreground grass from the native terrain OAM routine."""
import argparse
from pathlib import Path
import struct

from capture_room_load_patch import overworld_load
from capture_scene_motion import sprite_pixels
from native_lookup import NativeLookup, PINS

SIZE = 24


def capture(native, season):
    room = 0x38 if native.name == "ages" else 0xb6
    overworld_load(native, 0, room, season, 0)
    for routine in ("loadCommonGraphics", "updateGrassAnimationModifier", "specialObjectSetOamVariables"):
        native.run(routine)
    for name, value in (("wLinkObjectIndex", 0xd0), ("hCameraX", 0), ("hCameraY", 0), ("wScrollMode", 1)):
        native.write(name, value)
    memory = native.memory
    for field, value in ((0, 1), (8, 3), (0x1a, 0xc1), (11, 72), (13, 88)):
        memory[1, 0xd000 + field] = value
    native.run("animateLinkStanding")
    native.run("loadLinkAndCompanionAnimationFrame")
    layout_cell = native.labels["wRoomLayout"][1] + 0x45
    oam_at = native.labels["wOam"][1]
    bank, palette_at = native.labels["w2TilesetSprPalettes"]
    ppu = dict(objp=bytes(memory[bank, palette_at:palette_at + 64]),
               vram=b"".join(bytes(memory[bank, 0x8000:0x9fff]) + bytes(1) for bank in (0, 1)))

    def overlay(tile, x):
        memory[layout_cell] = tile
        memory[1, 0xd00d] = x
        native.write("hOamTail", 0)
        native.run("drawAllSpritesUnconditionally")
        rows = struct.iter_unpack("4B", bytes(memory[oam_at:oam_at + native.read("hOamTail")]))
        return tuple(row for row in rows if row[2] == 0x24)

    tiles = tuple(tile for tile in range(256) if overlay(tile, 88))
    expected = (0xf8,) if native.name == "ages" else (0xf8, 0xf9)
    if tiles != expected:
        raise ValueError(f"{native.name}: unexpected native grass metatiles {tiles}.")
    frames = []
    for x in (88, 92):
        rows = overlay(tiles[0], x)
        pixels = sprite_pixels(ppu, rows, x, 72, SIZE)
        if len(rows) != 2 or not any(pixels[3::4]):
            raise ValueError("The native grass did not publish two visible sprites.")
        frames.append(pixels)
    return tiles, frames


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("assets", type=Path)
    args = parser.parse_args()
    with NativeLookup(args.game, args.rom, PINS[args.game]) as native:
        tiles, frames = capture(native, 0)
        if args.game == "seasons":
            for season in (1, 2, 3):
                season_tiles, seasonal_frames = capture(native, season)
                if season_tiles != tiles:
                    raise ValueError("The grass metatiles changed across Seasons variants.")
                frames.extend(seasonal_frames)
    game_id = 1 if args.game == "ages" else 2
    data = b"ORGC\x01" + bytes((game_id, tiles[0], len(tiles))) + b"".join(frames)
    args.assets.mkdir(parents=True, exist_ok=True)
    pack = args.assets / f"{args.game}.orgc"
    temp = pack.with_suffix(".orgc.tmp")
    temp.write_bytes(data)
    temp.replace(pack)
    print(f"{args.game}: {len(tiles)} native grass metatiles and {len(frames)} foreground poses.")
