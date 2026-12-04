"""Verify an ordinary wooden shield intercepts the original Octorok stone in both Oracle games."""
import argparse
from io import BytesIO
from pathlib import Path

from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprites
from verify_dungeon_treasure import load_room
from verify_ground_octoroks import FIXTURES, SEED

CASES = (
    (3, 2, 0, True),  # Holding B and facing the stone.
    (1, 2, 0, False),  # Guard pointed away.
    (3, 0, 0, False),  # Released shield.
    (3, 2, 1, False),  # Ordinary shield cannot be raised while swimming.
)


def verify(game, rom, art_directory):
    room, _, launch = FIXTURES[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        memory = native.memory
        write, read = native.write, native.read
        rng = native.labels["hRng1"][1]
        memory[rng:rng + 2] = list(SEED.to_bytes(2, "little"))
        write("wDisabledObjects", 0)
        memory[1, 0xd00a:0xd00e] = [0, 0x68, 0, 0x88]
        for tick in range(1, launch + 9):
            write("wFrameCounter", tick)
            native.run("setEnemyTargetToLinkPosition")
            native.run("updateEnemies")
            native.run("updateParts")

        stone, link = 0xd0c0, 0xd000
        x, y = memory[1, stone + 13], memory[1, stone + 11]
        assert memory[1, stone + 1] == 0x18 and memory[1, stone + 9] == 8
        snapshot = BytesIO()
        native.emulator.save_state(snapshot)

        def reset(facing, held, swimming):
            snapshot.seek(0)
            native.emulator.load_state(snapshot)
            for field, value in ((0, 1), (4, 1), (8, facing), (10, 0), (11, y + 6),
                                 (12, 0), (13, x + 6), (0x1a, 0xc1), (0x24, 0x80),
                                 (0x26, 6), (0x27, 6), (0x29, 1)):
                memory[1, link + field] = value
            for label, value in (("wInventoryB", 1), ("wShieldLevel", 1), ("wLinkSwimmingState", swimming),
                                 ("wGameKeysPressed", held), ("wGameKeysJustPressed", held),
                                 ("wKeysPressed", held), ("wKeysJustPressed", held)):
                write(label, value)
            native.run("checkUseItems")
            assert read("wUsingShield") == int(bool(held) and swimming == 0)

        for facing, held, swimming, blocked in CASES:
            reset(facing, held, swimming)
            native.run("checkEnemyAndPartCollisionsIfTextInactive")
            shield = native.labels["wShieldY"][1]
            assert bytes(memory[shield:shield + 4]) == bytes(
                (y + 6, x - 1 if facing == 3 else x + 12, 7, 1))
            assert memory[1, stone + 0x2a] == (0x81 if blocked else 0x80)
            damage = memory[1, link + 0x25]
            invulnerable = memory[1, link + 0x2b]
            knockback = memory[1, link + 0x2d]
            assert (damage, invulnerable, knockback) == ((0, 0, 0) if blocked else (0xfc, 0x22, 0x0f))
            native.run("updateParts")
            if blocked:
                assert tuple(memory[1, stone + field] for field in (4, 6, 9)) == (3, 32, 24)
                assert memory[1, stone + 13] == x
                native.run("updateParts")
                assert bytes(memory[1, stone + 12:stone + 16]) == bytes((0xc0, x - 1, 0x20, 0xff))
            else:
                assert memory[1, stone] == 0

        if art_directory is not None:
            poses = []
            for direction in range(4):
                reset(direction, 2, 0)
                native.run("animateLinkStanding")
                native.run("loadLinkAndCompanionAnimationFrame")
                poses.append(capture_sprites(native, (link,), size=32))
            art_directory.mkdir(parents=True, exist_ok=True)
            target = art_directory / f"{game}-wooden-shield.orwd"
            temporary = target.with_suffix(".tmp")
            temporary.write_bytes(b"ORWD\x01" + bytes((1 if game == "ages" else 2,)) + b"".join(poses))
            temporary.replace(target)
        print(f"{game} ${room:04x}: front deflection, rear hit, release and swimming match original.")


def verify_walkable(game, rom):
    room, start_tile, seed, block_frame = ((0x0064, 0x56, 0x5070, 168) if game == "ages"
        else (0x00d4, 0x12, 0x7007, 59))
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        read, write, memory = native.read, native.write, native.memory
        rng = native.labels["hRng1"][1]
        memory[rng:rng + 2] = list(seed.to_bytes(2, "little"))
        for label, value in (("wDisabledObjects", 0), ("wInventoryB", 1), ("wShieldLevel", 1)):
            write(label, value)
        px, py = (start_tile & 15) * 16 + 8, (start_tile >> 4) * 16 + 8
        assert memory[native.labels["wRoomCollisions"][1] + start_tile] == 0
        for offset, value in ((0, 1), (4, 1), (8, 2), (11, py), (13, px), (0x1a, 0xc1),
                              (0x24, 0xc0), (0x26, 6), (0x27, 6), (0x29, 1)):
            memory[1, 0xd000 + offset] = value
        native.run("animateLinkStanding")
        for tick in range(1, block_frame + 1):
            if game == "ages":
                keys = 0x80 if tick <= 16 else 0x10 if tick <= 20 else 0x20 if tick == 21 else 2
            else:
                keys = 0x10 if tick <= 8 else 2
            write("wFrameCounter", tick)
            write("wKeysPressed", keys)
            for label in ("updateSpecialObjects", "updateItems", "setEnemyTargetToLinkPosition", "updateEnemies",
                          "updateInteractions", "updateParts", "loadLinkAndCompanionAnimationFrame", "updateItemsPost",
                          "checkEnemyAndPartCollisionsIfTextInactive"):
                native.run(label)
            assert read("wLinkHealth") == 12
            assert (memory[1, 0xd0ea] == 0x81) == (tick == block_frame)
        position = (memory[1, 0xd00d], memory[1, 0xd00b])
        assert position == ((107, 104) if game == "ages" else (48, 24))
        native.run("updateParts")
        assert (memory[1, 0xd0c4], memory[1, 0xd0c6], memory[1, 0xd0c9]) == (3, 32, 24 if game == "ages" else 8)
        print(f"{game} ${room:04x}: walked to {position} and blocked a stone without taking damage.")



if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, args.art_directory)
    verify_walkable(args.game, args.rom)
