"""Walk up and flip original fixed beetles with the wooden shield, in both games."""
import argparse
from hashlib import sha256
from io import BytesIO
from pathlib import Path

from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprites
from verify_dungeon_treasure import load_room

CASES = {
    # Dungeon, dry entry, facing, walk button, walking duration, flipped update.
    "ages": (0x0444, 0x55, 0, 0x40, 5, 25),
    "seasons": (0x0443, 0x85, 3, 0x20, 2, 5),
}
REFERENCE = {
    "ages": "2dfb4f61861b24f82b2d69493d7a46c0f23b2968323f505b33bd44a126c61542",
    "seasons": "a73f5e3c0fcac2e8a3d77005b09d6826ce4b62a4597ccea91229d532be4a72f6",
}
RIGHTING = {
    "ages": "e8e25c3afd4762f0a9b05848d1b01f982028b845dd8aec6c48aae59bf633c837",
    "seasons": "498bb2bb314b392fd73bcd2e924ba13d344b43a020c3e2ce4a386a7543a9fc19",
}
SEED = 0x5070
FIELDS = (4, 6, 7, 9, 0x10, 0x0a, 0x0b, 0x0c, 0x0d, 0x0e, 0x0f, 0x14, 0x15, 0x20, 0x29)


def verify(game, rom, art_directory):
    room, start, facing, walk_key, steps, flip = CASES[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        w, r, m = native.write, native.read, native.memory
        actors = tuple(slot for slot in range(0xd080, 0xe000, 0x100) if m[1, slot])
        assert len(actors) == (3 if game == "ages" else 2) and all(m[1, slot + 1] == 0x14 for slot in actors)
        rng = native.labels["hRng1"][1]
        m[rng:rng + 2] = list(SEED.to_bytes(2, "little"))
        px, py = (start & 15) * 16 + 8, (start >> 4) * 16 + 8
        assert m[native.labels["wRoomCollisions"][1] + start] == 0
        for offset, value in ((0, 1), (4, 1), (8, facing), (11, py), (13, px), (0x1a, 0xc1),
                              (0x24, 0xc0), (0x26, 6), (0x27, 6), (0x29, 1)):
            m[1, 0xd000 + offset] = value
        for label, value in (("wDisabledObjects", 0), ("wInventoryB", 1), ("wShieldLevel", 1), ("wLinkHealth", 12)):
            w(label, value)
        native.run("animateLinkStanding")

        trace = bytearray()
        previous = 0
        for tick in range(flip + 54):
            keys = walk_key if tick < steps else 2
            for label, value in (("wFrameCounter", tick), ("wKeysPressed", keys),
                                 ("wKeysJustPressed", keys & ~previous), ("wGameKeysJustPressed", keys & ~previous)):
                w(label, value)
            previous = keys
            for label in ("updateSpecialObjects", "updateItems", "setEnemyTargetToLinkPosition", "updateEnemies",
                          "updateInteractions", "updateParts", "loadLinkAndCompanionAnimationFrame", "updateItemsPost",
                          "checkEnemyAndPartCollisionsIfTextInactive"):
                native.run(label)
            assert r("wLinkHealth") == 12, (game, tick)
            assert (m[1, actors[0] + 4] == 11) == (tick >= flip), (game, tick)
            if tick == 0:
                verify_sword(native, actors, flipped=False)
                verify_body(native, actors, flipped=False)
            if tick == flip - 1:
                assert m[1, actors[0] + 0x2a] == 0x81
                recoil = 12 if game == "ages" else 8
                assert tuple(m[1, 0xd000 + offset] for offset in (0x25, 0x2b, 0x2c, 0x2d)) == (0, 0xf1, recoil, 19)
            if tick == flip + 50:
                assert m[1, actors[0] + 0x2d] == 0
            trace.extend(m[1, 0xd00a:0xd00e])
            trace.extend(m[rng:rng + 2])
            for actor in actors:
                trace.extend(m[1, actor + field] for field in FIELDS)
                trace.extend((1 if m[1, actor + 4] == 11 and m[1, actor + 0x2d] else 0,))
        verify_righting(native, actors, flip + 54)
        verify_sword(native, actors, flipped=True)
        verify_body(native, actors, flipped=True)
        digest = sha256(trace).hexdigest()
        assert digest == REFERENCE[game], (game, digest)
        if art_directory is not None:
            poses = capture_poses(native, actors[0])
            art_directory.mkdir(parents=True, exist_ok=True)
            out = art_directory / f"{game}-spiked-beetle.orbe"
            temporary = out.with_suffix(".tmp")
            temporary.write_bytes(b"ORBE\x01" + bytes((1 if game == "ages" else 2,)) + poses)
            temporary.replace(out)
        print(f"{game} ${room:04x}: shield flip at update {flip}, {tick + 1} updates SHA256={digest}")


def verify_righting(native, actors, frame):
    """Continue the settled first actor without another beetle interrupting Link."""
    snapshot = BytesIO()
    native.emulator.save_state(snapshot)
    m, w = native.memory, native.write
    slot = actors[0]
    try:
        for actor in actors[1:]:
            m[1, actor] = 0
        data = bytearray()
        states = []
        for tick in range(220):
            w("wFrameCounter", (frame + tick) & 255)
            native.run("setEnemyTargetToLinkPosition")
            native.run("updateEnemies")
            state = m[1, slot + 4]
            if not states or states[-1] != state:
                states.append(state)
            data.extend(m[1, slot + field] for field in FIELDS)
        assert states[:3] == [11, 12, 8] or states[:3] == [11, 12, 9], states
        digest = sha256(data).hexdigest()
        assert digest == RIGHTING[native.name], (native.name, digest)
    finally:
        snapshot.seek(0)
        native.emulator.load_state(snapshot)


def verify_sword(native, actors, flipped):
    """Probe the same ordinary sword tap against the shell and the overturned beetle."""
    snapshot = BytesIO()
    native.emulator.save_state(snapshot)
    m, w = native.memory, native.write
    slot = actors[0]
    try:
        for actor in actors[1:]:
            m[1, actor] = 0
        for label, value in (("wInventoryA", 5), ("wInventoryB", 0), ("wUsingShield", 0),
                             ("wSwordLevel", 1), ("wLinkHealth", 12), ("wActiveRing", 0xff)):
            w(label, value)
        x, y = m[1, slot + 0x0d], m[1, slot + 0x0b]
        for offset, value in ((4, 1), (8, 3), (10, 0), (11, y), (12, 0), (13, x + 17),
                              (0x25, 0), (0x2a, 0), (0x2b, 0), (0x2c, 0), (0x2d, 0)):
            m[1, 0xd000 + offset] = value
        native.run("animateLinkStanding")
        result = []
        for tick in range(12):
            w("wFrameCounter", tick)
            w("wKeysPressed", int(tick == 0))
            for label in ("updateSpecialObjects", "updateItems", "loadLinkAndCompanionAnimationFrame",
                          "updateItemsPost", "checkEnemyAndPartCollisionsIfTextInactive"):
                native.run(label)
            if m[1, slot + 0x2a] & 0x80:
                result.append((tick, m[1, slot + 0x29], m[1, 0xd02c], m[1, 0xd02d],
                               tuple(m[1, slot + i] for i in (0x2a, 0x2b, 0x2c, 0x2d))))
                break
        expected = (3, 0, 0, 0, (0x84, 16, 24, 8)) if flipped else (3, 2, 0, 0, (0x84, 0xe4, 0, 0))
        assert result == [expected], (native.name, flipped, result)
    finally:
        snapshot.seek(0)
        native.emulator.load_state(snapshot)


def verify_body(native, actors, flipped):
    snapshot = BytesIO()
    native.emulator.save_state(snapshot)
    m, w = native.memory, native.write
    slot = actors[0]
    try:
        for actor in actors[1:]:
            m[1, actor] = 0
        w("wUsingShield", 0)
        x, y = m[1, slot + 0x0d], m[1, slot + 0x0b]
        for offset, value in ((10, 0), (11, y), (12, 0), (13, x + 9), (0x25, 0), (0x2a, 0),
                              (0x2b, 0), (0x2c, 0), (0x2d, 0)):
            m[1, 0xd000 + offset] = value
        native.run("checkEnemyAndPartCollisionsIfTextInactive")
        result = tuple(m[1, 0xd000 + offset] for offset in (0x25, 0x2b, 0x2c, 0x2d))
        assert result == (0xfc, 0x22, 8, 15), (native.name, flipped, result)
    finally:
        snapshot.seek(0)
        native.emulator.load_state(snapshot)


def capture_poses(native, slot):
    native.write("hActiveObjectType", 0x80)
    native.write("hActiveObject", slot >> 8)
    payload = bytearray()
    for animation, duration in ((0, 16), (1, 8)):
        native.run("enemySetAnimation", argument=animation, object_page=slot >> 8)
        seen = {}
        for _ in range(duration * 2 + 1):
            key = native.memory[1, slot + 0x1e]
            if key not in seen:
                seen[key] = capture_sprites(native, (slot,))
            native.run("enemyAnimate", object_page=slot >> 8)
        assert len(seen) == 2, (animation, tuple(seen))
        payload.extend(b"".join(seen.values()))
    return bytes(payload)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, args.art_directory)
