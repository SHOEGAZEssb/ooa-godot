"""Verify Pegasus-boosted Roc's Feather jumps over original two-tile gaps."""

import argparse
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS
from verify_dungeon_treasure import load_room

CASES = {"ages": (0x0412, 0x95), "seasons": (0x042b, 0x63)}


def verify(game, rom, boosted):
    room, start = CASES[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        memory = native.memory
        labels = native.labels
        for field, value in (("enabled", 1), ("state", 1), ("direction", 1), ("yh", (start & 0xf0) + 8),
                             ("xh", (start & 15) * 16 + 8), ("collisionType", 0xc1), ("visible", 0x80),
                             ("collisionRadiusY", 6), ("collisionRadiusX", 6)):
            memory[1, labels[f"w1Link.{field}"][1]] = value
        memory[1, 0xd029] = 1
        for key, value in (("wInventoryA", 0x19), ("wInventoryB", 0x17), ("wSeedSatchelLevel", 1),
                           ("wSatchelSelectedSeeds", 2), ("wNumPegasusSeeds", 3)):
            native.write(key, value)
        if "wFeatherLevel" in labels:
            native.write("wFeatherLevel", 1)
        native.run("animateLinkStanding")

        trace = bytearray()
        previous = 0
        for tick in range(1, 63 if boosted else 37):
            keys = (0x10 if 2 <= tick <= 36 else 0) | (1 if boosted and tick == 1 else 2 if tick == 2 else 0)
            for key, value in (("wFrameCounter", tick - 1), ("wKeysPressed", keys),
                               ("wKeysJustPressed", keys & ~previous), ("wGameKeysJustPressed", keys & ~previous)):
                native.write(key, value)
            previous = keys
            for label in ("updateSpecialObjects", "updateItems", "updateInteractions", "loadLinkAndCompanionAnimationFrame"):
                native.run(label)
            phase = native.read("wLinkInAir")
            if boosted:
                assert phase == (2 if 2 <= tick <= 31 else 0) and native.read("wLinkForceState") == 0, (game, tick)
            trace.append(phase)
            trace.extend(bytes(memory[1, 0xd00a:0xd010]))
        shore_column = (start & 15) + 3
        column = memory[1, 0xd00d] >> 4
        if not boosted:
            assert column < shore_column and native.read("wActiveTileType") == 1, (game, room, column)
            print(f"{game} ${room:04x}: the unboosted jump falls short")
            return
        assert column == shore_column, (game, room, column)
        print(f"{game} ${room:04x}: 62 boosted jump updates SHA256={sha256(trace).hexdigest()}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, boosted=True)
    verify(args.game, args.rom, boosted=False)
