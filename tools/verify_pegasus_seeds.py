"""Verify the Satchel Pegasus boost, stock and expiry in the original Oracle games."""

import argparse
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprites
from verify_dungeon_treasure import load_room

STARTS = {"ages": 0x11, "seasons": 0x53}


def verify(game, rom, art_directory):
    room, start = 0x0010, STARTS[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        memory = native.memory
        labels = native.labels
        for field, value in (("enabled", 1), ("state", 1), ("direction", 1), ("yh", (start & 0xf0) + 8),
                             ("xh", (start & 15) * 16 + 8), ("collisionType", 0xc1), ("visible", 0x80),
                             ("collisionRadiusY", 6), ("collisionRadiusX", 6)):
            memory[1, labels[f"w1Link.{field}"][1]] = value
        memory[1, 0xd029] = 1
        for label, value in (("wInventoryA", 0x19), ("wSeedSatchelLevel", 1),
                             ("wSatchelSelectedSeeds", 2), ("wNumPegasusSeeds", 3)):
            native.write(label, value)
        native.run("animateLinkStanding")

        counter = labels["wPegasusSeedCounter"][1]
        dust = labels["w1ReservedItemF"][1]
        trace = bytearray()
        poses = []
        previous = 0
        for tick in range(1, 491):
            keys = (0x10 if tick <= 17 or 476 <= tick <= 485 else 0) | (1 if tick in (1, 9) else 0)
            for key, value in (("wFrameCounter", (tick - 1) & 255), ("wKeysPressed", keys),
                               ("wKeysJustPressed", keys & ~previous), ("wGameKeysJustPressed", keys & ~previous)):
                native.write(key, value)
            previous = keys
            for label in ("updateSpecialObjects", "updateItems", "updateInteractions", "loadLinkAndCompanionAnimationFrame"):
                native.run(label)
            raw = int.from_bytes(bytes(memory[counter:counter + 2]), "little") & 0x7fff
            stock = native.read("wNumPegasusSeeds")
            assert (raw, stock) == (max(0, 962 - 2 * tick), 2), (game, tick, raw, stock)
            trace.extend(raw.to_bytes(2, "little"))
            trace.append(stock)
            trace.extend(bytes(memory[1, 0xd00a:0xd00e]))
            if art_directory is not None and tick <= 16:
                picture = (capture_sprites(native, (dust,), size=32)
                           if memory[1, dust + 0x1a] & 0x80 else bytes(32 * 32 * 4))
                poses.append(picture)
        if art_directory is not None:
            art_directory.mkdir(parents=True, exist_ok=True)
            out = art_directory / f"{game}-pegasus-start.orpx"
            tmp = out.with_suffix(".tmp")
            tmp.write_bytes(b"ORPX\x01" + bytes((1 if game == "ages" else 2,)) + b"".join(poses))
            tmp.replace(out)
        print(f"{game} ${room:04x}: 490 updates SHA256={sha256(trace).hexdigest()}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, args.art_directory)
