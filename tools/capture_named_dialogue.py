"""Compile reusable name slots and font data from native textbox publication."""
import argparse
from concurrent.futures import ProcessPoolExecutor
from contextlib import nullcontext
from functools import partial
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
    "ages": ((0x0102, 72), (0x0106, 72), (0x0110, 103), (0x0115, 103), (0x0117, 103),
             (0x1d22, 48), (0x2a00, 48), (0x2a22, 48), (0x5601, 48)),
    "seasons": ((0x0c04, 90), (0x0c06, 28), (0x0c14, 94), (0x0c17, 48), (0x2500, 72)),
}
# Named variants of these lines must retain the plain capture's A/B shortcuts.
TIMED_INPUT_LINES = {"ages": {0x0102, 0x0106, 0x2a00, 0x2a22}, "seasons": {0x0c04, 0x0c06, 0x0c17}}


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


def capture(game, rom, line, y, name, audio_only=False, *, speed=2, timed_input=False):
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
            return capture_textbox_audio(native, line, timed_input=timed_input)
        data = capture_textbox(native, line, timed_input=timed_input)
    tick_count, image_count = struct.unpack_from("<HH", data, 10)
    raw = zlib.decompress(data[14:])
    timeline = list(struct.iter_unpack("<HBH", raw[:tick_count * 5]))
    image_bytes = image_count * HEIGHT * WIDTH * 3
    frames = np.frombuffer(raw, dtype=np.uint8, count=image_bytes, offset=tick_count * 5).reshape(image_count, HEIGHT, WIDTH, 3)
    audio, branches = decode_tape(raw[tick_count * 5 + image_bytes:], tick_count)
    return data[:10], timeline, frames, audio, branches


def decode_tape(tape, ticks):
    if tape[:4] != b"ORDA":
        raise ValueError("Malformed native audio tape.")
    offset = 4
    audio = []
    for _ in range(ticks):
        end = offset + 1 + tape[offset]
        audio.append(tape[offset + 1:end])
        offset = end
    branches = {}
    if offset < len(tape):
        if tape[offset:offset + 4] != b"ORDK":
            raise ValueError("Malformed native input tape.")
        count, = struct.unpack_from("<H", tape, offset + 4)
        offset += 6
        for _ in range(count):
            source, target, updates = struct.unpack_from("<HHH", tape, offset)
            offset += 6
            frames = []
            for _ in range(updates):
                image, count = struct.unpack_from("<HB", tape, offset)
                end = offset + 3 + count
                frames.append((image, tape[offset + 3:end]))
                offset = end
            branches[source] = target, frames
    if offset != len(tape):
        raise ValueError("Malformed native input tape.")
    return audio, branches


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


def input_timing(branches):
    return {source: (target, len(steps)) for source, (target, steps) in branches.items()}


def input_sounds(branches):
    return {source: (target, [cues for _, cues in steps]) for source, (target, steps) in branches.items()}


