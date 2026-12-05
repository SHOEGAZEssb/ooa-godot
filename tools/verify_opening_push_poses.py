"""Compare Link's imported walk poses to both original Ages boulder pushes."""
import argparse
from hashlib import md5
from pathlib import Path

from native_lookup import PINS
from native_startup import NativeStartup
from trace_meadow_conversations import position, wait_until, walk_to_boulder


def walk_poses(path):
    pack = path.read_bytes()
    if pack[:6] != b"ORLW\x03\x01":
        raise ValueError("Expected the original Ages walk-art pack.")
    cursor = 14
    sequences = []
    for _ in range(8):
        count = pack[cursor]
        cursor += 2
        sequences.append([pack[i + 1:i + 73] for i in range(cursor, cursor + count * 73, 73)])
        cursor += count * 73
    return sequences


def link_oam(ram, x, y):
    sprites = bytearray()
    for entry in range(0xb00, 0xba0, 4):
        top, left, tile, attr = ram[entry:entry + 4]
        if tile in (0x70, 0x72) and top == y + 24 and left in (x, x + 8):
            sprites.extend((top - y - 20, left - x + 4, tile, attr))
    return bytes(sprites)


def verify(native, poses, direction, x, facing, rest_at):
    walk_to_boulder(native)
    wait_until(native, lambda _: position(native)[2] == x, "left" if direction == "right" else "right", limit=60)
    wait_until(native, lambda _: position(native)[3] == 39, "up", limit=100)
    previous = None
    for tick in range(1, rest_at + 2):
        native.tick(*((direction,) if tick <= 20 else ()))
        graphics = native.state_sections("vram")["vram"][0x2700:0x2740]
        if previous is not None:
            measured, expected = previous
            # CGB OAM selection precedes the tile DMA by one sampled update.
            assert measured + graphics == expected, (direction, tick - 1, measured.hex())
        ram = native.memory()
        _, _, lx, ly, _ = position(native)
        if tick <= 20:
            assert ram[0xc66] == 1, (direction, tick)
            frame = 1 - ((tick - 1) // 6 % 2)
            expected = poses[facing + 4][frame]
        elif tick == rest_at:
            assert ram[0x1030] == 2, (direction, tick)
            expected = poses[2][0]
        else:
            assert ram[0x1030] == (0x16 if direction == "right" else 0x15), (direction, tick)
            age = min(tick - 20, 64)
            frame = 0 if age == 1 else 1 - ((age - 2) // 6 % 2)
            expected = poses[facing + 4][frame]
        previous = (link_oam(ram, lx, ly), expected)
        if tick == rest_at:
            native.tick()
            assert previous[0] + native.state_sections("vram")["vram"][0x2700:0x2740] == expected
            break
    print(f"{direction}: {rest_at} native sprite updates match the imported pressure, slide, hold and rest poses.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("rom", type=Path)
    parser.add_argument("walk_art", type=Path)
    parser.add_argument("--gambatte", type=Path, required=True)
    args = parser.parse_args()
    if md5(args.rom.read_bytes(), usedforsecurity=False).hexdigest() != PINS["ages"]:
        raise ValueError("The ROM does not match the pinned Ages build.")
    art = walk_poses(args.walk_art)
    for route in (("right", 40, 1, 256), ("left", 72, 3, 286)):
        with NativeStartup(args.gambatte, args.rom) as replay:
            verify(replay, art, *route)
