"""Extract the original era or season badge artwork and HUD motion."""
import argparse
from pathlib import Path
import struct

from capture_prologue import EXPECTED_START
from capture_room_load_patch import overworld_load
from capture_tileset_animation import advance_to_landing
from native_lookup import NativeLookup, PINS
from native_startup import NativeStartup

BADGE = 0xe0
WIDTH, HEIGHT = 32, 16


def capture_variant(native, variant):
    game, memory = native.name, native.memory
    overworld_load(native, 0, EXPECTED_START[game][1], variant, 0)
    native.run("loadCommonGraphics")
    native.write("wLoadingRoomPack", 0)
    if game == "ages":
        native.write("wTilesetFlags", 1 | (variant << 7))
    native.write("wDisabledObjects", 0)
    native.write("hActiveObjectType", 0x40)
    slot = 0xd240
    memory[1, slot:slot+64] = [0] * 64
    memory[1, slot:slot+2] = [0x81, BADGE]
    native.run("interactionCodee0", object_page=slot >> 8)
    centers = []
    for _ in range(120):
        if not memory[1, slot]:
            break
        centers.append(memory[1, slot + 13])
        native.run("interactionCodee0", object_page=slot >> 8)
    else:
        raise ValueError("The original badge did not leave the viewport.")

    memory[1, slot:slot+64] = [0] * 64
    memory[1, slot:slot+2] = [0x81, BADGE]
    native.run("interactionCodee0", object_page=slot >> 8)
    memory[1, slot+13] = WIDTH // 2
    native.run("refreshLoadedTreeGfx")
    native.write("hCameraX", 0)
    native.write("hCameraY", 0)
    native.write("wScrollMode", 1)
    native.write("hOamTail", 0)
    native.run("drawAllSpritesUnconditionally")
    tail, start = native.read("hOamTail"), native.labels["wOam"][1]
    bank, palettes = native.labels["w2TilesetSprPalettes"]
    colors = memory[bank, palettes:palettes+64]
    if tail != 16:
        raise ValueError("Expected the badge's four original sprites.")
    pixels = bytearray(WIDTH * HEIGHT * 4)
    for i, (y, x, tile, attr) in enumerate(struct.iter_unpack("4B", bytes(memory[start:start+tail]))):
        if (y, x) != (34, i * 8 + 8):
            raise ValueError("Unexpected original badge geometry.")
        for dy in range(HEIGHT):
            row = (HEIGHT-1-dy if attr & 0x40 else dy) * 2
            address = 0x8000 + (tile & 0xfe) * 16 + row
            low, high = memory[(attr >> 3) & 1, address:address+2]
            for dx in range(8):
                shift = dx if attr & 0x20 else 7-dx
                index = ((high >> shift) & 1) * 2 + ((low >> shift) & 1)
                if not index:
                    continue
                a = ((attr & 7) * 4 + index) * 2
                value = colors[a] | (colors[a+1] << 8)
                out = (dy * WIDTH + i*8 + dx) * 4
                pixels[out:out+4] = bytes(((value & 31) << 3, ((value >> 5) & 31) << 3,
                                           ((value >> 10) & 31) << 3, 255))
    if not any(pixels):
        raise ValueError("The original badge graphics did not load.")
    return bytes(centers), bytes(pixels)


def opening_phase(core, rom, game, motion):
    with NativeStartup(core, rom) as native:
        advance_to_landing(native, game)
        positions = []
        for _ in range(70):
            oam = native.state_sections("hram")["hram"]
            entry = next((x for y, x, tile, f in struct.iter_unpack("4B", oam[:160])
                          if y == 34 and tile == 0x20 and f == 0), None)
            positions.append((entry + 8) & 255 if entry is not None else None)
            native.tick()
        if positions[0] is None:
            if any(x is not None for x in positions):
                raise ValueError("The opening badge does not have a stable admission point.")
            return 255
        return motion.index(positions[0])


def capture(game, rom, core):
    count = 2 if game == "ages" else 4
    with NativeLookup(game, rom, PINS[game]) as native:
        motion, first = capture_variant(native, 0)
    art = [first]
    for variant in range(1, count):
        with NativeLookup(game, rom, PINS[game]) as native:
            next_motion, pixels = capture_variant(native, variant)
        if motion != next_motion:
            raise ValueError("Original badge motion changed with its artwork.")
        art.append(pixels)
    phase = opening_phase(core, rom, game, motion)
    # After an ordinary Save & Quit, the first controllable viewport of both
    # original games shows the badge at x=24 (object center x=40).
    resume = motion.index(40)
    print(f"{game}: {count} badge variants, opening phase {phase}, resume phase {resume}.")
    return b"OREB" + bytes((1, 1 if game == "ages" else 2, count, phase, resume, len(motion))) + motion + b"".join(art)


if __name__ == "__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("game", choices=tuple(PINS))
    cli.add_argument("rom", type=Path)
    cli.add_argument("assets", type=Path)
    cli.add_argument("--gambatte", type=Path, required=True)
    args = cli.parse_args()
    args.assets.mkdir(parents=True, exist_ok=True)
    payload = capture(args.game, args.rom, args.gambatte)
    target = args.assets / f"{args.game}.oreb"
    temporary = target.with_suffix(".oreb.tmp")
    temporary.write_bytes(payload)
    temporary.replace(target)
