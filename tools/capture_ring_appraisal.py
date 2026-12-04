"""Generate native ring appraisal graphics and dialog directly from the pinned US ROMs."""

import argparse
from pathlib import Path
from io import BytesIO

from capture_treasure_presentation import capture_choice_options, capture_textbox, capture_textbox_stills
from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprites
from verify_dungeon_map import sprite
from verify_dungeon_treasure import load_room
from verify_equipment_menu import picture
from verify_ring_appraisal import ROOMS


def capture(game, rom, directory):
    def save(name, contents):
        target = directory / f"{game}-{name}"
        temporary = target.with_suffix(".tmp")
        temporary.write_bytes(contents)
        temporary.replace(target)

    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, ROOMS[game])
        for _ in range(3):
            native.run("updateAllObjects")
        cast = []
        for subtype in (0, 1, 6):
            slot, = (at for at in range(0xd040, 0xe000, 0x100) if native.memory[1, at]
                     and native.memory[1, at + 1:at + 3] == [0x89, subtype])
            cast.append(capture_sprites(native, (slot,), size=48))

        pouch = native.labels["wUnappraisedRings"][1]
        native.memory[pouch:pouch + 64] = [0xff] * 64
        native.write("wRingMenu_mode", 0)
        native.write("wMenuActiveState", 0)
        native.run("runRingMenu")
        menu_state = BytesIO()
        native.emulator.save_state(menu_state)

        shell = picture(native).tobytes()
        portraits = bytearray()
        for start in range(0, 65, 16):
            kinds = list(range(start, min(start + 16, 65)))
            native.memory[pouch:pouch + 64] = kinds + [0xff] * (64 - len(kinds))
            native.write("wMenuActiveState", 0)
            native.run("runRingMenu")
            rendered = picture(native)
            for index in range(len(kinds)):
                x, y = 16 + 16 * (index % 8), 32 + 24 * (index // 8)
                tile = rendered[y:y + 16, x:x + 16].tobytes()
                assert len(tile) == 16 * 16 * 3 and len(set(tile)) > 3, (game, kinds[index])
                portraits += tile

        digits = bytearray()
        cursor = sprite(native, 0x0e, 2, 1)
        arrow = sprite(native, 8, 4, 1)
        tilemap = native.labels["w4TileMap"][1]
        for numeral in range(1, 5):
            native.memory[4, tilemap + 0x10f] = 0x10 + numeral
            rendered = picture(native)
            digits += rendered[80:88, 120:128].tobytes()
        save("ring-appraisal.orve", b"ORVE\x01" + bytes((1 if game == "ages" else 2,)) + shell +
             portraits + digits + cursor + arrow + b"".join(cast))

        for low in (2, 4, 5, 6, 7, 0x17, 0x3c, *range(0x80, 0xc0)):
            menu_state.seek(0)
            native.emulator.load_state(menu_state)
            native.write("wTextboxPosition", 2)
            native.write("wTextboxFlags", 9)
            native.emulator.register_file.B = 0x30
            native.emulator.register_file.C = low
            native.run("showText")
            if low == 4:
                data = capture_textbox_stills(native, 0x3004, field_height=144)
                save("ring-select.rgb", data)
            elif low == 5:
                first, choices = capture_choice_options(native, 0x3005, ((), (0x10,)), field_height=144)
                save("ring-fee.ordg", first)
                save("ring-fee.orcp", b"ORCP\x01" + choices)
            else:
                save(f"ring-text-30{low:02x}.ordg", capture_box(native, 0x3000 + low))

        for ring in range(64):
            menu_state.seek(0)
            native.emulator.load_state(menu_state)
            native.write("wTextboxPosition", 2)
            native.write("wTextboxFlags", 9)
            native.memory[native.labels["wTextSubstitutions"][1] + 2] = 0x40 + ring
            native.emulator.register_file.B = 0x30
            native.emulator.register_file.C = 0x1c
            native.run("showText")
            save(f"ring-name-{ring:02x}.ordg", capture_box(native, 0x301c))

        for low in (3, 8, 0x14, 0x15):
            load_room(native, game, ROOMS[game])
            native.write("wTextboxPosition", 2)
            native.write("wTextboxFlags", 8)
            native.emulator.register_file.B = 0x30
            native.emulator.register_file.C = low
            native.run("showText")
            if low == 3:
                first, choices = capture_choice_options(native, 0x3003, ((), (0x10,), (0x80,)))
                save("ring-welcome.ordg", first)
                save("ring-welcome.ortc", b"ORTC\x01" + choices)
            else:
                save(f"ring-npc-30{low:02x}.ordg", capture_box(native, 0x3000 + low, field_height=128))


def capture_box(native, text, *, field_height=144):
    # The menu keeps the bottom 40 pixels; ordinary talk uses the room field.
    return capture_textbox(native, text, field_height=field_height)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("directory", type=Path)
    args = parser.parse_args()
    args.directory.mkdir(parents=True, exist_ok=True)
    capture(args.game, args.rom, args.directory)
