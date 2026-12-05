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
    westward = direction == "left"
    for tick in range(1, rest_at + 1):
        native.tick(*((direction,) if tick <= 20 else ()))
        graphics = native.state_sections("vram")["vram"][0x2700:0x2740]
        if previous is not None:
            measured, expected = previous
            # CGB OAM selection precedes the tile DMA by one sampled update.
            assert measured + graphics == expected, (direction, tick - 1, measured.hex())
        ram = native.memory()
        if tick >= 20:
            check_observer(ram, tick - 20, westward)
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
    for tick in range(rest_at + 1, rest_at + 31):
        check_observer(native.memory(), tick - 20, westward)
        if tick < rest_at + 30:
            native.tick()
    check_observer_return(native)
    print(f"{direction}: {rest_at} native Link poses and Impa's path, facing, dialogue and follower return all match.")


def observer_sample(ram):
    actor, = (i for i in range(0x1240, 0x1f41, 0x100) if ram[i] and ram[i + 1] == 0x31)
    y = int.from_bytes(ram[actor + 10:actor + 12], "little")
    x = int.from_bytes(ram[actor + 12:actor + 14], "little")
    animation = int.from_bytes(ram[actor + 0x22:actor + 0x24], "little")
    return x, y, animation


def check_observer(ram, age, westward):
    x, y, animation = observer_sample(ram)
    saturate = lambda value, cap: max(0, min(value, cap))
    east = saturate(age - (197 if westward else 193), 32) * 0x100
    south = saturate(age - 8, 64) * 0x40 if westward else 0
    north = saturate(age - 239, 16) * 0x100 if westward else 0
    assert (x, y) == (0x184a + east, 0x38b6 + south - north), (westward, age, x, y)
    if age < (239 if westward else 235):
        assert 0x65a6 < animation <= 0x65ae, (westward, age, hex(animation))
    else:
        assert 0x6468 < animation <= 0x6470, (westward, age, hex(animation))
    line_open = ram[0xba0] and int.from_bytes(ram[0xba2:0xba4], "little") == 0x0509
    assert bool(line_open) == (age == (296 if westward else 266)), (westward, age, line_open)



def check_observer_return(native):
    wait_until(native, lambda ram: not ram[0xba0], limit=4000)
    x, y, _ = observer_sample(native.memory())
    for age in range(1, 66):
        native.tick()
        ram = native.memory()
        next_x, next_y, _ = observer_sample(ram)
        assert bool(ram[0xce8]) == (age == 65), age
        if age < 65:
            assert (next_x, next_y) == (x, y - min(max(age - 32, 0), 31) * 0x80), (age, next_x, next_y)
        else:
            assert (next_x >> 8, next_y >> 8) == position(native)[2:4]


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