def template(game, rom, line, y, length, glyphs, *, speed=2, timed_input=False, run=map):
    measure = partial(capture, game, rom, line, y, speed=speed, timed_input=timed_input)
    blank = " " * length
    header, timeline, frames, blank_audio, branches = measure(blank)
    timing = input_timing(branches)
    markers = tuple(" " * i + "W" + " " * (length - i - 1) for i in range(length))
    alternatives = list(run(measure, markers))
    available = {blank: (blank_audio, input_sounds(branches))}
    for marker, (other_header, other_timeline, _, marker_audio, marker_branches) in zip(markers, alternatives):
        if header != other_header or [frame[1] for frame in timeline] != [frame[1] for frame in other_timeline]:
            raise ValueError("An equal-length name changed native textbox geometry or timing.")
        available[marker] = marker_audio, input_sounds(marker_branches)

    # Artwork captures already include audio for blank and single-glyph names.
    # Only the remaining space masks need a sound-only replay.
    variants = tuple("".join(" " if spaces & 1 << index else "W" for index in range(length))
                     for spaces in range(1 << length))
    pending = tuple(name for name in variants if name not in available)
    for name, result in zip(pending, run(partial(measure, audio_only=True), pending)):
        available[name] = result if timed_input else (result, {})
    audio = bytearray(b"ORDM")
    branch_audio = []
    for name in variants:
        commands, alternate = available[name]
        if len(commands) != len(timeline) or input_timing(alternate) != timing:
            raise ValueError("An equal-length name changed native textbox timing.")
        audio.extend(pack_text_audio(commands)[4:])
        branch_audio.append(alternate)
    image_map = {}
    output_frames, output_slots, output_timeline = [], [], []
    cached = {}

    def image_for(base, marks):
        slots = []
        for i, (_, _, painted, _, _) in enumerate(alternatives):
            mark = marks(i)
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

    for update, (native_image, gate, native_arrow) in enumerate(timeline):
        image = image_for(native_image, lambda i: alternatives[i][1][update][0])
        arrow = image_for(native_arrow, lambda i: alternatives[i][1][update][2]) if native_arrow != 0xffff else 0xffff
        output_timeline.append(struct.pack("<HBH", image, gate, arrow))
    if not any(len(slots) > 1 for slots in output_slots):
        raise ValueError("The opening text never displayed a substituted name.")
    alternate = bytearray()
    if timed_input:
        alternate.extend(b"ORDN" + struct.pack("<H", len(branches)))
        for source, (target, steps) in branches.items():
            alternate.extend(struct.pack("<HHH", source, target, len(steps)))
            for age, (native_image, _) in enumerate(steps):
                image = image_for(native_image, lambda i: alternatives[i][4][source][1][age][0])
                alternate.extend(struct.pack("<H", image))
                for variant in branch_audio:
                    cues = variant[source][1][age]
                    alternate.extend(bytes((len(cues), *cues)))
    payload = b"".join(output_timeline) + b"".join(output_frames) + b"".join(output_slots) + audio + alternate
    return header[:4] + bytes((3,)) + header[5:] + struct.pack("<HHB", len(timeline), len(output_frames), length) + zlib.compress(payload)


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("game", choices=tuple(PINS))
    p.add_argument("rom", type=Path)
    p.add_argument("assets", type=Path)
    p.add_argument("--length", type=int, choices=range(1, 6), default=None)
    p.add_argument("--speed", type=int, choices=range(5), help="Generate only this zero-based native message speed.")
    p.add_argument("--line", action="append", type=lambda value: int(value, 16))
    p.add_argument("--jobs", type=int, default=4, help="Parallel ROM captures (default: 4).")
    args = p.parse_args()
    if args.jobs < 1:
        p.error("--jobs must be positive")
    args.assets.mkdir(parents=True, exist_ok=True)
    alphabet = source_font(args.game, args.rom)
    store(args.assets / f"{args.game}.ornf", b"ORNF\x01" + bytes((1 if args.game == "ages" else 2,)) +
          b"".join(alphabet[letter] for letter in LETTERS))
    with (ProcessPoolExecutor(max_workers=args.jobs) if args.jobs > 1 else nullcontext()) as pool:
        run = map if pool is None else pool.map
        for line, y in OPENING_LINES[args.game]:
            if args.line and line not in args.line:
                continue
            for length in (range(1, 6) if args.length is None else (args.length,)):
                for speed in (range(5) if args.speed is None else (args.speed,)):
                    suffix = "" if speed == 2 else f"-speed-{speed}"
                    path = args.assets / f"{args.game}-text-{line:04x}-name-{length}{suffix}.ordg"
                    data = template(args.game, args.rom, line, y, length, alphabet, speed=speed,
                                    timed_input=line in TIMED_INPUT_LINES[args.game], run=run)
                    if args.game == "seasons" and line in (0x0c04, 0x0c06):
                        data = mark_player_placed(data)
                    store(path, data)
                    print(f"{path.name}: native name positions and modal timing", flush=True)
