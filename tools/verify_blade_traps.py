"""Trace ordinary blue blade traps after walking through native dungeon rooms."""
import argparse
from hashlib import sha256
from io import BytesIO
from pathlib import Path

from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprites
from verify_dungeon_treasure import load_room

FIXTURES = {
    # Room, dry start, fixed actor (Y, X) in native slot order.
    "ages": (0x0470, 0x33, ((152, 40), (24, 40), (152, 72), (24, 72))),
    "seasons": (0x040e, 0x44, ((24, 56), (152, 56))),
}
REFERENCE = {
    "ages": "afe67e29be4bfa832637e8312b4c29f6eb566a751c11de2dadaa2f6126324760",
    "seasons": "1af992fb7142d19b284c7810b4f4c959fe1aa458fbd5ae603c6c279e50725f24",
}
UPDATES = 144


def verify(game, rom, art_directory):
    room, start, placements = FIXTURES[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        w, m = native.write, native.memory
        x, y = (start & 15) * 16 + 8, (start >> 4) * 16 + 8
        actors = tuple(slot for slot in range(0xd080, 0xe000, 0x100) if m[1, slot] and m[1, slot + 1] == 0x0e)
        actual = tuple(tuple(m[1, slot + field] for field in (1, 2, 11, 13)) for slot in actors)
        assert actual == tuple((0x0e, 1, py, px) for py, px in placements), (game, actual)
        collision = native.labels["wRoomCollisions"][1]
        assert m[collision + start] == 0
        link = 0xd000
        for offset, value in ((0, 1), (4, 1), (8, 3), (11, y), (13, x), (0x1a, 0xc1),
                              (0x24, 0x80), (0x26, 6), (0x27, 6), (0x29, 1)):
            m[1, link + offset] = value
        native.run("animateLinkStanding")

        trace = bytearray()
        states = {slot: {} for slot in actors}
        artwork = None
        for tick in range(UPDATES):
            w("wFrameCounter", tick)
            w("wKeysPressed", 0x20 if 5 <= tick < 10 else 0x10 if 12 <= tick < 17 else 0)
            native.run("updateSpecialObjects")
            native.run("setEnemyTargetToLinkPosition")
            native.run("updateEnemies")
            trace.extend(m[1, link + 10:link + 14])
            for slot in actors:
                state = m[1, slot + 4]
                states[slot].setdefault(state, tick)
                trace.extend((state, m[1, slot + 9], m[1, slot + 6]))
                trace.extend(m[1, slot + 10:slot + 14])
            if tick == 2:
                verify_contact(native, actors[0])
                verify_blocked_lane(native, min(actors, key=lambda actor: m[1, actor + 11]), y)
                if art_directory is not None:
                    artwork = capture_sprites(native, (actors[0],))
            if tick == 45 and artwork is not None:
                assert capture_sprites(native, (actors[0],)) == artwork
        moved = [row for row in states.values() if 10 in row]
        assert len(moved) == 2 and all(row[10] == 7 and row[11] == 45 and row[12] in (121, 122)
                                       for row in moved), states
        digest = sha256(trace).hexdigest()
        assert digest == REFERENCE[game], (game, digest)
        if artwork is not None:
            art_directory.mkdir(parents=True, exist_ok=True)
            out = art_directory / f"{game}-blue-blade-trap.orbt"
            temporary = out.with_suffix(".tmp")
            temporary.write_bytes(b"ORBT\x01" + bytes((1 if game == "ages" else 2,)) + artwork)
            temporary.replace(out)
        print(f"{game} ${room:04x}: {len(actors)} blue blade traps, {UPDATES} updates, SHA256={digest}")


def verify_blocked_lane(native, actor, target_y):
    """A nonzero corner mask blocks the whole trigger lane, without changing its adjacent probes."""
    snapshot = BytesIO()
    native.emulator.save_state(snapshot)
    m = native.memory
    try:
        x = m[1, actor + 13]
        native.write("hEnemyTargetX", x)
        native.write("hEnemyTargetY", target_y)
        tile = native.labels["wRoomCollisions"][1] + (target_y & 0xf0) + (x >> 4)
        assert m[tile] == 0
        m[tile] = 1
        native.run("updateEnemies")
        assert m[1, actor + 4] == 9, "trap charged through an obstructed lane"
        m[tile] = 0
        native.run("updateEnemies")
        assert m[1, actor + 4] == 10, "clear lane did not trigger a charge"
    finally:
        snapshot.seek(0)
        native.emulator.load_state(snapshot)


def verify_contact(native, actor):
    """Probe body contact separately without forcing Link's walking trace into the trap."""
    snapshot = BytesIO()
    native.emulator.save_state(snapshot)
    m = native.memory
    try:
        m[1, 0xd00b] = m[1, actor + 11]
        assert bytes(m[1, actor + 0x26:actor + 0x29]) == b"\x04\x04\xfc"
        m[1, 0xd00d] = m[1, actor + 13] + 10
        native.run("checkEnemyAndPartCollisionsIfTextInactive")
        assert m[1, 0xd02b] == 0, "positive hitbox edge should miss"
        m[1, 0xd00d] -= 1
        native.run("checkEnemyAndPartCollisionsIfTextInactive")
        assert m[1, actor + 0x2a] == 0x80
        assert bytes(m[1, 0xd02b:0xd02e]) == b"\x22\x08\x0f"
    finally:
        snapshot.seek(0)
        native.emulator.load_state(snapshot)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, args.art_directory)
