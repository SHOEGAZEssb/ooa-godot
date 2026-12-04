"""Trace fixed Pols Voice hops and an actual inventory bomb in both original games."""
import argparse
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprites
from verify_dungeon_treasure import load_room

CASES = {
    "ages": (0x0457, 0x58, "9ad52bb4671b075afff9bc432a451cc0b707251cd48ef96363bd0a84c70c68a3"),
    "seasons": (0x0459, 0x56, "27212de53df035a0d95677711a0f9ef397f824903e15c56fd678d4dc016ab746"),
}
FIELDS = (4, 6, 9, 10, 11, 12, 13, 14, 15, 0x14, 0x15, 0x29)


def verify(game, rom, art_directory):
    room, start, expected = CASES[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        w, r, m = native.write, native.read, native.memory
        actors = tuple(slot for slot in range(0xd080, 0xe000, 0x100) if m[1, slot] and m[1, slot + 1] == 0x23)
        assert len(actors) == 2 and r("wDungeonIndex") == 3
        assert m[native.labels["wRoomCollisions"][1] + start] == 0
        x, y = (start & 15) * 16 + 8, (start >> 4) * 16 + 8
        rng = native.labels["hRng1"][1]
        m[rng:rng + 2] = list((0x5070).to_bytes(2, "little"))
        for offset, value in ((0, 1), (4, 1), (8, 1), (11, y), (13, x), (0x1a, 0xc1),
                              (0x24, 0x80), (0x26, 6), (0x27, 6), (0x29, 1)):
            m[1, 0xd000 + offset] = value
        for label, value in (("wInventoryA", 3), ("wNumBombs", 3), ("wDisabledObjects", 0), ("wLinkHealth", 12)):
            w(label, value)
        native.run("animateLinkStanding")

        trace = bytearray()
        poses = {}
        for tick in range(160):
            keys = int(tick in (0, 23))
            for label, value in (("wFrameCounter", tick), ("wKeysPressed", keys),
                                 ("wKeysJustPressed", keys), ("wGameKeysJustPressed", keys)):
                w(label, value)
            for label in ("updateSpecialObjects", "updateItems", "setEnemyTargetToLinkPosition", "updateEnemies",
                          "updateInteractions", "updateParts"):
                native.run(label)
            if r("wLinkGrabState") & 0x80:
                native.run("updateGrabbedObjectPosition")
            for label in ("loadLinkAndCompanionAnimationFrame", "updateItemsPost",
                          "checkEnemyAndPartCollisionsIfTextInactive"):
                native.run(label)
            if art_directory is not None:
                state = m[1, actors[0] + 4]
                if state in (8, 9) and state not in poses and m[1, actors[0] + 0x29] > 0:
                    poses[state] = capture_sprites(native, (actors[0],))

            assert m[1, actors[0] + 0x29] == (3 if tick < 134 else 0), (game, tick)
            assert m[1, actors[1] + 0x29] == 3, (game, tick)
            assert r("wLinkHealth") == (12 if tick < 116 else 10), (game, tick)
            radius = m[1, 0xd726] if m[1, 0xd724] & 0x80 else 0
            if tick < 135:
                trace.extend(m[1, 0xd00a:0xd00e])
                trace.extend((r("wLinkHealth"), radius))
                trace.extend(m[rng:rng + 2])
                for actor in actors:
                    trace.extend(m[1, actor + field] for field in FIELDS)
            assert bool(m[1, actors[0]]) == (tick < 151)
        digest = sha256(trace).hexdigest()
        assert digest == expected, (game, digest)
        if art_directory is not None:
            art_directory.mkdir(parents=True, exist_ok=True)
            out = art_directory / f"{game}-pols-voice.orpv"
            temporary = out.with_suffix(".tmp")
            temporary.write_bytes(b"ORPV\x01" + bytes((1 if game == "ages" else 2,)) + poses[9] + poses[8])
            temporary.replace(out)
        print(f"{game} ${room:04x}: 135 updates through the bomb hit, SHA256={digest}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, args.art_directory)
