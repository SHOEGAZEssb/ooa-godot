"""Walk to and read original ordinary overworld signs in both Oracle games."""
import argparse
from io import BytesIO
from pathlib import Path

from capture_treasure_presentation import capture_textbox
from native_lookup import NativeLookup, PINS
from verify_dungeon_treasure import load_room

FIXTURES = {"ages": (0x002a, 0x35), "seasons": (0x004d, 0x52)}


def verify(game, rom, art_directory, all_text):
    room, tile = FIXTURES[game]
    y = (tile & 0xf0) + 8
    x = (tile & 15) * 16 + 8
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        read, write, memory = native.read, native.write, native.memory
        assert memory[native.labels["wRoomLayout"][1] + tile] == 0xf2
        collision = native.labels["wRoomCollisions"][1]
        initial = BytesIO()
        native.emulator.save_state(initial)

        def approach(sx, sy, facing, keys):
            initial.seek(0)
            native.emulator.load_state(initial)
            assert memory[collision + ((sy & 0xf0) | (sx >> 4))] == 0
            for offset, value in ((0, 1), (4, 1), (8, facing), (11, sy), (13, sx), (0x1a, 0xc1),
                                  (0x24, 0xc0), (0x26, 6), (0x27, 6), (0x29, 1)):
                memory[1, 0xd000 + offset] = value
            native.run("animateLinkStanding")
            for tick in range(12):
                write("wFrameCounter", tick)
                write("wKeysPressed", keys)
                native.run("updateSpecialObjects")
            write("wKeysPressed", 0)
            native.run("specialObjectUpdateAdjacentWallsBitset")

        def no_input():
            write("wGameKeysJustPressed", 0)
            native.run("interactWithTileBeforeLink")
            assert not read("wTextIsActive")

        def read_sign(expected):
            write("wGameKeysJustPressed", 1)
            native.run("interactWithTileBeforeLink")
            shown = read("wTextIndexH") << 8 | read("wTextIndexL")
            assert read("wTextIsActive") and shown == expected, (game, shown, expected)
            return shown

        def save_text(script_line, shown):
            opened = BytesIO()
            native.emulator.save_state(opened)
            art_directory.mkdir(parents=True, exist_ok=True)
            for speed in range(5):
                opened.seek(0)
                native.emulator.load_state(opened)
                write("wTextSpeed", speed)
                box = capture_textbox(native, shown)
                suffix = "" if speed == 2 else f"-speed-{speed}"
                target = art_directory / f"{game}-text-{script_line:04x}{suffix}.ordg"
                temporary = target.with_suffix(".tmp")
                temporary.write_bytes(box)
                temporary.replace(target)

        approach(x, y + 16, 0, 0x40)
        assert (memory[1, 0xd00d], memory[1, 0xd00b]) == (x, y + 10)
        arrived = BytesIO()
        native.emulator.save_state(arrived)
        no_input()
        shown = read_sign(0x3201)
        if art_directory is not None:
            save_text(0x2e01, shown)

        approach(x - 16, y, 1, 0x10)
        assert (memory[1, 0xd00d], memory[1, 0xd00b]) == (x - 12, y)
        shown = read_sign(0x550e)
        if art_directory is not None:
            save_text(0x510e, shown)

        # Only the lookup key changes here, to exercise the original fallback
        # on a missing entry without synthesizing a sign placement.
        arrived.seek(0)
        native.emulator.load_state(arrived)
        write("wActiveRoom", 0xfe)
        shown = read_sign(0x0d01)
        if art_directory is not None:
            save_text(0x0901, shown)
        print(f"{game} ${room:04x}: approached sign ${tile:02x} on foot from below and the side; correct, wrong-side and default text match.")

        if all_text:
            words = set()
            bank, address = native.labels["signTextGroupTable"]
            base = bank * 0x4000
            offset = base + (address & 0x3fff)
            for group in range(8):
                wire = int.from_bytes(native.rom[offset + group * 2:offset + group * 2 + 2], "little")
                cursor = base + (wire & 0x3fff)
                while native.rom[cursor]:
                    words.add(native.rom[cursor + 2])
                    cursor += 3
            for index in sorted(words - {1}):
                arrived.seek(0)
                native.emulator.load_state(arrived)
                native.emulator.register_file.B = 0x2e
                native.emulator.register_file.C = index
                native.run("showText")
                shown = read("wTextIndexH") << 8 | read("wTextIndexL")
                assert shown == (0x3200 | index)
                save_text(0x2e00 | index, shown)
            print(f"{game}: captured {len(words)} catalogued signs and both fallbacks.")



if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    parser.add_argument("--all-text", action="store_true")
    args = parser.parse_args()
    if args.all_text and args.art_directory is None:
        parser.error("--all-text requires --art-directory.")
    verify(args.game, args.rom, args.art_directory, args.all_text)
