"""Verify an ordinary Satchel Gale Seed cast and its original destination menu."""
import argparse
from hashlib import sha256
from io import BytesIO
from pathlib import Path

from capture_treasure_presentation import capture_textbox_stills
from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprites
from verify_dungeon_map import sprite
from verify_dungeon_treasure import load_room

CASES = {
    "ages": (0x55, 88, (0x13, 0x78, 0xc1), 0x34),
    "seasons": (0x1f, 120, (0x10, 0x67, 0xf8), 0x33),
}


def verify(game, rom, art_directory):
    start, x, visits, landing = CASES[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, start)
        read, write, memory = native.read, native.write, native.memory
        for label, value in (("wMinimapGroup", 0), ("wMinimapRoom", start), ("wInventoryA", 0x19),
                             ("wSeedSatchelLevel", 1), ("wNumGaleSeeds", 2), ("wSatchelSelectedSeeds", 3)):
            write(label, value)

        for room in visits:
            memory[native.labels["wGroup0RoomFlags"][1] + room] = 0x10

        for offset, value in ((0, 1), (4, 1), (8, 1), (11, 72), (13, x), (0x1a, 0xc1),
                              (0x24, 0x80), (0x26, 6), (0x27, 6), (0x29, 1)):
            memory[1, 0xd000 + offset] = value
        native.run("animateLinkStanding")
        for tick in range(6):
            write("wFrameCounter", tick)
            write("wKeysPressed", 0x10)
            native.run("updateSpecialObjects")
        assert (memory[1, 0xd00d], memory[1, 0xd00b]) == (x + 6, 72)

        trace = bytearray()
        poses = []
        for tick in range(1, 141):
            press = int(tick == 1)
            for label, value in (("wFrameCounter", tick + 6), ("wKeysPressed", press), ("wGameKeysJustPressed", press)):
                write(label, value)
            for routine in ("updateSpecialObjects", "updateInteractions", "updateItems", "updateParts",
                            "loadLinkAndCompanionAnimationFrame", "updateItemsPost", "checkEnemyAndPartCollisionsIfTextInactive"):
                native.run(routine)
            assert read("wNumGaleSeeds") == 1
            if tick < 140:
                assert not read("wOpenedMenuType") and memory[1, 0xd701] == 0x23
                phase = (1 if tick < 15 else 2 if tick == 15 else 3 if tick < 76 else 4)
                phase_fields = {1: (1, 0), 2: (2, 0), 3: (2, 1), 4: (2, 2)}
                assert tuple(memory[1, 0xd700 + field] for field in (4, 5)) == phase_fields[phase]
                trace.extend((phase, memory[1, 0xd70e], memory[1, 0xd70f]))
                if phase == 3:
                    assert memory[1, 0xd707] == 76 - tick
                if art_directory is not None and tick in (1, 16, 20, 24, 28):
                    poses.append(capture_sprites(native, (0xd700,)))
            else:
                assert read("wOpenedMenuType") == 5 and not memory[1, 0xd700]
                trace.extend((5, 0, 0x80))

        native.run("galeSeedMenu_state0")
        if art_directory is not None:
            markers = b"".join(sprite(native, 0x10 + frame * 2, 7, 1) for frame in range(4))
            art_directory.mkdir(parents=True, exist_ok=True)
            output = art_directory / f"{game}-gale-travel.orgv"
            staged = output.with_suffix(".tmp")
            symbols = "presentTreeWarps" if game == "ages" else "treeWarps"
            bank, address = native.labels[symbols]
            base = (bank - 1) * 0x4000 + address
            rooms = [room for room in native.rom[base:base + 24:3] if room]
            choices = capture_choices(native, rooms)
            staged.write_bytes(b"ORGV\x02" + bytes((1 if game == "ages" else 2,)) +
                               b"".join(poses) + markers + choices)
            staged.replace(output)
        found = [read("wMapMenu.cursorIndex")]
        for button in (0x10, 0x10, 0x10, 0x20, 0x40, 0x80):
            write("wKeysPressed", button)
            write("wKeysJustPressed", button)
            write("wPaletteThread_mode", 0)
            native.run("galeSeedMenu_state1")
            found.append(read("wMapMenu.cursorIndex"))
        assert found == [visits[0], visits[1], visits[2], visits[0], visits[2], visits[1], visits[2]]
        write("wSelectedTextOption", 1)
        native.run("galeSeedMenu_state2")
        assert read("wOpenedMenuType") == 5 and read("wMenuActiveState") == 1
        write("wSelectedTextOption", 0)
        native.run("galeSeedMenu_state2")
        assert tuple(read(key) for key in ("wWarpDestGroup", "wWarpDestRoom", "wWarpDestPos",
                                          "wWarpTransition", "wWarpTransition2")) == (0x80, visits[2], landing, 5, 3)
        write("wPaletteThread_mode", 0)
        native.run("cutscene03")
        x, y = (landing & 15) * 16 + 8, (landing >> 4) * 16 + 8
        assert (read("wActiveRoom"), read("w1Link.xh"), read("w1Link.yh")) == (visits[2], x, y)
        arrival = bytearray()
        for i in range(1, 64):
            write("wKeysPressed", 0x10)
            write("wGameKeysJustPressed", 0x10)
            native.run("updateSpecialObjects")
            fields = [read(key) for key in ("w1Link.state", "w1Link.substate", "w1Link.yh", "w1Link.z", "w1Link.zh")]
            assert read("w1Link.xh") == x and fields[2] == y - 4
            assert fields[:2] == ([10, 1] if i < 33 else [10, 2] if i < 63 else [1, 0])
            arrival.extend(fields)
        assert sha256(arrival).hexdigest() == "fa848fbf825c2410077e60979c4b796c7d8696a642c7853b8813692d98f12365"
        print(f"{game}: one seed, 140 updates, visited-only cursor, declined and confirmed destination; "
              f"cast hash={sha256(trace).hexdigest()}; 63-update arrival hash={sha256(arrival).hexdigest()}")


def capture_choices(native, rooms):
    state = BytesIO()
    native.emulator.save_state(state)
    write = native.write
    flags = native.labels["wGroup0RoomFlags"][1]

    def capture(button, text, room):
        state.seek(0)
        native.emulator.load_state(state)
        native.memory[flags + room] = 0x90
        write("wMapMenu.cursorIndex", room)
        write("wPaletteThread_mode", 0)
        write("wKeysPressed", button)
        write("wKeysJustPressed", button)
        native.run("galeSeedMenu_state1")
        assert native.read("wTextIsActive") and native.read("wTextIndexL") == (text & 255)
        return capture_textbox_stills(native, text, choice=True, field_height=144)

    retrace = capture(2, 0x0301, rooms[0])
    boxes = b"".join(bytes((room,)) + capture(1, 0x0300, room) for room in rooms)
    state.seek(0)
    native.emulator.load_state(state)
    return retrace + bytes((len(rooms),)) + boxes


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, args.art_directory)
