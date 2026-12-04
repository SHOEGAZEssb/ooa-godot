"""Verify Level 1 boomerang flight and return in the original Oracle games."""

import argparse
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprites
from verify_dungeon_treasure import load_room

BOOMERANG = 0xD700
STARTS = {"ages": 0x11, "seasons": 0x53}


def verify(game, rom, facing, art_directory):
    room, start = 0x0010, STARTS[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        memory = native.memory
        native.write("wInventoryA", 0x06)
        if "wBoomerangLevel" in native.labels:
            native.write("wBoomerangLevel", 1)
        for offset, value in ((0, 1), (4, 1), (8, facing), (11, (start & 0xF0) + 8),
                              (13, (start & 15) * 16 + 8), (0x24, 0x80), (0x26, 6), (0x27, 6), (0x29, 1)):
            memory[1, 0xD000 + offset] = value
        native.run("animateLinkStanding")

        outbound, homing, hidden, removed = (41, 74, 79, 83) if facing == 1 else (7, 8, 11, 15)
        transitions = ((1, 1), (outbound, 2), (homing, 3), (hidden, 4), (removed, 0))
        trace = bytearray()
        sprites = []
        for tick in range(1, removed + 3):
            for label, value in (("wFrameCounter", tick - 1), ("wKeysPressed", int(tick == 1)),
                                 ("wGameKeysJustPressed", int(tick == 1))):
                native.write(label, value)
            for label in ("updateSpecialObjects", "updateItems", "loadLinkAndCompanionAnimationFrame", "updateItemsPost"):
                native.run(label)
            active = memory[1, BOOMERANG] != 0 and memory[1, BOOMERANG + 1] == 6
            row = bytes(memory[1, BOOMERANG + offset] for offset in (4, 6, 9, 10, 11, 12, 13)) if active else bytes(7)
            expected = next(state for start_tick, state in reversed(transitions) if tick >= start_tick)
            assert row[0] == expected, (game, facing, tick, row)
            trace.extend(row)
            if art_directory is not None and facing == 1 and tick <= 40:
                sprites.append(capture_sprites(native, (BOOMERANG,), size=24))
        if sprites:
            period = next((p for p in range(1, 21) if all(frame == sprites[i % p] for i, frame in enumerate(sprites))), 0)
            assert period, f"{game} boomerang did not repeat within the observed animation window"
            art_directory.mkdir(parents=True, exist_ok=True)
            out = art_directory / f"{game}-boomerang.orbs"
            tmp = out.with_suffix(".tmp")
            tmp.write_bytes(b"ORBS\x01" + bytes((1 if game == "ages" else 2, period)) + b"".join(sprites[:period]))
            tmp.replace(out)
            print(f"{game}: {period} original boomerang animation updates")
        print(f"{game} ${room:04x} facing={facing}: {removed + 2} updates SHA256={sha256(trace).hexdigest()}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    for facing in (1, 3):
        verify(args.game, args.rom, facing, args.art_directory)
