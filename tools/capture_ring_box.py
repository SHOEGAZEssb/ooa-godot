"""Generate native ring box graphics and Vasu's first-visit dialog from the US ROM."""

import argparse
from pathlib import Path
from io import BytesIO

from capture_treasure_presentation import capture_choice_options, capture_textbox
from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprites
from verify_dungeon_map import sprite
from verify_dungeon_treasure import load_room
from verify_ring_appraisal import ROOMS, first_visit


def capture(game, rom, directory, *, chrome_only=False, gifts_only=False):
    def save(name, contents):
        target = directory / f"{game}-{name}"
        temp = target.with_suffix(".tmp")
        temp.write_bytes(contents)
        temp.replace(target)

    def text(native, index, mode=0):
        native.write("wTextboxPosition", 4 if mode == 2 else 2)
        native.write("wTextboxFlags", 9 if mode else 8)
        native.emulator.register_file.B = index >> 8
        native.emulator.register_file.C = index & 255
        native.run("showText")

    def snapshot(native):
        state = BytesIO()
        native.emulator.save_state(state)
        return state

    def restore(native, state):
        state.seek(0)
        native.emulator.load_state(state)

    if not chrome_only:
        with NativeLookup(game, rom, PINS[game]) as native:
            gifts = bytearray()

            def held(capture, text_index):
                state = snapshot(capture)
                item, = (slot for slot in range(0xd040, 0xe000, 0x100)
                         if capture.memory[1, slot] and capture.memory[1, slot + 1] == 0x60)
                capture.run("updateInteractions")
                capture.run("linkState04")
                capture.run("loadLinkAndCompanionAnimationFrame")
                art = capture_sprites(capture, (0xd000, item), size=48)
                gifts.extend(bytes((text_index,)) + art)
                restore(capture, state)

            first_visit(native, game, held)
            save("ring-gifts.orrg", b"ORRG\x01" + gifts)
        if gifts_only:
            with NativeLookup(game, rom, PINS[game]) as native:
                load_room(native, game, ROOMS[game])
                text(native, 0x0054)
                save("ring-npc-0454.ordg", capture_textbox(native, 0x0054))
            return

    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, ROOMS[game])
        room = snapshot(native)
        for index in () if chrome_only else (0x3000, 0x303a, 0x303b, 0x0057, 0x303f, 0x0054, 0x3033, 0x3013, 0x3038):
            restore(native, room)
            text(native, index)
            key = f"ring-npc-{(index + 0x400 if index < 0x100 else index):04x}"
            if index in (0x3000, 0x303a):
                intro, options = capture_choice_options(native, index, ((), (0x10,)))
                save(key + ".ordg", intro)
                save(key + ".orcp", b"ORCP\x01" + options)
            else:
                save(key + ".ordg", capture_textbox(native, index))

        if not chrome_only:
            restore(native, room)
            native.write("wRingMenu_mode", 0)
            native.write("wMenuActiveState", 0)
            native.run("runRingMenu")
            menu = snapshot(native)
            text(native, 0x3011, 1)
            intro, options = capture_choice_options(native, 0x3011, ((), (0x10,)), field_height=144)
            save("ring-free.ordg", intro)
            save("ring-free.orcp", b"ORCP\x01" + options)
            restore(native, menu)
            text(native, 0x3012, 1)
            save("ring-text-3012.ordg", capture_textbox(native, 0x3012, field_height=144))

        restore(native, room)
        memory = native.memory
        at = native.labels["wRingBoxContents"][1]
        memory[at:at + 5] = [0xff] * 5
        collected = native.labels["wRingsObtained"][1]
        memory[collected:collected + 8] = [0] * 8
        native.write("wRingMenu_mode", 1)
        shell = bytearray()
        for level in range(1, 4):
            native.write("wRingBoxLevel", level)
            native.write("wMenuActiveState", 0)
            native.run("runRingMenu")
            picture = list_picture(native)
            # Original blank-text state erases the stale glyph tiles left by mode admission.
            picture[88:136, 8:152] = picture[120, 80]
            shell += picture.tobytes()

        tilemap = native.labels["w4TileMap"][1]
        glyphs = bytearray()
        for number in range(10):
            memory[4, tilemap + 0x105] = 0x10 + number
            native.run("ringMenu_copyTilemapToVram")
            glyphs += list_picture(native)[80:88, 40:48].tobytes()
        cursor = sprite(native, 0x0e, 3, 1)
        carried = sprite(native, 0xee, 5, 1)
        save("ring-list.orbl", b"ORBL\x01" + bytes((1 if game == "ages" else 2,)) + shell +
             glyphs + cursor + carried)

        if chrome_only:
            return

        # The list composes the original name and description in a common text.
        list_state = snapshot(native)
        for ring in range(64):
            restore(native, list_state)
            substitutions = native.labels["wTextSubstitutions"][1]
            memory[substitutions + 2:substitutions + 4] = [0x40 + ring, 0x80 + ring]
            text(native, 0x30c1, 2)
            save(f"ring-list-{ring:02x}.ordg", capture_textbox(native, 0x30c1, field_height=144))


def list_picture(native):
    """Composite the original list split into its four LCD scanline regions."""
    memory = native.memory
    bank, palette = native.labels["w2TilesetBgPalettes"]
    memory[0xff68] = 0x80
    for value in memory[bank, palette:palette + 64]:
        memory[0xff69] = value

    def frame(regs):
        for addr, value in zip((0xff42, 0xff43, 0xff4a, 0xff4b, 0xff40), regs):
            memory[addr] = value
        native.emulator.tick(3, True)
        return native.emulator.screen.ndarray[:, :, :3].copy()

    image = frame((0xf0, 0, 16, 7, 0xb5))
    below_box = frame((0xf0, 0, 16, 0xc7, 0xf5))
    text = frame((0xf0, 0, 16, 0xc7, 0x85))
    bottom = frame((0x80, 0, 0xc7, 0xc7, 0x85))
    image[32:72] = below_box[32:72]
    image[72:136] = text[72:136]
    image[136:] = bottom[136:]
    return image


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--chrome-only", action="store_true", help=argparse.SUPPRESS)
    parser.add_argument("--gifts-only", action="store_true", help=argparse.SUPPRESS)
    args = parser.parse_args()
    args.directory.mkdir(parents=True, exist_ok=True)
    capture(args.game, args.rom, args.directory, chrome_only=args.chrome_only, gifts_only=args.gifts_only)
