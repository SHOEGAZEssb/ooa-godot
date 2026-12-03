"""Run native room/tileset selection across the complete logical room directory."""
import argparse
from hashlib import sha256
from importlib.metadata import version
from pathlib import Path

from native_lookup import NativeLookup, PINS

FIELDS = (
    "wLoadingRoom", "wActiveCollisions", "wDungeonIndex", "wTilesetFlags", "wTilesetUniqueGfx", "wTilesetGfx",
    "wTilesetPalette", "wTilesetLayout", "wTilesetLayoutGroup", "wTilesetAnimation",
)


def verify(game, source):
    trace = bytearray()
    cases = ((mode, group) for mode in range(2 if game == "ages" else 4)
             for group in range(2 if game == "ages" and mode else 8))
    def sweep(mode, group, rooms):
        entries = {}
        with NativeLookup(game, source, PINS[game]) as native:
            native.run("getChestData")
            native.write("wAnimalCompanion", 0x0b)  # default layout for Ages' Nuun Highlands
            flags = native.labels["wGroup0RoomFlags"][1]
            for room in rooms:
                native.write("wRoomStateModifier", mode if game == "seasons" else 0)
                native.write("wActiveGroup", group)
                native.write("wActiveRoom", room)
                flag_address = flags + group * 256 + room
                if game == "ages" and group < 2:
                    native.memory[flag_address] = mode
                if game == "ages":
                    native.write("wLoadingRoomPack", 0)
                native.write("wLoadingRoom", room)
                native.run("loadTilesetData")
                entries[room] = bytes(native.read(field) for field in FIELDS)
                if game == "ages" and group < 2:
                    native.memory[flag_address] = 0
        return entries

    for mode, group in cases:
        for row in sweep(mode, group, range(256)).values():
            trace.extend(row)
    print(f"{game}: {len(trace) // len(FIELDS)} native room selections, SHA-256 {sha256(trace).hexdigest()}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ages", type=Path)
    parser.add_argument("seasons", type=Path)
    args = parser.parse_args()
    if version("pyboy") != "2.9.0":
        raise RuntimeError("Install the pinned PyBoy 2.9.0 dependency.")
    for name in PINS:
        verify(name, getattr(args, name))
