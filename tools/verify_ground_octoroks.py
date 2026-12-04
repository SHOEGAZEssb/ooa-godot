"""Trace fixed red Octoroks and their native room part slots in both Oracle games."""
import argparse
from io import BytesIO
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprites
from verify_dungeon_treasure import load_room

FIXTURES = {
    # Room, native (Y, X) positions in actor order, first stone update.
    "ages": (0x0064, ((0x48, 0x48),), 162),
    "seasons": (0x00d4, ((0x38, 0x38), (0x18, 0x58)), 67),
}
SEED = 0x5070
UPDATES = 205
REFERENCE = {
    "ages": "87baba4675835162168a559362c9b801166c2cbec4a6e63a19316a84dda1c485",
    "seasons": "4f9721d44408bdd6b377103e19ca057ba0d881c24711b9abf352e5f8697984e8",
}
POSE_SIZE = 24


def verify(game, rom, art_directory=None):
    room, placements, first_shot = FIXTURES[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        memory = native.memory
        rng = native.labels["hRng1"][1]
        memory[rng:rng + 2] = list(SEED.to_bytes(2, "little"))
        native.write("wDisabledObjects", 0)
        memory[1, 0xd00a:0xd00e] = [0, 0x68, 0, 0x88]
        actors = tuple(slot for slot in range(0xd080, 0xe000, 0x100) if memory[1, slot])
        actual = tuple(tuple(memory[1, slot + field] for field in (1, 2, 11, 13)) for slot in actors)
        assert actual == tuple((9, 0, y, x) for y, x in placements), (game, actual)

        trace = bytearray()
        movement = bytearray()
        shot_updates = []
        last_parts = set()
        projectile = None
        for tick in range(1, UPDATES + 1):
            native.write("wFrameCounter", tick)
            native.run("setEnemyTargetToLinkPosition")
            native.run("updateEnemies")
            native.run("updateParts")
            if tick in (1, first_shot + 8):
                verify_contact(native, actors[0] if tick == 1 else 0xd0c0, tick != 1)
            trace.extend(memory[rng:rng + 2])
            movement.extend(memory[rng:rng + 2])
            for actor in actors:
                movement.extend(memory[1, actor + field] for field in (4, 6, 8, 9, 0x30))
                movement.extend(memory[1, actor + 0x0a:actor + 0x0e])
                trace.extend(memory[1, actor + field] for field in (4, 6, 8, 9, 0x30, 0x1e, 0x20))
                trace.extend(memory[1, actor + 0x0a:actor + 0x0e])
            parts = set()
            for slot in range(0xd0c0, 0xe000, 0x100):
                active = bool(memory[1, slot] and memory[1, slot + 1] == 0x18)
                if active:
                    parts.add(slot)
                    trace.extend(memory[1, slot + field] for field in (4, 6, 9, 10, 11, 12, 13, 14, 15))
                else:
                    trace.extend(bytes(9))
            if parts - last_parts:
                shot_updates.append(tick)
                if art_directory is not None and projectile is None:
                    projectile = capture_sprites(native, (min(parts - last_parts),), size=POSE_SIZE)
            last_parts = parts
        assert shot_updates == [first_shot], (game, shot_updates)
        digest = sha256(trace).hexdigest()
        assert digest == REFERENCE[game], (game, digest)
        if art_directory is not None:
            poses = capture_poses(native, actors[0])
            art_directory.mkdir(parents=True, exist_ok=True)
            target = art_directory / f"{game}-ground-octorok.orok"
            temporary = target.with_suffix(".tmp")
            temporary.write_bytes(b"OROK\x01" + bytes((1 if game == "ages" else 2,)) + poses + projectile)
            temporary.replace(target)
        print(f"{game} ${room:04x}: {len(actors)} Octoroks, shot update {first_shot}, "
              f"{UPDATES} updates, SHA256={digest}, actors={sha256(movement).hexdigest()}")


def verify_contact(native, slot, projectile):
    memory = native.memory
    state = BytesIO()
    native.emulator.save_state(state)
    try:
        # Keep the ordinary native enemy and part order. The stone has
        # separated from both actors by the time the probe approaches it.
        x, y = memory[1, slot + 13], memory[1, slot + 11]
        link = 0xd000
        for field, value in ((0, 1), (4, 1), (8, 3), (10, 0), (11, y), (12, 0), (13, x + 6),
                             (0x24, 0x80), (0x26, 6), (0x27, 6), (0x29, 1)):
            memory[1, link + field] = value
        kind = (0x18, 2, 0xfc) if projectile else (0x09, 6, 0xfe)
        assert tuple(memory[1, slot + field] for field in (1, 0x26, 0x28)) == kind
        native.run("checkEnemyAndPartCollisionsIfTextInactive")
        assert memory[1, slot + 0x2a] == 0x80
        assert bytes(memory[1, link + 0x2b:link + 0x2e]) == b"\x22\x08\x0f"
        if projectile:
            native.run("updateParts")
            assert memory[1, slot] == 0, "stone did not disappear after hitting Link"
    finally:
        state.seek(0)
        native.emulator.load_state(state)


def capture_poses(native, actor):
    memory = native.memory
    native.write("hActiveObjectType", 0x80)
    native.write("hActiveObject", actor >> 8)
    payload = bytearray()
    for direction in range(4):
        native.run("enemySetAnimation", argument=direction, object_page=actor >> 8)
        seen = {}
        for _ in range(96):
            key = memory[1, actor + 0x1e]
            if key not in seen:
                seen[key] = (memory[1, actor + 0x20], capture_sprites(native, (actor,), size=POSE_SIZE))
            native.run("enemyAnimate", object_page=actor >> 8)
        assert len(seen) == 2, (native.name, direction, tuple(seen))
        for key, (duration, pixels) in seen.items():
            payload.extend(bytes((key, duration)) + pixels)
    return bytes(payload)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, args.art_directory)
