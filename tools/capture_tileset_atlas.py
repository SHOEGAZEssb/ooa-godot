"""Capture reusable CGB metatile mappings, tile graphics and palettes from a base tileset."""
import argparse
from hashlib import sha256
from importlib.metadata import version
from pathlib import Path

from native_lookup import NativeLookup, PINS

FIELDS = ("wTilesetFlags", "wTilesetUniqueGfx", "wTilesetGfx", "wTilesetPalette", "wTilesetLayout", "wTilesetAnimation")


def capture(game, source, group, room, season, output):
    with NativeLookup(game, source, PINS[game]) as native:
        native.run("getChestData")
        native.write("wActiveGroup", group)
        native.write("wActiveRoom", room)
        native.write("wRoomStateModifier", season)
        native.write("wAnimalCompanion", 0x0b)
        native.run("loadPaletteHeader", argument=0x0f)
        native.run("loadScreenMusicAndSetRoomPack")
        native.run("loadTilesetData")
        native.run("loadTilesetGraphics")
        native.run("loadTilesetLayout")

        def read_block(label, length):
            bank, address = native.labels[label]
            return bytes(native.memory[bank, address:address + length])

        key = bytes(native.read(field) for field in FIELDS)
        mapping = read_block("w3TileMappingData", 256 * 8)
        palettes = read_block("w2TilesetBgPalettes", 64)
        patterns = b"".join(bytes(native.memory[bank, 0x8800:0x9800]) for bank in (0, 1))
        if not any(mapping) or not any(palettes) or not any(patterns):
            raise RuntimeError("The original tileset loader returned an empty atlas.")
        pack = b"ORTA" + bytes((1, 1 if game == "ages" else 2)) + key + mapping + patterns + palettes
        output.mkdir(parents=True, exist_ok=True)
        path = output / f"{game}-atlas-{key.hex()}.orta"
        if path.exists():
            if path.read_bytes() != pack:
                raise RuntimeError(f"Different graphics share atlas key {key.hex()}; keep the room-specific override separate.")
        else:
            temp = path.with_suffix(".tmp")
            temp.write_bytes(pack)
            temp.replace(path)
        print(f"{game} ${group:02x}{room:02x} → {path.name} {sha256(pack).hexdigest()}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("rooms", nargs="+", help="one or more logical room IDs: GGII in hexadecimal")
    parser.add_argument("--season", type=int, choices=range(4), default=0)
    args = parser.parse_args()
    if version("pyboy") != "2.9.0":
        raise RuntimeError("Install the pinned PyBoy 2.9.0 dependency.")
    if args.game == "ages" and args.season != 0:
        parser.error("Seasons are only available in Oracle of Seasons.")
    for value in args.rooms:
        if len(value) != 4 or any(digit not in "0123456789abcdefABCDEF" for digit in value):
            parser.error("Expected a four-digit hexadecimal room address, GGII.")
        room = int(value, 16)
        if room >> 8 >= 8:
            parser.error("Expected a logical room group from 00 to 07.")
        capture(args.game, args.rom, room >> 8, room & 255, args.season, args.output)
