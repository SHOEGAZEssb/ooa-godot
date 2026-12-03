"""Capture admission and the initial Darknut sprite from southern Temple Remains."""

import argparse
from hashlib import md5, sha256
from importlib.metadata import version
from pathlib import Path
import tempfile

from pyboy import PyBoy

ROM_MD5 = "d109f98637a19c57af16c5e5396a8d51"
PROGRAM = 0xc2c0
SLOT_BASE = 0xd000
ENEMY = 0x80
ROOM = 0x24
DARKNUT = 0x48
SIZE = 32
ANCHOR = 16
MASK = bytes((248, 0, 248))


def capture(rom, symbols, season):
    labels = {}
    for line in symbols.splitlines():
        fields = line.split()
        if len(fields) != 2:
            continue
        location, label = fields
        if ":" in location:
            bank, address = location.split(":")
            labels[label] = int(bank, 16), int(address, 16)
        elif len(location) == 8 and location.startswith("0000"):
            labels[label] = 0, int(location, 16)

    emulator = PyBoy(str(rom), window="null", cgb=True,
                     sound_emulated=False, log_level="ERROR")
    memory = emulator.memory

    def write(name, value):
        memory[labels[name][1]] = value

    def run(*routines, boot=False):
        code = [
            0xf3, 0x31, 0x10, 0xc1, 0xaf, 0xe0, 0x40,   # DI, stack, LCD off
            0x3e, 1, 0xe0, 0x70,                        # WRAM bank 1
        ]
        for routine, arg in routines:
            bank, address = labels[routine]
            code.extend((0x3e, bank or 1, 0xe0, 0x97, 0xea, 0, 0x20, 0x16, 0xd0,
                         0x3e, arg, 0xcd, address & 255, address >> 8))
        code.extend((0x18, 0xfe))
        memory[PROGRAM:PROGRAM + len(code)] = code
        if boot:
            def start(_):
                write("wActiveRoom", ROOM)
                write("wRoomStateModifier", season)
                write("wLinkObjectIndex", 0xd0)
                emulator.register_file.PC = PROGRAM
            emulator.hook_register(0, 0x100, start, None)
        else:
            emulator.register_file.PC = PROGRAM
        for _ in range(120):
            emulator.tick(1, False)
            if emulator.register_file.PC == PROGRAM + len(code) - 2:
                return
        raise RuntimeError(f"Native object routine did not return: {routines}")

    def slot(index):
        start = SLOT_BASE + index * 0x100 + ENEMY
        return bytes(memory[1, start:start + 64])

    try:
        emulator.set_emulation_speed(0)
        run(("loadPaletteHeader", 9),
            ("loadScreenMusicAndSetRoomPack", 0), ("loadTilesetData", 0), ("loadTilesetGraphics", 0),
            ("loadTilesetAndRoomLayout", 0), ("loadRoomCollisions", 0), ("generateVramTilesWithRoomChanges", 0),
            ("initializeRoomBoundaryAndLoadAnimations", 0), ("refreshObjectGfx", 0), ("parseObjectData", 0),
            boot=True)
        enemies = [(index, slot(index)) for index in range(16) if slot(index)[0]]
        # No enemies are defeated in this fixture. The fresh-room loader must
        # produce the same occupied slots on another visit under this state.
        run(("clearEnemies", 0), ("parseObjectData", 0))
        reloaded = [(index, slot(index)) for index in range(16) if slot(index)[0]]
        if [item[:2] for item in reloaded] != [item[:2] for item in enemies]:
            raise RuntimeError(f"Native season {season} enemy slots changed after reloading the same room.")
        actors = [(index, data) for index, data in enemies if data[1] == DARKNUT]
        if not actors:
            return bytes((0,)), None
        if len(actors) != 1:
            raise RuntimeError("The ROM did not load exactly one expected Darknut.")
        index, spawn = actors[0]
        x, y = spawn[13], spawn[11]
        write("wScrollMode", 1)
        run(("updateEnemies", 0), ("updateParts", 0))
        data = slot(index)
        write("hOamTail", 0)
        run(("drawAllSpritesUnconditionally", 0))
        oam = labels["wOam"][1]
        # Sixteen-pixel-tall CGB objects: two body sprites and one sword.
        if memory[labels["hOamTail"][1]] != 12:
            raise RuntimeError("The initialized Darknut did not draw body and sword.")
        memory[0, 0x9800:0x9c00] = [0] * 0x400
        memory[1, 0x9800:0x9c00] = [0] * 0x400
        memory[0, 0x87f0:0x8800] = [0] * 16
        memory[0, 0x9800:0x9c00] = [0x7f] * 0x400
        memory[0xff68] = 0x80
        for color in (0x1f, 0x7c):
            memory[0xff69] = color
        memory[0xff6a] = 0x80
        bank, palette_at = labels["w2TilesetSprPalettes"]
        for color in memory[bank, palette_at:palette_at + 64]:
            memory[0xff6b] = color
        memory[0xfe00:0xfea0] = list(memory[oam:oam + 160])
        memory[0xff42] = 0
        memory[0xff43] = 0
        memory[0xff40] = 0x97
        emulator.tick(3, True)
        top, left = y + 16 - ANCHOR, x - ANCHOR
        rgb = emulator.screen.ndarray[top:top + SIZE, left:left + SIZE, :3].tobytes()
        rgba = b"".join(bytes(4) if rgb[i:i + 3] == MASK else rgb[i:i + 3] + b"\xff"
                        for i in range(0, len(rgb), 3))
        if not any(rgba) or rgba[:4] != bytes(4):
            raise RuntimeError("Native Darknut sprite did not render on the expected background.")
        return bytes((1, index, spawn[1], spawn[2], x, y, data[8], data[4])), rgba
    finally:
        emulator.stop(save=False)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("seasons", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    if version("pyboy") != "2.9.0":
        raise RuntimeError("Install the pinned PyBoy 2.9.0 dependency.")
    data = args.seasons.read_bytes()
    if len(data) != 0x100000 or md5(data, usedforsecurity=False).hexdigest() != ROM_MD5:
        raise ValueError("Seasons ROM does not match the pinned build.")
    symbols = args.seasons.with_suffix(".sym").read_text(encoding="utf-8")
    with tempfile.TemporaryDirectory() as work:
        rom = Path(work) / "seasons.gbc"
        rom.write_bytes(data)
        records = []
        pictures = []
        for season in range(4):
            record, rgba = capture(rom, symbols, season)
            records.append(record)
            if rgba is not None:
                pictures.append(rgba)
            print(f"Season {season}: {record.hex()}, pose SHA-256 {sha256(rgba or b'').hexdigest()}")
    if not pictures or any(pose != pictures[0] for pose in pictures[1:]):
        raise RuntimeError("This capture format requires a shared initial pose.")
    args.output.mkdir(parents=True, exist_ok=True)
    pack = b"ORDE" + bytes((1, 2, ROOM)) + b"".join(records) + pictures[0]
    temporary = args.output / "seasons-temple-darknut.tmp"
    temporary.write_bytes(pack)
    temporary.replace(args.output / "seasons-temple-darknut.orde")


if __name__ == "__main__":
    main()
