"""Walk onto an original belt and measure displacement before input."""
import argparse
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS
from verify_dungeon_treasure import load_room

CASES = {"ages": (0x0456, 0x75), "seasons": (0x0450, 0x46)}
ROUTES = {"ages": ((0x80, 8), (0, 28), (0x10, 18), (0, 12)),
          "seasons": ((0x40, 16), (0, 22), (0x10, 22), (0, 12))}
FIELDS = ("x", "xh", "y", "yh", "angle", "direction", "adjacentWallsBitset")



def walk(game, rom, route, observe=None):
    room, start = CASES[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        read, write, memory = native.read, native.write, native.memory
        x, y = (start & 15) * 16 + 8, (start >> 4) * 16 + 8
        for offset, value in ((0, 1), (4, 1), (8, 1), (11, y), (13, x), (0x1a, 0xc1),
                              (0x24, 0x80), (0x26, 6), (0x27, 6), (0x29, 1)):
            memory[1, 0xd000 + offset] = value
        native.run("animateLinkStanding")

        trace = bytearray()
        previous = 0
        tick = 0
        for keys, count in route:
            for _ in range(count):
                write("wFrameCounter", tick)
                write("wKeysPressed", keys)
                write("wGameKeysJustPressed", keys & ~previous)
                native.run("updateSpecialObjects")
                previous = keys
                surface = read("wActiveTileType")
                fields = tuple(read("w1Link." + field) for field in FIELDS)
                trace.extend((*fields, surface))
                if observe is not None:
                    observe(tick, fields, surface)
                tick += 1
        return sha256(trace).hexdigest()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    args = parser.parse_args()
    native_route = ROUTES[args.game]
    print(f"{args.game}: {sum(n for _, n in native_route)} updates SHA256={walk(args.game, args.rom, native_route)}")
