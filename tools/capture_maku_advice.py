"""Capture the Maku Tree advice and Maku Path title from the pinned Ages ROM."""

import argparse
from hashlib import md5, sha256
from importlib.metadata import version
from io import BytesIO
from pathlib import Path
import re
import struct
import tempfile
import zlib

from pyboy import PyBoy

ROM_MD5 = "c4639cc61c049e5a085526bb6cac03bb"
PROGRAM = 0xc2c0
LEFT, WIDTH, HEIGHT = 8, 144, 40
LINK = 0xd000


def capture(rom, symbols, dungeon_title=False):
    room, group, text_high, text_low = (4, 4, 6, 0) if dungeon_title else (0x38, 0, 9, 3)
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
            code.extend((0x3e, bank or 1, 0xe0, 0x97, 0xea, 0, 0x20, 0x3e, arg, 0x16, 0xd0,
                         0xcd, address & 255, address >> 8))
        code.extend((0x18, 0xfe))
        memory[PROGRAM:PROGRAM + len(code)] = code
        if boot:
            def start(_):
                write("wLinkObjectIndex", 0xd0)
                write("wcc05", 1)  # admit the dynamic room objects
                write("wActiveGroup", group)
                write("wActiveRoom", room)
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

    def text_pixels(top, camera_x, camera_y):
        bank, palette_at = labels["w2TilesetBgPalettes"]
        memory[0xff68] = 0x80
        for value in memory[bank, palette_at:palette_at + 64]:
            memory[0xff69] = value
        memory[0xff42] = camera_y
        memory[0xff43] = camera_x
        memory[0xff40] = 0x81  # LCD on, signed BG tile mode, no separate HUD
        emulator.tick(3, True)
        return emulator.screen.ndarray[top:top + HEIGHT, LEFT:LEFT + WIDTH, :3].tobytes()

    def load():
        run(("loadPaletteHeader", 0x0f), ("loadScreenMusicAndSetRoomPack", 0),
            ("loadTilesetData", 0), ("loadTilesetGraphics", 0), ("loadDungeonLayout", 0),
            ("loadTilesetAndRoomLayout", 0), ("loadRoomCollisions", 0),
            ("generateVramTilesWithRoomChanges", 0), ("initializeRoomBoundaryAndLoadAnimations", 0),
            ("initializeRoom", 0), boot=True)
        write("wDisabledObjects", 0)

    def offer(x, y, facing, keys):
        memory[1, LINK + 8] = facing
        memory[1, LINK + 11] = y
        memory[1, LINK + 13] = x
        write("wGameKeysJustPressed", keys)
        write("wKeysJustPressed", 0)
        run(("linkInteractWithAButtonSensitiveObjects", 0), ("updateInteractions", 0))
        return memory[labels["wTextIsActive"][1]] != 0

    def title_interaction(mode):
        memory[1, LINK] = 1
        memory[1, LINK + 8] = 0
        memory[1, LINK + 11] = 0xb0
        memory[1, LINK + 13] = 0x78
        memory[1, LINK + 0x26:LINK + 0x28] = [6, 6]
        write("wScrollMode", mode)
        run(("updateInteractions", 0))
        for y in range(0xaf, 0x94, -1):
            memory[1, LINK + 11] = y
            write("wScrollMode", 0)
            run(("updateInteractions", 0))
            if memory[labels["wTextIsActive"][1]]:
                return y
        return None

    try:
        emulator.set_emulation_speed(0)
        load()
        if dungeon_title:
            snapshot = BytesIO()
            emulator.save_state(snapshot)
            if title_interaction(8) is not None:
                raise RuntimeError("The dungeon title retriggered on an ordinary scroll.")
            snapshot.seek(0)
            emulator.load_state(snapshot)
            if title_interaction(2) != 0x95:
                raise RuntimeError("The entrance title did not trigger at its native walk-in point.")
            respawn = labels["wDeathRespawnBuffer"][1]
            if bytes(memory[respawn:respawn + 6]) != bytes((4, 4, 0, 0, 0x95, 0x78)):
                raise RuntimeError("The dungeon title did not set the native death respawn.")
            for slot in range(0xd240, 0xe000, 0x100):
                if memory[1, slot] and bytes(memory[1, slot + 1:slot + 3]) == bytes((0x12, 0)):
                    raise RuntimeError("The native entrance title survived after firing.")
            print("Native dungeon title at x=$78 y=$95; scroll re-entry does not retrigger.")
        else:
            for _ in range(4):
                run(("refreshLoadedTreeGfx", 0), ("updateInteractions", 0))
            write("wScrollMode", 1)
            for x, y, direction, keys in ((80, 82, 0, 1), (80, 66, 0, 1), (72, 74, 0, 1),
                                           (88, 74, 0, 1), (80, 74, 2, 1), (80, 74, 0, 0)):
                if offer(x, y, direction, keys):
                    raise RuntimeError("The native NPC accepted an ineligible interaction.")
            if not offer(80, 74, 0, 1):
                raise RuntimeError("The native NPC did not accept the centered A press.")
            if memory[labels["wMakuMapTextPresent"][1]] != 3:
                raise RuntimeError("The native Maku Tree did not update its map advice byte.")
        if (memory[labels["wTextIndexH"][1]], memory[labels["wTextIndexL"][1]]) != (text_high, text_low):
            raise RuntimeError("The native interaction selected a different text.")

        run(("resetCamera", 0), ("loadCommonGraphics", 0), ("initTextbox", 0))
        vram = labels["w7TextboxVramPos"][1]
        state_address = labels["w7TextDisplayState"][1]
        address = int.from_bytes(bytes(memory[7, vram:vram + 2]), "little")
        camera_x = memory[labels["hCameraX"][1]]
        camera_y = memory[labels["hCameraY"][1]]
        top = (((address - 0x9800) // 32) * 8 - camera_y) & 255
        if top != (8 if dungeon_title else 80):
            raise RuntimeError(f"The native textbox began at unexpected field pixel {top}.")

        # Sample settled VRAM publications. A dry run with immediate page
        # input gives the source's reveal and scroll sequence; waiting
        # records tell the runtime where the native sequence pauses.
        frames = []
        timeline = []
        for tick in range(500):
            before = memory[7, state_address]
            write("wKeysJustPressed", 1 if before in (5, 15) else 0)
            if before == 16:
                # The full wrapper resumes the emulator's thread scheduler
                # on close. This fixture owns the caller's stack.
                run(("updateTextbox@standardTextState10", 0))
                if memory[labels["wTextIsActive"][1]]:
                    raise RuntimeError("The native textbox did not close.")
                break
            run(("updateTextbox", 0))
            state = memory[7, state_address]
            pixels = text_pixels(top, camera_x, camera_y)
            if pixels not in frames:
                frames.append(pixels)
            index = frames.index(pixels)
            gate = 1 if state == 5 else 2 if state == 15 else 0
            arrow = 0xffff
            if gate == 1:
                checkpoint = BytesIO()
                emulator.save_state(checkpoint)
                write("wKeysJustPressed", 0)
                write("wFrameCounter", 0)
                # The native gate first clears, then draws the red arrow
                # on successive 16-frame boundaries.
                run(("updateTextbox", 0), ("updateTextbox", 0))
                alternate = text_pixels(top, camera_x, camera_y)
                if alternate not in frames:
                    frames.append(alternate)
                arrow = frames.index(alternate)
                checkpoint.seek(0)
                emulator.load_state(checkpoint)
            timeline.append((index, gate, arrow))
        else:
            raise RuntimeError("The native advice sequence did not finish.")
        print(f"Native Maku text ${text_high - 4:02x}{text_low:02x}: {len(timeline)} ticks, {len(frames)} images; gates " +
              str([tick for tick, (_, gate, _) in enumerate(timeline) if gate]))
        print("Native timeline SHA-256:", sha256(b"".join(struct.pack("<HB", *row[:2]) for row in timeline)).hexdigest())
        print("Native textbox RGB SHA-256:", sha256(b"".join(frames)).hexdigest())
        header = b"ORDG" + bytes((2, LEFT, top, WIDTH, HEIGHT, text_low))
        return header + struct.pack("<HH", len(timeline), len(frames)) + zlib.compress(
            b"".join(struct.pack("<HBH", *row) for row in timeline) + b"".join(frames))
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
        args.output.mkdir(parents=True, exist_ok=True)
        for dungeon_title, name in ((False, "ages-maku-advice"), (True, "ages-maku-title")):
            pack = capture(rom, symbols, dungeon_title)
            temporary = args.output / (name + ".tmp")
            temporary.write_bytes(pack)
            temporary.replace(args.output / (name + ".ordg"))


if __name__ == "__main__":
    main()
