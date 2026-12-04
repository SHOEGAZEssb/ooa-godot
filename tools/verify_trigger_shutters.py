"""Measure the ordinary trigger shutter in one imported room from each ROM."""
import argparse
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS

ACTOR = 0xd240
UPDATES = 60
ROOMS = {"ages": (0x22, 5, 0x5e, 0x79), "seasons": (0x7d, 4, 0x08, 0x78)}


def capture(game, source):
    room, subtype, tile, closed = ROOMS[game]
    trace = bytearray()
    for start in range(2, 9):
        with NativeLookup(game, source, PINS[game]) as native:
            native.run("getChestData")
            memory = native.memory
            layout = native.labels["wRoomLayout"][1]
            collision = native.labels["wRoomCollisions"][1]
            table_bank, table = native.labels["w3TileCollisions"]
            memory[table_bank, table + closed] = 15
            memory[table_bank, table + 0xa0] = 0
            memory[1, 0xd00b] = 0x38
            memory[1, 0xd00d] = 0x28
            memory[1, 0xd026:0xd028] = [6, 6]
            for label, value in (("wActiveGroup", 4), ("wActiveRoom", room), ("wScrollMode", 1), ("wPaletteThread_mode", 0)):
                native.write(label, value)
            memory[1, ACTOR:ACTOR + 0x40] = [0] * 0x40
            memory[1, ACTOR:ACTOR + 4] = [1, 0x1e, subtype, 0]
            memory[1, ACTOR + 0x0b] = tile
            native.write("wcc93", 0)
            memory[layout + tile] = closed
            memory[collision + tile] = 15
            for update in range(UPDATES):
                native.write("wActiveTriggers", int(start <= update < 23 or update >= 37))
                native.write("hActiveObject", ACTOR >> 8)
                native.write("hActiveObjectType", 0x40)
                native.run("interactionCode1e", object_page=ACTOR >> 8)
                trace.extend((memory[layout + tile], memory[collision + tile]))
    return trace


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=ROOMS)
    parser.add_argument("rom", type=Path)
    parser.add_argument("output", type=Path, nargs="?")
    args = parser.parse_args()
    result = capture(args.game, args.rom)
    if args.output is not None:
        args.output.write_bytes(result)
    print(f"{args.game}: {len(result) // 2} native shutter updates, SHA-256 {sha256(result).hexdigest()}")
