"""Verify default overworld visitation masking and cursor movement in both games."""
import argparse
from io import BytesIO
from pathlib import Path

from native_lookup import NativeLookup, PINS
from verify_dungeon_map import sprite
from verify_dungeon_treasure import load_room
from verify_equipment_menu import picture

CASES = {"ages": (0x0055, 14, 3, 2), "seasons": (0x001f, 16, 2, 1)}
INPUTS = (0x10, 0x10, 0x40, 0x20, 0x80)
CURSORS = {"ages": (0x56, 0x57, 0x47, 0x46, 0x56), "seasons": (0x10, 0x11, 0x01, 0x00, 0x10)}


def verify(game, rom, directory):
    room, width, left, top = CASES[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        read, write, memory = native.read, native.write, native.memory
        write("wMinimapGroup", 0)
        write("wMinimapRoom", room)
        flags = native.labels["wGroup0RoomFlags"][1]
        write("wMenuActiveState", 0)
        base = BytesIO()
        native.emulator.save_state(base)

        def move(direction):
            write("wKeysPressed", direction)
            write("wKeysJustPressed", direction)
            write("wPaletteThread_mode", 0)
            native.run("runMapMenu")

        def fetch(visited):
            base.seek(0)
            native.emulator.load_state(base)
            memory[flags:flags + 256] = [0x10 if visited else 0] * 256
            if game == "seasons" and visited:
                # The native sword-upgrade icon reads a Subrosia visitation flag.
                subrosia = native.labels["wGroup1RoomFlags"][1]
                memory[subrosia + 0x0b] = 0x10
            native.run("mapMenu_state0")

        memory[flags + room] = 0x10
        native.run("mapMenu_state0")
        assert read("wMapMenu.mode") == 0 and read("wMapMenu.cursorIndex") == room
        at = native.labels["w4TileMap"][1] + top * 32 + left
        actual = [r * 16 + c for r in range(width) for c in range(width) if memory[4, at + r * 32 + c] != 4]
        assert actual == [room], actual
        for direction, cursor in zip(INPUTS, CURSORS[game], strict=True):
            move(direction)
            assert read("wMapMenu.cursorIndex") == cursor
        write("wMapMenu.cursorIndex", 0)
        move(0x20)
        assert read("wMapMenu.cursorIndex") == width - 1
        move(0x40)
        assert read("wMapMenu.cursorIndex") == (width - 1) * 17
        if game == "seasons":
            fetch(False)
            special = at + 12 * 32 + 9
            assert memory[4, special] == 4
            memory[flags + 0xc9] = 0x10
            native.run("mapMenu_state0")
            assert memory[4, special] == 4
            memory[native.labels["wGroup1RoomFlags"][1] + 0x0b] = 0x10
            native.run("mapMenu_state0")
            assert memory[4, special] != 4
        print(f"{game}: visits reveal their original tiles; cursor wraps on the {width}×{width} map.")

        if directory is not None:
            fetch(False)
            blank = picture(native, "wGfxRegs1").tobytes()
            fetch(True)
            known = picture(native, "wGfxRegs1").tobytes()
            assert blank != known and len(set(blank)) > 2
            cursor = sprite(native, 0x88, 6, 1)
            arrow = sprite(native, 0x0e, 7, 1)
            # Compare the exact background compositing used by the preview.
            base.seek(0)
            native.emulator.load_state(base)
            x0 = max(0, min((room & 15) - 3, width - 6))
            y0 = max(0, min((room >> 4) - 2, width - 5))
            cells = [(x, y) for y in range(y0, y0 + 5) for x in range(x0, x0 + 6)]
            expected = bytearray(blank)
            for x, y in cells:
                memory[flags + y * 16 + x] = 0x10
                for row in range(8):
                    offset = ((top * 8 + y * 8 + row) * 160 + left * 8 + x * 8) * 3
                    expected[offset:offset + 24] = known[offset:offset + 24]
            native.run("mapMenu_state0")
            assert picture(native, "wGfxRegs1").tobytes() == expected
            directory.mkdir(parents=True, exist_ok=True)
            out = directory / f"{game}-ordinary-overworld.orov"
            temporary = out.with_suffix(".tmp")
            temporary.write_bytes(b"OROV\x01" + bytes((1 if game == "ages" else 2, width, left, top)) + blank + known + cursor + arrow)
            temporary.replace(out)

if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, args.art_directory)
