"""Trace ordinary cracked-floor collapse and room-local recovery in both Oracle games."""
import argparse
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS
from verify_dungeon_treasure import load_room

CASES = {
    # Dungeon, dry entry tile, trace SHA-256 for waiting and early retreat.
    "ages": (0x0478, 0x4c, ("559630d5f3ea79501aa7d5387686e95b3ebddef3477f53f836a6ca247b75cfad", "4ecd3a22bd468620cd2410cfe400c3fb180f212728d0e671eb1984824ed1318f")),
    "seasons": (0x0420, 0x19, ("c9d2331c00cee1da74c6d48d9969a933a6daa28c3fb1a36a418bd3f430dac1a6", "b0d2794adb6133be44747054c72c3bee159b173ec653baa6485706b230dca28f")),
}
ROUTES = (((0x10, 15), (0, 95)),
          ((0x10, 15), (0, 12), (0x20, 15), (0, 20), (0x10, 15), (0, 95)))


def verify(game, rom, retreat):
    room, start, digests = CASES[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        w, r, m = native.write, native.read, native.memory
        x, y = (start & 15) * 16 + 8, (start >> 4) * 16 + 8
        for offset, value in ((0, 1), (4, 1), (8, 1), (11, y), (13, x), (0x1a, 0xc1),
                              (0x24, 0x80), (0x26, 6), (0x27, 6), (0x29, 1)):
            m[1, 0xd000 + offset] = value
        for label, value in (("wLinkHealth", 12), ("wLinkLocalRespawnX", x),
                             ("wLinkLocalRespawnY", y), ("wEnteredWarpPosition", 0xff)):
            w(label, value)
        native.run("animateLinkStanding")
        native.run("resetCamera")
        tile = native.labels["wRoomLayout"][1] + start + 1
        collision = native.labels["wRoomCollisions"][1] + start + 1
        assert m[tile] == 0x4d and m[collision] == 0

        trace = bytearray()
        phases = {}
        tick, previous = 0, 0
        for keys, duration in ROUTES[retreat]:
            for _ in range(duration):
                for label, value in (("wFrameCounter", tick), ("wKeysPressed", keys),
                                     ("wKeysJustPressed", keys & ~previous), ("wGameKeysJustPressed", keys & ~previous)):
                    w(label, value)
                for label in ("updateSpecialObjects", "updateInteractions", "updateParts", "loadLinkAndCompanionAnimationFrame"):
                    native.run(label)
                previous = keys

                phase = m[1, 0xd005] + 1 if m[1, 0xd004] == 2 else 0
                phases.setdefault(phase, tick)
                changed = tick >= (101 if retreat else 39)
                assert (m[tile], m[collision]) == ((0xf3, 0x10) if changed else (0x4d, 0))
                trace.extend(m[1, 0xd00a:0xd00e])
                trace.extend((m[tile], m[collision], phase, r("wLinkHealth")))
                tick += 1

        assert phases == ({0: 0, 1: 101, 2: 102, 3: 139, 4: 141} if retreat else
                          {0: 0, 1: 39, 2: 40, 3: 77, 4: 79}), phases
        assert (m[1, 0xd00d], m[1, 0xd00b], r("wLinkHealth")) == (x, y, 10)
        load_room(native, game, room)
        assert (m[tile], m[collision]) == (0x4d, 0), "reloading didn't restore the cracked tile"

        digest = sha256(trace).hexdigest()
        assert digest == digests[retreat], (game, retreat, digest)
        print(f"{game} ${room:04x}: retreat={retreat}, {tick} updates, SHA256={digest}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    args = parser.parse_args()
    for retreat in (False, True):
        verify(args.game, args.rom, retreat)
