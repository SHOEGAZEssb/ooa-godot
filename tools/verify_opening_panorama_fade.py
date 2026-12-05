"""Verify the imported opening illustration palette steps with the original live framebuffer."""
import argparse
from collections import deque
from hashlib import md5
from pathlib import Path
import struct
import zlib

from native_lookup import PINS
from native_startup import NativeStartup
from trace_camp_conversations import verify as camp
from trace_meadow_conversations import verify as meadow


def colors(frame):
    # Gambatte stores the three GBC channels as five bits each inside RGB565.
    return tuple((pixel >> 11, pixel >> 6 & 31, pixel & 31) for (pixel,) in struct.iter_unpack("<H", frame))


def brightens(before, after, offset):
    return all(tuple(min(31, channel + offset) for channel in src) == dst for src, dst in zip(before, after))


def verify(game, rom, assets, core):
    if md5(rom.read_bytes(), usedforsecurity=False).hexdigest() != PINS[game]:
        raise ValueError(f"{game}: ROM does not match the pinned build.")
    ages = game == "ages"
    pack = (assets / f"{game}.orcp").read_bytes()
    assert pack[:4] == b"ORCP" and pack[4] in (10, 11) and pack[5] == (1 if ages else 2)
    data = zlib.decompress(pack[6:])
    scene_start, full_color = data[3:5]
    width, = struct.unpack_from("<H", data, 12)
    start = 14 + width * 144 * 2
    prelude = data[start:start + scene_start]

    with NativeStartup(core, rom) as native:
        # The Seasons troupe starts its palette thread 11 updates before entering cutscene 6.
        previous = deque(maxlen=0 if ages else 11)
        advance = native.tick

        def record(*buttons):
            previous.append(native.screen)
            advance(*buttons)

        native.tick = record
        (meadow if ages else camp)(native)
        frames = list(previous)
        for _ in range(full_color + 1 - len(frames)):
            frames.append(native.screen)
            advance()

        if pack[4] >= 11:
            # At the first state-3 update the illustration is still unmodified.
            for _ in range(650):
                if native.memory()[0xc03] == 3:
                    break
                advance()
            else:
                raise ValueError(f"{game}: the native illustration never ended.")
            room_hold = data[start + scene_start]
            exit_frames = []
            for _ in range(11 + room_hold + 10):
                exit_frames.append((native.screen, native.state_sections("bgp", "objp")))
                advance()
        else:
            exit_frames = []

    def room_patch(frame):
        return tuple(frame[y * 160 + x] for y in range(32, 40) for x in range(8, 20))

    if not ages:
        room = room_patch(colors(frames[0]))
    for age, offset in enumerate(prelude):
        frame = colors(frames[age])
        if ages and age < 2:
            assert offset == 0 and min(frame) != (31, 31, 31), (game, age)
        elif offset == 31:
            assert all(rgb == (31, 31, 31) for rgb in frame), (game, age)
        else:
            assert brightens(room, room_patch(frame), offset), (game, age, offset)
    image = colors(frames[full_color])
    for age in range(scene_start, full_color + 1):
        offset = 31 if age == scene_start else 3 * (full_color - age)
        assert brightens(image, colors(frames[age]), offset), (game, age, offset)
    print(f"{game}: {scene_start} room/blank updates and 11 full-frame illustration palette levels match.")
    if not exit_frames:
        return

    illustrated = colors(exit_frames[0][0])
    for age in range(1, 11):
        assert brightens(illustrated, colors(exit_frames[age][0]), 3 * age - 2), (game, "illustration close", age)
    for age in range(11, 11 + room_hold):
        screen = colors(exit_frames[age][0])
        assert all(rgb == (31, 31, 31) for rgb in screen), (game, "room reload", age)

    def palette(raw):
        return tuple((pixel & 31, pixel >> 5 & 31, pixel >> 10 & 31)
                     for (pixel,) in struct.iter_unpack("<H", raw))

    clear = exit_frames[-1][1]
    for age, (_, palettes) in enumerate(exit_frames[11 + room_hold:]):
        offset = 27 - age * 3
        assert all(brightens(palette(clear[layer]), palette(palettes[layer]), offset)
                   for layer in ("bgp", "objp")), (game, "room fade", age, offset)
    print(f"{game}: 10 illustration exit levels, {room_hold} white reload updates, and 10 room BG/OBJ palette levels match.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("assets", type=Path)
    parser.add_argument("--gambatte", type=Path, required=True)
    args = parser.parse_args()
    verify(args.game, args.rom, args.assets, args.gambatte)
