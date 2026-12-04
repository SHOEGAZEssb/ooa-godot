"""Capture the native rescued Maku Tree's quiet and frowning idle animation."""

import argparse
from hashlib import md5, sha256
from importlib.metadata import version
from pathlib import Path
import re
import tempfile

from pyboy import PyBoy

ROM_MD5 = "c4639cc61c049e5a085526bb6cac03bb"
PROGRAM = 0xc2c0
LEFT, TOP, WIDTH, HEIGHT = 56, 0, 72, 64
MASK = bytes((248, 0, 248))
HUD = 16


def capture(rom, symbols):
    labels = {name: (int(bank, 16), int(address, 16)) for bank, address, name in re.findall(
        r"^([0-9a-f]{2}):([0-9a-f]{4}) (\S+)$", symbols, re.M)}
    labels.update({name: (0, int(address, 16))
                   for address, name in re.findall(r"^0000([0-9a-f]{4}) (\S+)$", symbols, re.M)})
    emulator = PyBoy(str(rom), window="null", cgb=True,
                     sound_emulated=False, log_level="ERROR")
    memory = emulator.memory

    def write(name, value):
        memory[labels[name][1]] = value

    def run(*routines, boot=False):
        code = [0xf3, 0x31, 0x10, 0xc1, 0xaf, 0xe0, 0x40, 0x3e, 1, 0xe0, 0x70]
        for routine, arg in routines:
            bank, address = labels[routine]
            code.extend((0x3e, bank or 1, 0xe0, 0x97, 0xea, 0, 0x20, 0x3e, arg,
                         0xcd, address & 255, address >> 8))
        code.extend((0x18, 0xfe))
        memory[PROGRAM:PROGRAM + len(code)] = code
        if boot:
            def start(_):
                write("wLinkObjectIndex", 0xd0)
                write("wcc05", 1)  # admit the dynamic room objects
                write("wActiveRoom", 0x38)
                write("wMakuTreeState", 4)
                write("wLoadedTilesetLayout", 0xff)
                globals_at = labels["wGlobalFlags"][1]
                memory[globals_at + 1] = 0x10  # Maku Tree disappeared
                memory[globals_at + 2] = 0x04  # Maku Tree saved
                memory[labels["wGroup1RoomFlags"][1] + 0x48] = 1
                emulator.register_file.PC = PROGRAM
            emulator.hook_register(0, 0x100, start, None)
        else:
            emulator.register_file.PC = PROGRAM
        for _ in range(120):
            emulator.tick(1, False)
            if emulator.register_file.PC == PROGRAM + len(code) - 2:
                return
        raise RuntimeError(f"Native Maku object call did not return: {routines}")

    def actor(id_byte):
        matches = [(slot, bytes(memory[1, slot:slot + 64]))
                   for slot in range(0xd240, 0xe000, 0x100)
                   if memory[1, slot] and memory[1, slot + 1] == id_byte]
        if len(matches) > 1:
            raise RuntimeError(f"Duplicate Maku interaction ${id_byte:02x}.")
        return matches[0] if matches else (None, None)

    def picture():
        oam = labels["wOam"][1]
        write("hOamTail", 0)
        write("hCameraX", 0)
        write("hCameraY", 0)
        memory[oam:oam + 160] = [0] * 160
        run(("drawAllSpritesUnconditionally", 0))
        v = list(memory[oam:oam + 160])
        # No Link is drawn in this isolated PPU capture. The flower is first
        # at priority 2; its parent is priority 3.
        if memory[labels["hOamTail"][1]] != 48:
            raise RuntimeError("The Maku pair did not emit its 12 hardware sprites.")
        blossom = [v[i:i + 4] for i in range(0, 20, 4)]
        bounds = (min(part[1] for part in blossom) - 8, min(part[0] for part in blossom) - 32,
                  max(part[1] for part in blossom), max(part[0] for part in blossom) - 16)
        if bounds != (88, -7, 121, 17):
            raise RuntimeError(f"Unexpected Maku blossom sprite bounds: {bounds}.")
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
        memory[0xfe00:0xfea0] = v
        memory[0xff42] = 0
        memory[0xff43] = 0
        memory[0xff40] = 0x87
        emulator.tick(3, True)
        top = TOP + HUD
        rgb = emulator.screen.ndarray[top:top + HEIGHT, LEFT:LEFT + WIDTH, :3].tobytes()
        rgba = b"".join(bytes(4) if rgb[i:i + 3] == MASK else rgb[i:i + 3] + b"\xff"
                        for i in range(0, len(rgb), 3))
        if not any(rgba) or rgba[:4] != bytes(4):
            raise RuntimeError("The Maku object did not rasterize on the native transparent mask.")
        return rgba

    def load(room, state, boot=False):
        if not boot:
            write("wActiveRoom", room)
            write("wMakuTreeState", state)
            run(("clearDynamicInteractions", 0), ("clearEnemies", 0), ("clearParts", 0))
        run(("loadPaletteHeader", 0x0f), ("loadScreenMusicAndSetRoomPack", 0),
            ("loadTilesetData", 0), ("loadTilesetGraphics", 0), ("loadTilesetAndRoomLayout", 0),
            ("loadRoomCollisions", 0), ("generateVramTilesWithRoomChanges", 0),
            ("initializeRoomBoundaryAndLoadAnimations", 0), ("initializeRoom", 0), boot=boot)
        write("wScrollMode", 0)  # entering from offscreen; room logic is active
        write("wDisabledObjects", 0)

    def observe():
        run(("refreshLoadedTreeGfx", 0), ("updateInteractions", 0))
        tree_address, tree = actor(0x87)
        flower_address, flower = actor(0x86)
        if tree is None or flower is None or tree[2] != 0 or flower[2] != 0:
            raise RuntimeError("The native room did not admit exactly one parent and flower.")
        if tree[10:14] != bytes((0, 0x40, 0, 0x50)) or flower[10:14] != tree[10:14]:
            raise RuntimeError("The native flower did not inherit the tree's position.")
        if tree[0x1a] != 0x83 or flower[0x1a] != 0x82:
            raise RuntimeError("The native pair's visibility or sprite priority changed.")
        if (int.from_bytes(tree[0x16:0x18], "little") != flower_address or
                int.from_bytes(flower[0x18:0x1a], "little") != tree_address):
            raise RuntimeError("The native tree and flower must reference each other.")
        return tree[0x1e:0x20] + flower[0x1e:0x20], tree[0x22:0x24]

    try:
        emulator.set_emulation_speed(0)
        pack = bytearray(b"ORMK" + bytes((1, LEFT, TOP, WIDTH, HEIGHT)))
        for state, intro, cycle in ((4, 0, 200), (7, 8, 24)):
            load(0x38, state, boot=state == 4)
            images = []
            frames = []
            phase_key = None
            trace = bytearray()
            for tick in range(intro + cycle):
                key = observe()
                if key != phase_key:
                    rgba = picture()
                    if rgba not in images:
                        images.append(rgba)
                    frames.append([0, images.index(rgba)])
                    phase_key = key
                frames[-1][0] += 1
                trace.append(frames[-1][1])
            loop = next(index for index in range(len(frames))
                        if sum(duration for duration, _ in frames[:index]) == intro)
            # Verify the original sequence for a second loop, without resetting
            # any state or relying on duration in an animation table comment.
            repeated = bytearray()
            for expected in trace[intro:]:
                observe()
                pose = picture()
                if pose != images[expected]:
                    raise RuntimeError(f"Native Maku state {state} did not repeat the measured loop.")
                repeated.append(images.index(pose))
            load(0x48, state)
            run(("updateInteractions", 0))
            if actor(0x86)[1] is not None or actor(0x87)[1] is not None:
                raise RuntimeError("Maku interactions survived the room unload.")
            load(0x38, state)
            observe()
            if picture() != images[0]:
                raise RuntimeError("The Maku pair did not restart on a fresh entrance.")

            pack.extend((state, loop, len(frames), len(images)))
            pack.extend(bytes(value for frame in frames for value in frame))
            pack.extend(b"".join(images))
            print(f"Maku state {state}: loop={loop} frames={frames} visible PPU SHA-256={sha256(b''.join(images)).hexdigest()}")
            print(f"Maku state {state}: {len(trace) + len(repeated)} idle ticks SHA-256={sha256(trace + repeated).hexdigest()}")
        return bytes(pack)
    finally:
        emulator.stop(save=False)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ages", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    if version("pyboy") != "2.9.0":
        raise RuntimeError("Install the pinned PyBoy 2.9.0 dependency.")
    source = args.ages.read_bytes()
    if len(source) != 0x100000 or md5(source, usedforsecurity=False).hexdigest() != ROM_MD5:
        raise ValueError("Ages ROM does not match the pinned build.")
    symbols = args.ages.with_suffix(".sym").read_text(encoding="utf-8")
    with tempfile.TemporaryDirectory() as work:
        rom = Path(work) / "ages.gbc"
        rom.write_bytes(source)
        pack = capture(rom, symbols)
    args.output.mkdir(parents=True, exist_ok=True)
    temporary = args.output / "ages-maku-tree.tmp"
    temporary.write_bytes(pack)
    temporary.replace(args.output / "ages-maku-tree.ormk")

    # Export each authored room sprite loop without the legacy fixture header.
    offset = 9
    while offset < len(pack):
        variant, loop, frames, poses = pack[offset:offset + 4]
        offset += 4
        size = frames * 2 + poses * WIDTH * HEIGHT * 4
        name = f"ages-room-sprite-0038-{variant:02x}"
        payload = b"ORRA" + bytes((1, 0, 0x38, variant, LEFT, TOP, WIDTH, HEIGHT, loop, frames, poses))
        temporary = args.output / (name + ".tmp")
        temporary.write_bytes(payload + pack[offset:offset + size])
        temporary.replace(args.output / (name + ".orra"))
        offset += size


if __name__ == "__main__":
    main()
