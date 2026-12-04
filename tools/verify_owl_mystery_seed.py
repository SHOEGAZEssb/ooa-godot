"""Walk up to original owl statues and activate them with Mystery Seeds in both games."""
import argparse
from hashlib import sha256
from pathlib import Path

from capture_treasure_presentation import capture_textbox
from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprites
from verify_dungeon_treasure import load_room

REFERENCE = {
    "ages": "161ed651269313b14bb840eb8d1fedb003c9f222c1ca0bf29ea43823177b9db7",
    "seasons": "bba4759ccd583ea62da71761cfad1496a89b69bf90aa3d13f6f6dd3d1e4d79ab",
}
CASES = {"ages": (0x0437, 0x22, 7), "seasons": (0x043e, 0x57, 0x18)}


def verify(game, rom, art_directory=None):
    room, tile, text = CASES[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        read, write, memory = native.read, native.write, native.memory
        # The room loader cooks the visible layer before the owl overwrites
        # only the gameplay tile and collision bytes.
        native.run("generateVramTilesWithRoomChanges")
        cell = native.labels["wRoomLayout"][1] + tile
        tilemap, attributes = (native.labels[label][1] for label in ("w3VramTiles", "w3VramAttributes"))
        assert memory[cell] == 0xa0
        backing = bytes(memory[3, tilemap:tilemap + 0x300]), bytes(memory[3, attributes:attributes + 0x300])
        native.run("updateInteractions")
        native.run("updateParts")
        owl, = (slot for slot in range(0xd0c0, 0xe000, 0x100) if memory[1, slot] and memory[1, slot + 1] == 0x13)
        x, y = memory[1, owl + 13], memory[1, owl + 11]
        assert memory[1, owl + 2] == text and ((y & 0xf0) | (x >> 4)) == tile
        assert memory[cell] == 0
        assert backing == (bytes(memory[3, tilemap:tilemap + 0x300]), bytes(memory[3, attributes:attributes + 0x300]))
        collision = native.labels["wRoomCollisions"][1]
        assert memory[collision + tile] == 15 and memory[collision + tile + 0x20] == 0
        for label, value in (("wInventoryA", 0x19), ("wSeedSatchelLevel", 1), ("wNumMysterySeeds", 2),
                             ("wSatchelSelectedSeeds", 4), ("hRng1", 0x70), ("hRng2", 0x50)):
            write(label, value)
        for offset, value in ((0, 1), (4, 1), (8, 0), (11, y + 32), (13, x), (0x1a, 0xc1),
                              (0x24, 0x80), (0x26, 6), (0x27, 6), (0x29, 1)):
            memory[1, 0xd000 + offset] = value
        native.run("animateLinkStanding")
        for tick in range(16):
            write("wFrameCounter", tick)
            write("wKeysPressed", 0x40)
            native.run("updateSpecialObjects")
        assert (memory[1, 0xd00d], memory[1, 0xd00b]) == (x, y + 16)
        assert not read("wTextIsActive") and read("wNumMysterySeeds") == 2

        pictures = {}
        if art_directory is not None:
            pictures["dormant"] = capture_sprites(native, (owl,))
        trace = bytearray()
        for tick in range(1, 62):
            press = int(tick == 1)
            for label, value in (("wFrameCounter", 16 + tick), ("wKeysPressed", press), ("wGameKeysJustPressed", press)):
                write(label, value)
            for routine in ("updateSpecialObjects", "updateInteractions", "updateItems", "updateParts",
                            "loadLinkAndCompanionAnimationFrame", "updateItemsPost", "checkEnemyAndPartCollisionsIfTextInactive"):
                native.run(routine)
            seed = 0xd700
            active = memory[1, seed] and memory[1, seed + 1] == 0x24
            line = (read("wTextIndexH") << 8 | read("wTextIndexL")) if read("wTextIsActive") else 0
            assert line == (0x3d00 | text if tick == 61 else 0), (game, tick, line)
            assert memory[1, owl + 4] == (1 if tick < 4 else 2 if tick < 53 else 3)
            assert read("wNumMysterySeeds") == 1
            trace.extend(memory[1, owl + field] for field in (4, 6))
            if active:
                trace.extend(memory[1, seed + field] for field in (4, 10, 11, 12, 13, 14, 15))
            else:
                trace.extend(bytes(7))
            trace.append(read("wNumMysterySeeds"))
            if art_directory is not None:
                if tick in (1, 4):
                    pictures["flight" if tick == 1 else "flash"] = capture_sprites(native, (seed,))
                elif tick == 53:
                    pictures["speaking"] = capture_sprites(native, (owl,))
        if art_directory is not None:
            box = capture_textbox(native, 0x3d00 | text)
            art_directory.mkdir(parents=True, exist_ok=True)
            stamp = b"OROW\x01" + bytes((1 if game == "ages" else 2,))
            for file, payload in ((f"{game}-ordinary-owl.orow", stamp + b"".join(pictures[key]
                                    for key in ("dormant", "speaking", "flight", "flash"))),
                                  (f"{game}-text-39{text:02x}.ordg", box)):
                target = art_directory / file
                temporary = target.with_suffix(".tmp")
                temporary.write_bytes(payload)
                temporary.replace(target)
        digest = sha256(trace).hexdigest()
        assert digest == REFERENCE[game], (game, digest)
        print(f"{game} ${room:04x}: walked to the owl, spent one Mystery Seed, hint ${text:02x} on update 61; "
              f"trace SHA256={digest}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, args.art_directory)
