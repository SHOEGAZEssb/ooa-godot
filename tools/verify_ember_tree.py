"""Verify an original sword harvest, Ember refill, and tree regrowth in both Oracle games."""
import argparse
from hashlib import sha256
from io import BytesIO
from pathlib import Path

from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprites
from verify_dungeon_treasure import load_room

FIXTURES = {
    # Room, Link's Y, tree's Y, and native depletion bit.
    "ages": (0x0078, 0x52, 0x40, 0x40),
    "seasons": (0x00f8, 0x32, 0x20, 0x80),
}
UPDATES = 40
REFERENCE = {
    "ages": "4b97213340a41db8a332e315421481406f2d923466e7f86fa9ee91b25b6742c2",
    "seasons": "4c2768ace50467afcb4fcb7e0326e20099190f52c9df660f9f7b2e5107f6e24f",
}



def verify(game, rom, art_directory=None):
    room, start_y, tree_y, bit = FIXTURES[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        read, write, memory = native.read, native.write, native.memory
        write("wDisabledObjects", 0)
        write("wSeedTreeRefilledBitset", 0xff)
        if game == "seasons":
            write("wRoomStateModifier", 3)
        native.run("updateEnemies")
        native.run("updateParts")
        seeds = tuple(slot for slot in range(0xd0c0, 0xe000, 0x100) if memory[1, slot] and memory[1, slot + 1] == 0x10)
        assert tuple(tuple(memory[1, slot + field] for field in (2, 11, 13, 0x26, 0x27)) for slot in seeds) == (
            (0, tree_y - 8, 0x50, 3, 3), (0, tree_y, 0x48, 3, 3), (0, tree_y, 0x58, 3, 3))

        if art_directory is not None:
            sprite = capture_sprites(native, (seeds[0],))
            art_directory.mkdir(parents=True, exist_ok=True)
            target = art_directory / f"{game}-ember-tree.oruv"
            temporary = target.with_suffix(".tmp")
            temporary.write_bytes(b"ORUV\x01" + bytes((1 if game == "ages" else 2,)) + sprite)
            temporary.replace(target)

        # Previously obtained Ember Seeds and the ordinary first-level satchel.
        for treasure in (0x19, 0x20):
            native.emulator.register_file.C = 1
            native.run("giveTreasure", argument=treasure)
        for label, value in (("wNumEmberSeeds", 3), ("wSwordLevel", 1), ("wInventoryA", 5), ("wInventoryB", 0)):
            write(label, value)
        for field, value in (("enabled", 1), ("state", 1), ("direction", 0), ("visible", 0xc1), ("collisionType", 0x80),
                             ("collisionRadiusY", 6), ("collisionRadiusX", 6), ("health", 1), ("yh", start_y + 6), ("xh", 0x50)):
            memory[1, native.labels["w1Link." + field][1]] = value
        native.run("animateLinkStanding")
        for tick in range(12):
            write("wFrameCounter", tick)
            write("wKeysPressed", 0x40)
            native.run("updateSpecialObjects")
        assert memory[1, 0xd00b] == start_y and memory[1, 0xd00d] == 0x50, "Link couldn't walk to the tree"
        write("wKeysPressed", 0)
        native.run("updateSpecialObjects")

        trace = bytearray()
        pickups = []
        previous = 3
        for tick in range(1, UPDATES + 1):
            write("wFrameCounter", tick)
            write("wKeysPressed", int(tick < 4))
            for routine in ("updateSpecialObjects", "updateItems", "updateEnemies", "updateInteractions", "updateParts",
                            "loadLinkAndCompanionAnimationFrame", "updateItemsPost", "checkEnemyAndPartCollisionsIfTextInactive"):
                native.run(routine)
            bcd = read("wNumEmberSeeds")
            stock = (bcd >> 4) * 10 + (bcd & 15)
            if stock != previous:
                pickups.append((tick, stock))
                previous = stock
            trace.append(stock)
            for slot in seeds:
                trace.append(memory[1, slot + 4])
                trace.extend(memory[1, slot + 10:slot + 16])

        assert pickups == [(22, 9), (25, 15), (28, 20)], (game, pickups)
        assert not any(memory[1, slot] for slot in seeds)
        snapshot = BytesIO()
        native.emulator.save_state(snapshot)
        for distinct in (1, 7, 8):
            snapshot.seek(0)
            native.emulator.load_state(snapshot)
            write("wTilesetFlags", 1)
            for index in range(1, distinct + 1):
                write("wActiveRoom", index)
                for _ in range(2):
                    native.run("updateSeedTreeRefillData")
            write("wActiveRoom", room & 255)
            native.run("updateSeedTreeRefillData")
            assert bool(read("wSeedTreeRefilledBitset") & bit) == (distinct == 8)

        digest = sha256(trace).hexdigest()
        assert digest == REFERENCE[game], (game, digest)
        print(f"{game} ${room:04x}: stocks 3, 9, 15, 20; regrows after eight different screens; trace SHA256={digest}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, args.art_directory)
