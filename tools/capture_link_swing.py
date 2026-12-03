"""Trace and capture the native level-one Seasons sword swing."""

import argparse
from hashlib import md5, sha256
from importlib.metadata import version
from pathlib import Path
import tempfile

from pyboy import PyBoy

ROM_MD5 = "d109f98637a19c57af16c5e5396a8d51"
PROGRAM = 0xc2c0
LINK = 0xd000
SIZE = 48
ANCHOR = 24
X = 0x68
Y = 0x38
MASK = bytes((248, 0, 248))


def capture(rom, symbols, facing, inputs, render=False):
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

    def read(name):
        return memory[labels[name][1]]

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
                write("wActiveRoom", 0x14)
                write("wLinkObjectIndex", 0xd0)
                emulator.register_file.PC = PROGRAM
            emulator.hook_register(0, 0x100, start, None)
        else:
            emulator.register_file.PC = PROGRAM
        for _ in range(120):
            emulator.tick(1, False)
            if emulator.register_file.PC == PROGRAM + len(code) - 2:
                return
        raise RuntimeError(f"Native swing routine did not return: {routines}")

    def picture():
        write("hOamTail", 0)
        run(("drawAllSpritesUnconditionally", 0))
        memory[0, 0x97f0:0x9800] = [0] * 16
        memory[0, 0x9800:0x9c00] = [0x7f] * 1024
        memory[1, 0x9800:0x9c00] = [0] * 1024
        memory[0xff68] = 0x80
        for value in (0x1f, 0x7c):
            memory[0xff69] = value
        memory[0xff6a] = 0x80
        bank, palette_at = labels["w2TilesetSprPalettes"]
        for value in memory[bank, palette_at:palette_at + 64]:
            memory[0xff6b] = value
        oam = labels["wOam"][1]
        memory[0xfe00:0xfea0] = list(memory[oam:oam + 160])
        memory[0xff42] = 0
        memory[0xff43] = 0
        memory[0xff40] = 0x87  # LCD on, signed BG tile mode, OBJ 8x16.
        emulator.tick(3, True)
        top, left = Y + 16 - ANCHOR, X - ANCHOR
        rgb = emulator.screen.ndarray[top:top + SIZE, left:left + SIZE, :3].tobytes()
        rgba = b"".join(bytes(4) if rgb[i:i + 3] == MASK else rgb[i:i + 3] + b"\xff"
                        for i in range(0, len(rgb), 3))
        if not any(rgba) or rgba[:4] != bytes(4):
            raise RuntimeError("The native sword pose did not rasterize on its transparent mask.")
        return rgba

    try:
        emulator.set_emulation_speed(0)
        run(("loadPaletteHeader", 9),
            ("loadScreenMusicAndSetRoomPack", 0), ("loadTilesetData", 0), ("loadTilesetGraphics", 0),
            ("loadTilesetAndRoomLayout", 0), ("loadRoomCollisions", 0), ("generateVramTilesWithRoomChanges", 0),
            ("initializeRoomBoundaryAndLoadAnimations", 0), ("specialObjectSetOamVariables", 0), boot=True)
        for field, value in (("enabled", 1), ("state", 1), ("direction", facing), ("visible", 0xc1),
                             ("collisionType", 0x80), ("collisionRadiusY", 6), ("collisionRadiusX", 6),
                             ("health", 1), ("yh", Y), ("xh", X)):
            memory[1, labels["w1Link." + field][1]] = value
        write("wScrollMode", 1)
        write("wSwordLevel", 1)
        write("wInventoryA", 5)
        write("wActiveRing", 0xff)
        write("wLinkHealth", 12)
        write("wLinkMaxHealth", 12)
        run(("animateLinkStanding", 0))
        parent = labels["w1ParentItem2"][1]
        poses = []
        trace = bytearray()
        for buttons in inputs:
            write("wKeysPressed", buttons)
            run(("updateSpecialObjects", 0), ("updateItems", 0),
                ("loadLinkAndCompanionAnimationFrame", 0), ("updateItemsPost", 0))
            p = bytes(memory[1, parent:parent + 0x40])
            link = bytes(memory[1, LINK:LINK + 0x40])
            active = bool(p[0] and p[4] == 1)
            phase = (p[0x21] & 7) >> 1 if active else 0xff
            trace.extend(link[0x0a:0x0e] + bytes((link[8], phase, p[0x20] if active else 0,
                                                int(bool(read("wLinkImmobilized"))))))
            if render and active:
                if phase == len(poses):
                    poses.append((p[0x20], picture()))
                elif phase >= len(poses):
                    raise RuntimeError("The sword phases arrived out of order.")
        return poses, bytes(trace)
    finally:
        emulator.stop(save=False)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("seasons", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--trace", action="store_true", help="print the press, redirect, and recovery trace")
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
        if args.trace:
            inputs = [0x81] + [0x40] * 4 + [0x41] + [0x40] * 17 + [0x11] + [0x10] * 22
            _, trace = capture(rom, symbols, 1, inputs)
            print(f"Native sword input: {len(inputs)} ticks SHA-256 {sha256(trace).hexdigest()}")
            for start in range(0, len(trace), 8):
                print(f"{start // 8:02d}", trace[start:start + 8].hex())
            return

        all_poses = bytearray()
        for direction in range(4):
            poses, _ = capture(rom, symbols, direction, [1] + [0] * 20, render=True)
            durations = bytes(duration for duration, _ in poses)
            if durations != bytes((3, 3, 8, 3)):
                raise RuntimeError(f"Unexpected native swing phase durations: {durations.hex()}")
            all_poses.extend(b"".join(pixels for _, pixels in poses))
        args.output.mkdir(parents=True, exist_ok=True)
        temporary = args.output / "seasons-link-swing.tmp"
        temporary.write_bytes(b"ORSW" + bytes((1, 2)) + durations + all_poses)
        temporary.replace(args.output / "seasons-link-swing.orsw")
        print(f"Native swing PPU RGBA SHA-256: {sha256(all_poses).hexdigest()}")


if __name__ == "__main__":
    main()
