"""Verify original normal-field shovel timing and capture its native presentation."""

import argparse
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprites
from verify_dungeon_treasure import load_room

CASES = {
    # Room, dig position, base tile, dug tile.
    "ages": (0x00a3, 0x34, 0xbf, 0x1c),
    "seasons": (0x00c9, 0x22, 0x0e, 0xe1),
}


def verify(game, rom, art_directory):
    room, target, base, replacement = CASES[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        memory = native.memory
        layout = native.labels["wRoomLayout"][1] + target
        collisions = native.labels["wRoomCollisions"][1] + target
        assert memory[layout] == base and memory[collisions] == 0
        for field, value in (("enabled", 1), ("state", 1), ("direction", 0), ("yh", (target & 0xf0) + 18),
                             ("xh", (target & 15) * 16 + 8), ("collisionType", 0xc1), ("visible", 0x80),
                             ("collisionRadiusY", 6), ("collisionRadiusX", 6)):
            memory[1, native.labels[f"w1Link.{field}"][1]] = value
        memory[1, 0xd029] = 1
        native.write("wInventoryA", 0x15)
        native.write("wDisabledObjects", 0)
        native.run("animateLinkStanding")

        trace = bytearray()
        poses = []
        puffs = [bytes(40 * 40 * 4)]  # Interaction $0a starts drawing one update after it is allocated.
        for tick in range(1, 49):
            keys = int(tick in (1, 25))
            for label, value in (("wFrameCounter", tick - 1), ("wKeysPressed", keys),
                                 ("wKeysJustPressed", keys), ("wGameKeysJustPressed", keys)):
                native.write(label, value)
            for label in ("updateSpecialObjects", "updateItems", "updateInteractions", "updateParts",
                          "loadLinkAndCompanionAnimationFrame", "updateItemsPost", "updateChangedTileQueue"):
                native.run(label)
            active = bool(memory[1, 0xd200] and memory[1, 0xd201] == 0x15)
            debris = [slot for slot in range(0xd040, 0xe000, 0x100)
                      if memory[1, slot] and memory[1, slot + 1] == 0x0a]
            assert active == (tick not in (24, 48)) and bool(debris) == (5 <= tick <= 19), (game, tick)
            assert (memory[layout], memory[collisions]) == (base if tick < 5 else replacement, 0), (game, tick)
            trace.extend(bytes((active, memory[layout], memory[collisions], bool(debris))))
            trace.extend(bytes(memory[1, 0xd00a:0xd00e]))
            if art_directory is not None:
                if tick < 24:
                    poses.append(capture_sprites(native, (0xd000,), size=40))
                if 6 <= tick <= 19:
                    puffs.append(capture_sprites(native, (debris[0],), size=40))
        if art_directory is not None:
            art_directory.mkdir(parents=True, exist_ok=True)
            out = art_directory / f"{game}-shovel-north.orsk"
            tmp = out.with_suffix(".tmp")
            tmp.write_bytes(b"ORSK\x01" + bytes((1 if game == "ages" else 2,)) + b"".join(poses + puffs))
            tmp.replace(out)
        print(f"{game} ${room:04x} dig ${target:02x}: 48 updates SHA256={sha256(trace).hexdigest()}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, args.art_directory)
