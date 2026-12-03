"""Generate ordinary Link walking and wall-pushing poses with the original Ages or Seasons sprite routines."""

import argparse
from hashlib import md5, sha256
from importlib.metadata import version
from pathlib import Path
import re
import tempfile

from pyboy import PyBoy

GAMES = {
    "ages": ("c4639cc61c049e5a085526bb6cac03bb", 1, 0x38),
    "seasons": ("d109f98637a19c57af16c5e5396a8d51", 2, 0x14),
}
PROGRAM = 0xc2c0
LINK = 0xd000
CENTER = 64
SIZE = 24
ANCHOR = (12, 12)
HUD_HEIGHT = 16
MASK_RGB = bytes((248, 0, 248))
# Angle, tick count. A missing angle exercises the scrolling early return.
INPUT_TRACE = ((0xff, 3), (8, 86), (12, 4), (16, 7), (20, 6), (0xff, 2),
               (24, 9), (28, 5), (0, 4), (4, 7), (None, 47), (0xff, 1))


def capture(rom, symbols, game):
    _, game_id, room = GAMES[game]
    labels = {name: (int(bank, 16), int(address, 16))
              for bank, address, name in re.findall(
                  r"^([0-9a-f]{2}):([0-9a-f]{4}) (\S+)$", symbols, re.M)}
    labels.update({name: (0, int(address, 16))
                   for address, name in re.findall(r"^0000([0-9a-f]{4}) (\S+)$", symbols, re.M)})
    emulator = PyBoy(str(rom), window="null", cgb=True,
                     sound_emulated=False, log_level="ERROR")
    memory = emulator.memory

    def write(name, value):
        memory[labels[name][1]] = value

    def read_link(field, count=1):
        start = labels["w1Link." + field][1]
        return bytes(memory[1, start:start + count])

    def set_link(field, value):
        memory[1, labels["w1Link." + field][1]] = value

    def run(*calls, boot=False):
        code = [0xf3, 0x31, 0x10, 0xc1, 0xaf, 0xe0, 0x40,   # DI, stack, LCD off
                0x3e, 1, 0xe0, 0x70]                        # WRAM bank 1
        for name, argument in calls:
            bank, address = labels[name]
            bank = bank or 1
            code.extend((0x3e, bank, 0xe0, 0x97, 0xea, 0, 0x20,
                         0x3e, argument, 0x16, 0xd0,        # A argument and D = Link
                         0xcd, address & 255, address >> 8))
        code.extend((0x18, 0xfe))
        memory[PROGRAM:PROGRAM + len(code)] = code
        if boot:
            def start(_):
                write("wActiveRoom", room)
                write("wLinkObjectIndex", 0xd0)
                emulator.register_file.PC = PROGRAM
            emulator.hook_register(0, 0x100, start, None)
        else:
            emulator.register_file.PC = PROGRAM
        for _ in range(120):
            emulator.tick(1, False)
            if emulator.register_file.PC == PROGRAM + len(code) - 2:
                return
        raise RuntimeError(f"Native sprite routine did not return: {calls}")

    def frame(allow_single=False):
        write("hOamTail", 0)
        write("hCameraX", 0)
        write("hCameraY", 0)
        write("wScrollMode", 1)
        run(("loadLinkAndCompanionAnimationFrame", 0), ("drawAllSpritesUnconditionally", 0))
        _, oam = labels["wOam"]
        count = memory[labels["hOamTail"][1]]
        if count != 8 and not (allow_single and count == 4):
            raise RuntimeError(f"Unexpected OAM size for Link pose: {count}.")
        gfx = bytes(memory[1, 0x8700:0x8740])
        if not any(gfx):
            raise RuntimeError("Link's native graphics are empty.")
        # Convert hardware coordinates to the playfield, excluding the HUD.
        sprites = bytearray()
        for slot in range(oam, oam + count, 4):
            y, x, tile, attributes = memory[slot:slot + 4]
            sprites.extend((y - 16 - HUD_HEIGHT - CENTER + ANCHOR[1],
                            x - 8 - CENTER + ANCHOR[0], tile, attributes))
        if count == 4:
            sprites.extend((0xff, 0, 0, 0))  # empty second entry
        return bytes(sprites) + gfx

    def ppu_pose(palette):
        # Observe the hardware renderer against a solid unused mask color.
        memory[0, 0x9800:0x9c00] = [0] * 1024
        memory[1, 0x9800:0x9c00] = [0] * 1024
        memory[0, 0x8000:0x8010] = [0] * 16
        memory[0xff68] = 0x80
        for color in (0x1f, 0x7c):
            memory[0xff69] = color
        memory[0xff6a] = 0x80
        for color in palette:
            memory[0xff6b] = color
        oam = labels["wOam"][1]
        memory[0xfe00:0xfea0] = list(memory[oam:oam + 160])
        memory[0xff42] = 0
        memory[0xff43] = 0
        memory[0xff40] = 0x97  # LCD, unsigned BG, 8x16 OBJ, BG
        emulator.tick(3, True)
        x, y = CENTER - ANCHOR[0], HUD_HEIGHT + CENTER - ANCHOR[1]
        rgb = emulator.screen.ndarray[y:y + SIZE, x:x + SIZE, :3].tobytes()
        return b"".join(bytes(4) if rgb[i:i + 3] == MASK_RGB
                        else rgb[i:i + 3] + b"\xff" for i in range(0, len(rgb), 3))

    try:
        emulator.set_emulation_speed(0)
        run(("loadPaletteHeader", 9),
            ("loadScreenMusicAndSetRoomPack", 0),
            ("loadTilesetData", 0),
            ("loadTilesetGraphics", 0),
            ("loadTilesetAndRoomLayout", 0),
            ("loadRoomCollisions", 0),
            ("generateVramTilesWithRoomChanges", 0),
            ("specialObjectSetOamVariables", 0), boot=True)
        memory[1, LINK] = 1
        set_link("yh", CENTER)
        set_link("xh", CENTER)
        set_link("visible", 0x80)
        bank, palette_at = labels["w2TilesetSprPalettes"]
        palette = bytes(memory[bank, palette_at:palette_at + 8])
        if not any(palette):
            raise RuntimeError("The native palette is empty.")
        # Capture the base and forced-push graphics using the same clock. The
        # real-input trace below verifies when the ROM selects each set.
        frames = []
        for pushing in (False, True):
            write("wForceLinkPushAnimation", int(pushing))
            reference = sha256()
            for direction in range(4):
                set_link("direction", direction)
                run(("animateLinkStanding", 0))
                seen = {}
                direction_frames = []
                for _ in range(16):
                    pointer = read_link("animPointer", 2)
                    if pointer in seen:
                        break
                    seen[pointer] = len(direction_frames)
                    duration = read_link("animCounter")[0]
                    direction_frames.append(bytes((duration,)) + frame())
                    rgba = ppu_pose(palette)
                    if not any(rgba) or rgba[:4] != bytes(4):
                        raise RuntimeError("Native sprite did not render on the expected background.")
                    reference.update(rgba)
                    for _ in range(duration):
                        run(("animateLinkWalking", 0))
                else:
                    raise RuntimeError("Native walking animation did not loop.")
                frames.append((seen[pointer], direction_frames))
            print(f"Native {'push' if pushing else 'walk'} PPU RGBA SHA-256: {reference.hexdigest()}")

        if game == "seasons":
            write("wForceLinkPushAnimation", 0)
            set_link("direction", 1)
            run(("animateLinkStanding", 0))
            motion = bytearray()
            for angle, ticks in INPUT_TRACE:
                for _ in range(ticks):
                    if angle is None:
                        write("wScrollMode", 8)
                        run(("linkState01", 0))
                    else:
                        write("wScrollMode", 1)
                        write("wLinkAngle", angle)
                        run(("animateLinkStanding" if angle == 0xff else "animateLinkWalking", 0),
                            ("updateLinkDirectionFromAngle", 0))
                    motion.extend((read_link("direction")[0], seen[read_link("animPointer", 2)]))
            print(f"Native facing/animation: {len(motion) // 2} ticks, SHA-256: {sha256(motion).hexdigest()}")
            # Start from the Godot preview spawn and walk up towards the north wall.
            set_link("direction", 1)
            set_link("state", 1)
            set_link("health", 12)
            write("wLinkHealth", 12)
            write("wLinkMaxHealth", 12)
            for field, value in (("y", 0x80), ("yh", 0x38), ("x", 0x80), ("xh", 0x96)):
                set_link(field, value)
            write("wScrollMode", 1)
            run(("animateLinkStanding", 0))
            motion = bytearray()
            for buttons, ticks in ((0x40, 35), (0, 3), (0x60, 12), (0x40, 15), (0x80, 8)):
                for _ in range(ticks):
                    write("wKeysPressed", buttons)
                    run(("updateSpecialObjects", 0), ("loadLinkAndCompanionAnimationFrame", 0))
                    values = read_link("y", 4) + read_link("adjacentWallsBitset") + bytes((
                        read_link("direction")[0], seen[read_link("animPointer", 2)],
                        memory[labels["wLinkPushingDirection"][1]]))
                    motion.extend(values)
            print(f"Native wall input: {len(motion) // 8} ticks, SHA-256: {sha256(motion).hexdigest()}")
            # Check both probes separately, both together, and unrelated wall
            # bits for every possible held-key combination in each facing.
            probes = bytearray()
            for direction, (first, second) in enumerate(((0x80, 0x40), (1, 2), (0x10, 0x20), (4, 8))):
                set_link("direction", direction)
                for mask in (0, first, second, first | second, 0xff):
                    set_link("adjacentWallsBitset", mask)
                    for keys in range(16):
                        write("wGameKeysPressed", keys << 4)
                        run(("loadLinkAndCompanionAnimationFrame", 0))
                        probes.append(memory[labels["wLinkPushingDirection"][1]])
            print(f"Native push selection: {len(probes)} cases, SHA-256: {sha256(probes).hexdigest()}")
        # Collect the three visible frames of the ordinary pit fall.
        write("wForceLinkPushAnimation", 0)
        set_link("direction", 1)
        set_link("yh", CENTER)
        set_link("xh", CENTER)
        set_link("visible", 0x80)
        run(("specialObjectSetAnimation", 0x0d))
        falling = []
        reference = sha256()
        for _ in range(3):
            duration = read_link("animCounter")[0]
            falling.append(bytes((duration,)) + frame(allow_single=True))
            reference.update(ppu_pose(palette))
            for _ in range(duration):
                run(("specialObjectAnimate", 0))
        if not read_link("animParameter")[0] & 0x80:
            raise RuntimeError("The native fall did not reach its terminal frame.")
        print(f"Native pit-fall PPU RGBA SHA-256: {reference.hexdigest()}")

        return b"ORLW" + bytes((3, game_id)) + palette + b"".join(
            bytes((len(poses), loop)) + b"".join(poses) for loop, poses in frames) + b"".join(falling)
    finally:
        emulator.stop(save=False)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("rom", type=Path)
    parser.add_argument("--game", choices=GAMES, default="seasons")
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    if version("pyboy") != "2.9.0":
        raise RuntimeError("Install the pinned PyBoy 2.9.0 dependency.")
    data = args.rom.read_bytes()
    if len(data) != 0x100000 or md5(data, usedforsecurity=False).hexdigest() != GAMES[args.game][0]:
        raise ValueError(f"{args.game} ROM does not match the pinned build.")
    symbols = args.rom.with_suffix(".sym").read_text(encoding="utf-8")
    with tempfile.TemporaryDirectory() as work:
        rom = Path(work) / (args.game + ".gbc")
        rom.write_bytes(data)
        pack = capture(rom, symbols, args.game)
    args.output.mkdir(parents=True, exist_ok=True)
    name = args.game + ".orlw"
    temporary = args.output / (name + ".tmp")
    temporary.write_bytes(pack)
    temporary.replace(args.output / name)
    print(f"{name} {sha256(pack).hexdigest()}")


if __name__ == "__main__":
    main()
