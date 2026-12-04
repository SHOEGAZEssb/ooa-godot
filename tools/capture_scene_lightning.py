"""Measure and extract the original shared cinematic lightning part."""
import argparse
from io import BytesIO
from pathlib import Path
import struct
import zlib

from capture_opening_story import store
from capture_room_load_patch import overworld_load
from native_lookup import NativeLookup, PINS

WIDTH, HEIGHT, ANCHOR_X, ANCHOR_Y = 24, 80, 12, 72


def sprite(native, x, y):
    memory = native.memory
    state = BytesIO()
    native.emulator.save_state(state)
    oam = native.labels["wOam"][1]
    memory[oam:oam + 160] = [0] * 160
    native.write("hOamTail", 0)
    native.write("hCameraX", 0)
    native.write("hCameraY", 0)
    native.write("wScrollMode", 1)
    native.run("drawAllSpritesUnconditionally")
    memory[0, 0x97f0:0x9800] = [0] * 16
    memory[0, 0x9800:0x9c00] = [0x7f] * 1024
    memory[1, 0x9800:0x9c00] = [0] * 1024
    memory[0xff68] = 0x80
    for value in (0x1f, 0x7c):
        memory[0xff69] = value
    bank, palette_at = native.labels["w2TilesetSprPalettes"]
    memory[0xff6a] = 0x80
    for value in memory[bank, palette_at:palette_at + 64]:
        memory[0xff6b] = value
    memory[0xfe00:0xfea0] = list(memory[oam:oam + 160])
    memory[0xff42] = memory[0xff43] = 0
    memory[0xff40] = 0x87
    native.emulator.tick(3, True)
    screen = native.emulator.screen.ndarray
    top, left = 16 + y - ANCHOR_Y, x - ANCHOR_X
    pixels = screen[top:top + HEIGHT, left:left + WIDTH, :3].tobytes()
    rgba = b"".join(bytes(4) if pixels[i:i + 3] == b"\xf8\0\xf8" else pixels[i:i + 3] + b"\xff"
                    for i in range(0, len(pixels), 3))
    state.seek(0)
    native.emulator.load_state(state)
    assert len(rgba) == WIDTH * HEIGHT * 4 and any(rgba), "Invalid original lightning artwork."
    return rgba


def capture(native):
    ages = native.name == "ages"
    overworld_load(native, 0, 0x59 if ages else 0x98, 0, 0)
    native.run("loadCommonGraphics")
    native.write("wDisabledObjects", 0)
    native.write("wTextIsActive", 0)
    native.write("wScrollMode", 1)
    slot, x, y = 0xd0c0, 88, 112
    ram = native.memory
    ram[1, slot:slot + 64] = [0] * 64
    ram[1, slot:slot + 4] = [1, 0x27, 1, 4]
    ram[1, slot + 0x0b], ram[1, slot + 0x0d] = y, x
    ram[0xcfd2] = 0x10
    last = first_cue = None
    samples = []
    for frame in range(64):
        if not ram[1, slot]:
            break
        if first_cue is None and ram[0xcfd2] != 0x10:
            first_cue = frame
        if ram[1, slot + 0x1a]:
            key = (ram[1, slot + 0x0f], ram[1, slot + 0x21], bytes(ram[1, slot + 0x22:slot + 0x24]))
            if key != last:
                samples.append((frame, sprite(native, x, y)))
                last = key
        native.run("updateParts")
    else:
        raise ValueError("Original lightning part did not expire.")
    assert first_cue == 3 and frame == 22 and [i for i, _ in samples] == [2,3,4,5,6,8,10,14,18]
    assert ram[0xcfd2] == (0xff if ages else 0x14)
    pack = bytes((WIDTH, HEIGHT, ANCHOR_X, ANCHOR_Y, frame, first_cue, int(ages), len(samples)))
    pack += bytes(i for i, _ in samples) + b"".join(art for _, art in samples)
    print(f"{native.name}: {len(samples)} original lightning frames, cue {first_cue}, expires {frame}.")
    return b"ORLT\x01" + bytes((1 if ages else 2,)) + zlib.compress(pack, 9)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("assets", type=Path)
    args = parser.parse_args()
    args.assets.mkdir(parents=True, exist_ok=True)
    with NativeLookup(args.game, args.rom, PINS[args.game]) as native:
        store(args.assets, f"{args.game}.orlt", capture(native))
