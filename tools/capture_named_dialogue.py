"""Compile reusable name slots and font data from native textbox publication."""
import argparse
from pathlib import Path
import struct
import zlib

import numpy as np

from capture_treasure_presentation import capture_textbox, capture_textbox_audio, mark_player_placed
from native_sound_queue import pack_text_audio
from native_lookup import NativeLookup, PINS

WIDTH, HEIGHT = 144, 40
IMAGE_BYTES = WIDTH * HEIGHT * 3
LETTERS = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz"
OPENING_LINES = {
    "ages": ((0x0102, 72), (0x0110, 103), (0x0115, 103), (0x0117, 103)),
    "seasons": ((0x0c04, 90), (0x0c06, 28), (0x0c14, 94), (0x2500, 72)),
}


def store(path, data):
    temporary = path.with_suffix(path.suffix + ".tmp")
    temporary.write_bytes(data)
    temporary.replace(path)


def source_font(game, rom):
    native = NativeLookup(game, rom, PINS[game])
    bank, _ = native.labels["gfx_font"]
    _, origin = native.labels["gfx_font_start"]
    offset = bank * 0x4000 + origin - 0x4000
    glyphs = {letter: bytes(255 ^ value for value in native.rom[
        offset + ord(letter) * 16:offset + (ord(letter) + 1) * 16]) for letter in LETTERS}
    if any(len(glyph) != 16 or not any(glyph) for glyph in glyphs.values()):
        raise ValueError("Invalid native dialogue alphabet.")
    return glyphs


def capture(game, rom, line, y, name, audio_only=False, *, speed=2):
    with NativeLookup(game, rom, PINS[game]) as native:
        native.run("getChestData")
        native.run("loadPaletteHeader", argument=0x0f)
        native.write("wTextSpeed", speed)
        native.memory[1, 0xd00b] = y
        pointer = native.labels["wLinkName"][1]
        native.memory[pointer:pointer + 6] = list(name.encode("ascii").ljust(6, b"\0"))
        native.emulator.register_file.B = line >> 8
        native.emulator.register_file.C = line & 255
        native.run("showText")
        if audio_only:
            return capture_textbox_audio(native, line)
        data = capture_textbox(native, line)
    tick_count, image_count = struct.unpack_from("<HH", data, 10)
    raw = zlib.decompress(data[14:])
    timeline = list(struct.iter_unpack("<HBH", raw[:tick_count * 5]))
    image_bytes = image_count * HEIGHT * WIDTH * 3
    frames = np.frombuffer(raw, dtype=np.uint8, count=image_bytes, offset=tick_count * 5).reshape(image_count, HEIGHT, WIDTH, 3)
    audio = raw[tick_count * 5 + image_bytes:]
    return data[:10], timeline, frames, audio


def locations(blank, painted, marker):
    ys, xs = np.nonzero(np.any(blank != painted, axis=2))
    if not len(xs):
        return ()
    result = []
    for x in sorted(set(int(x // 8) * 8 for x in xs)):
        points = {(int(px), int(py)) for px, py in zip(xs, ys) if x <= px < x + 8}
        while points:
            y_first = min(py for _, py in points)
            found = None
            for y in range(y_first - 15, y_first + 1):
                mask = {(x + bit, y + row) for row, value in enumerate(marker)
                        if 0 <= y + row < HEIGHT for bit in range(8) if value & (128 >> bit)}
                if mask and min(py for _, py in mask) == y_first and mask.issubset(points):
                    found = y, mask
                    break
            if found is None:
                raise ValueError(f"Original name marker has unexpected pixels near {x},{y_first}.")
            y, mask = found
            ink = {bytes(painted[py, px]) for px, py in mask}
            if len(ink) != 1:
                raise ValueError("A native name character has more than one ink colour.")
            points.difference_update(mask)
            result.append((x, y, next(iter(ink))))
    return tuple(result)


def template(game, rom, line, y, length, glyphs, *, speed=2):
    header, timeline, frames, _ = capture(game, rom, line, y, " " * length, speed=speed)
    audio = bytearray(b"ORDM")
    for spaces in range(1 << length):
        name = "".join(" " if spaces & 1 << index else "W" for index in range(length))
        commands = capture(game, rom, line, y, name, audio_only=True, speed=speed)
        if len(commands) != len(timeline):
            raise ValueError("The original textbox audio timeline changed after name substitution.")
        audio.extend(pack_text_audio(commands)[4:])
    alternatives = [capture(game, rom, line, y, " " * i + "W" + " " * (length - i - 1), speed=speed)
                    for i in range(length)]
    for other_header, other_timeline, _, _ in alternatives:
        if header != other_header or [frame[1] for frame in timeline] != [frame[1] for frame in other_timeline]:
            raise ValueError("An equal-length name changed native textbox geometry or timing.")
    image_map = {}
    output_frames, output_slots, output_timeline = [], [], []
    cached = {}

    def image_for(update, arrow):
        order = 2 if arrow else 0
        base = timeline[update][order]
        slots = []
        for i, (_, update_map, painted, _) in enumerate(alternatives):
            mark = update_map[update][order]
            key = i, base, mark
            if key not in cached:
                cached[key] = locations(frames[base], painted[mark], glyphs["W"])
            slots.extend((i, x, y, ink) for x, y, ink in cached[key])
        key = base, tuple(slots)
        if key not in image_map:
            image_map[key] = len(output_frames)
            output_frames.append(frames[base].tobytes())
            output_slots.append(bytes((len(slots),)) + b"".join(struct.pack("<BBb", i, x, y) + ink
                                                               for i, x, y, ink in slots))
        return image_map[key]

    for update, (_, gate, native_arrow) in enumerate(timeline):
        image = image_for(update, False)
        arrow = image_for(update, True) if native_arrow != 0xffff else 0xffff
        output_timeline.append(struct.pack("<HBH", image, gate, arrow))
    if not any(len(slots) > 1 for slots in output_slots):
        raise ValueError("The opening text never displayed a substituted name.")
    payload = b"".join(output_timeline) + b"".join(output_frames) + b"".join(output_slots) + audio
    return header[:4] + bytes((3,)) + header[5:] + struct.pack("<HHB", len(timeline), len(output_frames), length) + zlib.compress(payload)


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("game", choices=tuple(PINS))
    p.add_argument("rom", type=Path)
    p.add_argument("assets", type=Path)
    p.add_argument("--length", type=int, choices=range(1, 6), default=None)
    p.add_argument("--speed", type=int, choices=range(5), help="Generate only this zero-based native message speed.")
    p.add_argument("--line", action="append", type=lambda value: int(value, 16))
    args = p.parse_args()
    args.assets.mkdir(parents=True, exist_ok=True)
    alphabet = source_font(args.game, args.rom)
    store(args.assets / f"{args.game}.ornf", b"ORNF\x01" + bytes((1 if args.game == "ages" else 2,)) +
          b"".join(alphabet[letter] for letter in LETTERS))
    for line, y in OPENING_LINES[args.game]:
        if args.line and line not in args.line:
            continue
        for length in (range(1, 6) if args.length is None else (args.length,)):
            for speed in (range(5) if args.speed is None else (args.speed,)):
                suffix = "" if speed == 2 else f"-speed-{speed}"
                path = args.assets / f"{args.game}-text-{line:04x}-name-{length}{suffix}.ordg"
                data = template(args.game, args.rom, line, y, length, alphabet, speed=speed)
                if args.game == "seasons" and line in (0x0c04, 0x0c06):
                    data = mark_player_placed(data)
                store(path, data)
                print(f"{path.name}: native name positions and modal timing", flush=True)
