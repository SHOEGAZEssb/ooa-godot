"""Walk onto the original top-down ice and measure inertia, turning, and walls."""
import argparse
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS
from verify_dungeon_treasure import load_room

CASES = {"ages": (0x0590, 0x52), "seasons": (0x0578, 0x23)}
ROUTES = (
    ((0x10, 19), (0, 18), (0x20, 18), (0, 30), (0x40, 30), (0, 30)),
    ((0x10, 19), (0x90, 24), (0x80, 40), (0, 28), (0x40, 28)),
)
FIELDS = ("x", "xh", "y", "yh", "angle", "direction", "speed", "adjacentWallsBitset")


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
                slippery = bool(read("wIsTileSlippery") & 0x40)
                fields = tuple(read("w1Link." + field) for field in FIELDS)
                if tick < 8:
                    assert not slippery and fields[1] == x + tick + 1 and fields[3] == y
                elif tick < 20:
                    assert slippery, (game, tick, fields)
                trace.extend((*fields, slippery))
                if observe is not None:
                    observe(tick, fields, slippery)
                tick += 1
        return sha256(trace).hexdigest()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    args = parser.parse_args()
    for i, route in enumerate(ROUTES, 1):
        print(f"{args.game} route {i}: {sum(n for _, n in route)} original updates, SHA256={walk(args.game, args.rom, route)}")
