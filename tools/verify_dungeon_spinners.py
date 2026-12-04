"""Trace ordinary dungeon turnstiles in both original games and capture their sprite poses."""

import argparse
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprites
from verify_dungeon_treasure import load_room

FIXTURES = {"ages": 0x059c, "seasons": 0x0426}
GAME_ID = {"ages": 1, "seasons": 2}
APPROACH = ((0, -12), (12, 0), (0, 12), (-12, 0))
POSE_TICKS = (1, 3, 18, 22, 26, 30, 34)
POSE_SIZE = 48


def verify(game, rom, red, approach, capture=False, rows=False):
    room = FIXTURES[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        memory = native.memory
        spinner, = [slot for slot in range(0xd040, 0xe000, 0x100)
                    if memory[1, slot] and memory[1, slot+1] == 0x7d]
        assert memory[1, spinner+11] == 0x57 and memory[1, spinner+13] == 1
        native.write("wSpinnerState", red)
        for offset, value in ((0, 1), (4, 1), (8, (approach + 2) & 3), (11, 0x20), (13, 0x30),
                              (0x24, 0x80), (0x26, 6), (0x27, 6), (0x29, 1)):
            memory[1, 0xd000+offset] = value
        for _ in range(34):
            native.run("updateInteractions")
        dx, dy = APPROACH[approach]
        memory[1, 0xd00b], memory[1, 0xd00d] = memory[1, spinner+11] + dy, memory[1, spinner+13] + dx
        native.write("wcc95", 0x10)

        frames, pictures = bytearray(), []
        for tick in range(1, 52):
            native.write("wFrameCounter", tick)
            native.run("updateSpecialObjects")
            native.run("updateInteractions")
            state, color = memory[1, spinner+4], native.read("wSpinnerState")
            x, y = memory[1, 0xd00d], memory[1, 0xd00b]
            facing = memory[1, 0xd008]
            assert state == (1 if tick in (1, 51) else 2 if tick == 2 else 3 if tick < 35 else 4)
            assert color == (red ^ 1 if tick == 51 else red)
            frames.extend((state, color, x, y, facing))
            if rows:
                print(f"{tick:02d}", state, color, f"{x:02x}/{y:02x}", facing,
                      memory[1, spinner+0x20], memory[1, spinner+0x21])
            if capture and tick in POSE_TICKS:
                arrow, = [slot for slot in range(0xd040, 0xe000, 0x100)
                          if memory[1, slot] and bytes(memory[1, slot+1:slot+3]) == b"\x7d\x02"]
                pictures.append(capture_sprites(native, (spinner, arrow), size=POSE_SIZE))
        print(f"{game} ${room:04x} color={red} approach={approach} SHA256={sha256(frames).hexdigest()}")
        return pictures


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    parser.add_argument("--rows", action="store_true")
    args = parser.parse_args()
    pictures = []
    for color in (0, 1):
        for approach in range(4):
            pictures.extend(verify(args.game, args.rom, color, approach,
                                   capture=args.art_directory is not None and approach == 0, rows=args.rows))
    if args.art_directory is not None:
        args.art_directory.mkdir(exist_ok=True, parents=True)
        target = args.art_directory / f"{args.game}-dungeon-spinner.orsv"
        temp = target.with_suffix(".tmp")
        temp.write_bytes(b"ORSV\x01" + bytes((GAME_ID[args.game],)) + b"".join(pictures))
        temp.replace(target)
