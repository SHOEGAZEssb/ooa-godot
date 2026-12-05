"""Extract repeating, sparse CGB background pattern writes from the native tile animation driver."""
import argparse
from hashlib import md5
from pathlib import Path
import struct
import zlib

from capture_file_menu import INPUT
from capture_prologue import EXPECTED_START, location, text_gate
from capture_tileset_atlas import base_rooms, read_packs, store
from native_lookup import NativeLookup, PINS
from native_startup import NativeStartup

PATTERN_BYTES, TILE_BYTES = 8192, 16
UNTOUCHED = bytes([0xa5]) * TILE_BYTES
MAX_FRAMES = 4096


def pattern_plane(vram):
    return vram[0x800:0x1800] + vram[0x2800:0x3800]


def capture_group(game, rom, case):
    mode, group, room = case
    with NativeLookup(game, rom, PINS[game]) as native:
        native.run("getChestData")
        key, atlas, *_ = read_packs(native, game, group, room, mode)
        memory = native.memory
        state = native.labels["wAnimationState"][1]
        queue_bank, queue = native.labels["w2AnimationQueue"]
        head, tail = (native.labels[f"wAnimationQueue{name}"][1] for name in ("Head", "Tail"))
        # Mark untouched slots instead of taking their tile graphics from an
        # arbitrary atlas. The driver transfers complete 16-byte tiles.
        for bank in (0, 1):
            memory[bank, 0x8800:0x9800] = [UNTOUCHED[0]] * (PATTERN_BYTES // 2)
        native.write("wScrollMode", 1)
        native.run("initializeAnimations")
        seen, frames = {}, []
        for age in range(MAX_FRAMES + 1):
            patterns = b"".join(bytes(memory[bank, 0x8800:0x9800]) for bank in (0, 1))
            registers = bytearray(memory[state:state+13])
            cursor, end = memory[head], memory[tail]
            while cursor != end:
                cursor = (cursor + 1) & 31
                registers.append(memory[queue_bank, queue + cursor])
            fingerprint = bytes(registers), patterns
            if fingerprint in seen:
                return key[5], seen[fingerprint], frames, atlas[12 + 2048:12 + 2048 + PATTERN_BYTES]
            if age == MAX_FRAMES:
                break
            seen[fingerprint] = age
            frames.append({tile: contents for tile in range(PATTERN_BYTES // TILE_BYTES)
                           if (contents := patterns[tile*TILE_BYTES:(tile+1)*TILE_BYTES]) != UNTOUCHED})
            native.run("updateAnimations")
    raise ValueError(f"{game}: animation group ${key[5]:02x} did not repeat within {MAX_FRAMES} updates.")


def advance_to_landing(native, game, speed=2):
    """Drive the original menus and prologue to the first controllable viewport."""
    buttons = {5530 + n * 24: "left" if speed < 2 else "right" for n in range(abs(speed - 2))}
    for tick in range(1, 6236):
        key = buttons.get(tick, INPUT.get(tick))
        native.tick(*([key] if key else []))
    wait = 0
    for _ in range(6236, 12500):
        ram = native.memory()
        position, _, disabled = location(ram, game)
        if (position == EXPECTED_START[game] and ram[0x2ef] == 1 and
                not disabled & 0x81 and not ram[0xba0] and not ram[0x4ab]):
            break
        wait = wait + 1 if text_gate(ram) else 0
        native.tick(*(["a"] if wait == 32 else []))
    else:
        raise ValueError(f"{game}: expected a real first controllable viewport.")
    return ram


def read_landing(core, rom, game, speed=2):
    with NativeStartup(core, rom) as native:
        ram = advance_to_landing(native, game, speed)
        source = []
        for _ in range(60):
            source.append(pattern_plane(native.state_sections("vram")["vram"]))
            native.tick()
        return ram[0xd25], source


def phase_at_landing(loop, frames, base, actual, *, tiles=None):
    if tiles is None:
        tiles = sorted(set().union(*frames))
    if not tiles:
        return 0
    sl = lambda plane, tile: plane[tile*TILE_BYTES:(tile+1)*TILE_BYTES]
    rendered = [b"".join(frame.get(tile, sl(base, tile)) for tile in tiles) for frame in frames]
    source = [b"".join(sl(frame, tile) for tile in tiles) for frame in actual]

    def at(age):
        return rendered[age if age < len(frames) else loop + (age - loop) % (len(frames) - loop)]

    candidates = [i for i in range(len(frames)) if all(at(i + dt) == frame for dt, frame in enumerate(source))]
    if len(candidates) != 1:
        raise ValueError(f"The original first-room animation phase was not unique: {candidates}")
    return candidates[0]


def pack(game, group, loop, frames, phase):
    header = struct.pack("<4sBBBHHH", b"ORTN", 1, 1 if game == "ages" else 2, group, len(frames), loop, phase)
    body = bytearray()
    for frame in frames:
        body += struct.pack("<H", len(frame))
        for tile, pattern in frame.items():
            body += struct.pack("<H", tile) + pattern
    return header + zlib.compress(body, 9)


def capture(game, rom, core, assets, groups):
    if md5(rom.read_bytes(), usedforsecurity=False).hexdigest() != PINS[game]:
        raise ValueError(f"{game}: expected the pinned ROM.")
    cases = {}
    for case, (key, _, _) in base_rooms(game, (assets / f"{game}.orat").read_bytes()):
        if key[5] != 0xff and not key[0] & 0x20:
            cases.setdefault(key[5], case)
    first, source = read_landing(core, rom, game)
    for group in sorted(groups or cases):
        if group not in cases:
            raise ValueError(f"{game}: no admitted room with animation group ${group:02x}.")
        case = (0, 0, EXPECTED_START[game][1]) if group == first else cases[group]
        selected, loop, frames, base = capture_group(game, rom, case)
        if selected != group:
            raise ValueError(f"{game}: the native loader selected animation ${selected:02x}, expected ${group:02x}.")
        phase = phase_at_landing(loop, frames, base, source) if group == first else 0
        path = assets / f"{game}-tile-animation-{group:02x}.ortn"
        store(path, pack(game, group, loop, frames, phase))
        print(f"{game} ${group:02x}: prefix {loop}, cycle {len(frames)-loop}, start {phase}", flush=True)


if __name__ == "__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("game", choices=tuple(PINS))
    cli.add_argument("rom", type=Path)
    cli.add_argument("assets", type=Path)
    cli.add_argument("--gambatte", type=Path, required=True)
    cli.add_argument("--group", action="append", type=lambda value: int(value, 16))
    args = cli.parse_args()
    capture(args.game, args.rom, args.gambatte, args.assets, args.group)
