"""Walk onto the shared floor-spike terrain in each original Oracle ROM."""

import argparse
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS
from verify_dungeon_treasure import load_room

CASES = {
    # Room, dry spawn, native trace SHA-256.
    "ages": (0x049a, 0x48, "1d2187a8873d0c3ce416ea9115939ec40f623c12a1aa48ec87c1c933aebd50c3"),
    "seasons": (0x0429, 0x44, "332f796186a487e9adc2f56b49ce40ba06fae957020219fdec18872cab0d9c33"),
}
ROUTE = ((0x10, 13), (0, 18), (0x10, 16), (0x20, 8), (0, 8), (0x10, 16), (0, 21))


def verify(game, rom):
    room, start, expected = CASES[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        read, write, memory = native.read, native.write, native.memory
        write("wLinkHealth", 12)
        x, y = (start & 15) * 16 + 8, (start >> 4) * 16 + 8
        for offset, value in ((0, 1), (4, 1), (8, 1), (11, y), (13, x), (0x1a, 0xc1),
                              (0x24, 0x80), (0x26, 6), (0x27, 6), (0x29, 1)):
            memory[1, 0xd000 + offset] = value
        native.run("animateLinkStanding")

        hits = []
        trace = bytearray()
        tick, previous, health = 0, 0, 12
        for keys, duration in ROUTE:
            for _ in range(duration):
                for label, value in (("wFrameCounter", tick), ("wKeysPressed", keys),
                                     ("wKeysJustPressed", keys & ~previous), ("wGameKeysJustPressed", keys & ~previous)):
                    write(label, value)
                native.run("updateSpecialObjects")
                previous = keys

                remaining = read("wLinkHealth")
                fields = tuple(read("w1Link." + field) for field in
                               ("invincibilityCounter", "knockbackAngle", "knockbackCounter", "adjacentWallsBitset"))
                if health != remaining:
                    assert read("wActiveTileType") == 0x0d
                    hits.append((tick, remaining, *fields[:3]))
                    health = remaining
                trace.extend(memory[1, 0xd00a:0xd00e])
                trace.extend((health, *fields))
                tick += 1

        assert hits == [(8, 10, 39, 24, 9), (48, 8, 39, 8, 9), (88, 6, 39, 239, 9)], (game, hits)
        digest = sha256(trace).hexdigest()
        assert digest == expected, (game, digest)
        print(f"{game} ${room:04x}: {tick} updates, three hits, SHA256={digest}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom)
