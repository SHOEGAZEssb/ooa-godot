"""Verify Level 1 Roc's Feather jumps across original pits in both Oracle games."""

import argparse
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprites
from verify_dungeon_treasure import load_room

CASES = {"ages": (0x0412, 0x71), "seasons": (0x0402, 0x25)}


def verify(game, rom, art_directory, jump=True):
    room, start = CASES[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        memory = native.memory
        labels = native.labels
        for field, value in (("enabled", 1), ("state", 1), ("direction", 1), ("yh", (start & 0xf0) + 8),
                             ("xh", (start & 15) * 16 + 8), ("collisionType", 0xc1), ("visible", 0x80),
                             ("collisionRadiusY", 6), ("collisionRadiusX", 6)):
            memory[1, labels[f"w1Link.{field}"][1]] = value
        memory[1, 0xd029] = 1
        native.write("wInventoryA", 0x17)
        if "wFeatherLevel" in labels:
            native.write("wFeatherLevel", 1)
        native.run("animateLinkStanding")

        sequence = bytearray()
        poses = {}
        trace = bytearray()
        previous = 0
        for tick in range(1, 63 if jump else 31):
            keys = (0x10 if tick <= 36 else 0) | (1 if jump and tick == 1 else 0)
            for key, value in (("wFrameCounter", tick - 1), ("wKeysPressed", keys),
                               ("wKeysJustPressed", keys & ~previous), ("wGameKeysJustPressed", keys & ~previous)):
                native.write(key, value)
            previous = keys
            for label in ("updateSpecialObjects", "updateItems", "updateInteractions", "loadLinkAndCompanionAnimationFrame"):
                native.run(label)
            phase = native.read("wLinkInAir")
            if jump:
                assert phase == (2 if tick < 31 else 0) and native.read("wLinkForceState") == 0, (game, tick)
            trace.append(phase)
            trace.extend(bytes(memory[1, 0xd00a:0xd010]))
            if art_directory is not None and phase:
                pose = capture_sprites(native, (0xd000,), size=24)
                sequence.append(poses.setdefault(pose, len(poses)))
        if not jump:
            assert memory[1, 0xd00d] >> 4 == (start & 15) + 1 and native.read("wActiveTileType") == 1, (game, room)
            print(f"{game} ${room:04x}: walking stops in the pit without a jump")
            return
        if art_directory is not None:
            art_directory.mkdir(parents=True, exist_ok=True)
            out = art_directory / f"{game}-roc-feather-east.orjf"
            tmp = out.with_suffix(".tmp")
            tmp.write_bytes(b"ORJF\x01" + bytes((1 if game == "ages" else 2, len(poses))) + sequence + b"".join(poses))
            tmp.replace(out)
        assert memory[1, 0xd00d] >> 4 == (start & 15) + 2
        print(f"{game} ${room:04x}: 62 updates SHA256={sha256(trace).hexdigest()}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, args.art_directory)
    verify(args.game, args.rom, None, jump=False)
