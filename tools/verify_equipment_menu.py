"""Verify the ordinary Oracle equipment cursor and swaps, with original menu artwork."""

import argparse
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS

# Native keys: right, down, A, B, left, up; each sample is a fresh press.
GRANTS = (5, 0x17, 6, 0x15, 0x16, 3)
INPUTS = (0x20, 0x10, 0x80, 2, 0x40, 0x10, 1, 0x10, 3, 0x10, 2, 0x20, 0x10, 0x21, 0x20, 0x12)
COMMON_ITEMS = (3, 5, 6, 0x15, 0x16, 0x17, 0x19)


def grant(native, item):
    native.emulator.register_file.C = 1
    native.run("giveTreasure", argument=item)


def initialize(native):
    native.run("getChestData")
    native.write("wLinkMaxHealth", 12)
    native.write("wLinkHealth", 12)
    native.write("wMenuActiveState", 0)


def verify(game, rom):
    with NativeLookup(game, rom, PINS[game]) as native:
        initialize(native)
        for item in GRANTS:
            grant(native, item)
        storage = native.labels["wInventoryStorage"][1]
        assert bytes(native.memory[storage:storage + 16]) == bytes(GRANTS[2:]) + bytes(12)
        native.run("runInventoryMenu", argument=0)
        trace = bytearray()
        for input in INPUTS:
            native.write("wKeysPressed", input)
            native.write("wKeysJustPressed", input)
            native.write("wPaletteThread_mode", 0)
            native.run("runInventoryMenu", argument=0)
            trace.extend((native.read("wInventorySubmenu0CursorPos"), native.read("wInventoryB"), native.read("wInventoryA")))
            trace.extend(bytes(native.memory[storage:storage + 16]))
        print(f"{game}: {len(INPUTS)} native equipment commands SHA256={sha256(trace).hexdigest()}")


def picture(native, registers="wGfxRegs2"):
    memory = native.memory
    for bank, label in ((0, "w4TileMap"), (1, "w4AttributeMap")):
        _, addr = native.labels[label]
        memory[bank, 0x9800:0x9c00] = list(memory[4, addr:addr + 0x400])
    bank, addr = native.labels["w2TilesetBgPalettes"]
    memory[0xff68] = 0x80
    for color in memory[bank, addr:addr + 64]:
        memory[0xff69] = color
    memory[0xff42] = native.read(f"{registers}.SCY")
    memory[0xff43] = 0
    memory[0xff40] = native.read(f"{registers}.LCDC") & ~0x22
    native.emulator.tick(3, True)
    return native.emulator.screen.ndarray[:, :, :3].copy()


def capture(game, rom, directory):
    # The native menu has a 16-pixel HUD above a separately recyclable 128-pixel field.
    items = COMMON_ITEMS + ((0x0F,) if game == "ages" else (0x13,))
    with NativeLookup(game, rom, PINS[game]) as native:
        initialize(native)
        native.run("runInventoryMenu", argument=0)
        base = picture(native)[32:136, :, :].tobytes()
    icons = bytearray()
    for item in items:
        with NativeLookup(game, rom, PINS[game]) as native:
            initialize(native)
            grant(native, item)
            native.write("wInventoryStorage", item)
            native.write("wInventoryB", 0)
            native.run("runInventoryMenu", argument=0)
            # Entry $63 in the original slot-position table, plus the 16-pixel HUD.
            icon = picture(native)[40:56, 24:48, :].tobytes()
            assert len(icon) == 24 * 16 * 3 and len(set(icon)) > 2
            icons.append(item)
            icons.extend(icon)
    directory.mkdir(parents=True, exist_ok=True)
    file = directory / f"{game}-equipment.orev"
    temporary = file.with_suffix(".tmp")
    temporary.write_bytes(b"OREV\x02" + bytes((1 if game == "ages" else 2, len(items))) + base + icons)
    temporary.replace(file)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom)
    if args.art_directory is not None:
        capture(args.game, args.rom, args.art_directory)
