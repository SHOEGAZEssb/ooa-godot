"""Verify the common flippers on ordinary outdoor water in both pinned Oracle ROMs."""

import argparse
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprites
from verify_dungeon_treasure import load_room

CASES = {"ages": (0x0056, 0x32), "seasons": (0x002c, 0x35)}


def verify(game, rom, interrupted, art_directory):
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
        memory[labels["wObtainedTreasureFlags"][1] + 0x2e // 8] |= 1 << (0x2e & 7)
        native.run("animateLinkStanding")

        sequence = bytearray()
        frames = {}
        trace = bytearray()
        previous = 0
        for tick in range(1, 111):
            move = (tick <= 31 or 53 <= tick <= 105) if interrupted else tick <= 83
            keys = 0x10 if move else 0
            pressed = keys & ~previous
            previous = keys
            for key, value in (("wFrameCounter", tick - 1), ("wKeysPressed", keys),
                               ("wKeysJustPressed", pressed), ("wGameKeysJustPressed", pressed)):
                native.write(key, value)
            for label in ("updateSpecialObjects", "updateInteractions", "loadLinkAndCompanionAnimationFrame"):
                native.run(label)
            stage = native.read("wLinkSwimmingState")
            assert stage in (0, 2, 3) and native.read("wLinkForceState") == 0, (game, tick, stage)
            trace.append(stage)
            trace.extend(bytes(memory[1, 0xd00a:0xd00e]))
            if art_directory is not None and not interrupted and stage:
                pose = capture_sprites(native, (0xd000,), size=24)
                sequence.append(frames.setdefault(pose, len(frames)))
        if art_directory is not None and not interrupted:
            assert len(sequence) == 65, (game, len(sequence))
            art_directory.mkdir(parents=True, exist_ok=True)
            out = art_directory / f"{game}-flippers-east.orfw"
            tmp = out.with_suffix(".tmp")
            tmp.write_bytes(b"ORFW\x01" + bytes((1 if game == "ages" else 2, len(frames))) + sequence + b"".join(frames))
            tmp.replace(out)
        assert not stage
        print(f"{game} ${room:04x} interrupted={interrupted}: 110 updates SHA256={sha256(trace).hexdigest()}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    for interrupted in (False, True):
        verify(args.game, args.rom, interrupted, args.art_directory)
