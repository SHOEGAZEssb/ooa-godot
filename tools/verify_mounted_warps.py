"""Extract and replay the native mounted waterfall cave round trips."""

import argparse
from io import BytesIO
from pathlib import Path
import struct

from native_lookup import NativeLookup, PINS
from capture_tileset_atlas import atlas_key, read_packs, store
from verify_ages_depth import FADE_OFFSET
from verify_companion_riding import write
from verify_dungeon_treasure import load_room
from verify_flipper_acquisition import place_link

FIELDS = ("wWarpDestGroup", "wWarpDestRoom", "wWarpDestPos", "wWarpTransition", "wWarpTransition2")


def rom_bytes(native, label, length):
    bank, pointer = native.labels[label]
    start = bank * 0x4000 + pointer - 0x4000
    return native.rom[start:start+length]


def import_ages_companion_tilesets(rom, directory):
    rows = bytearray(b"ORCX\x01")
    with NativeLookup("ages", rom, PINS["ages"]) as native:
        native.run("getChestData")
        for room in range(256):
            native.write("wActiveGroup", 0)
            native.write("wActiveRoom", room)
            native.run("loadScreenMusicAndSetRoomPack")
            if native.read("wLoadingRoomPack") != 0x7f:
                continue
            for companion in (0x0b, 0x0c, 0x0d):
                key, art, profile, collisions, context = read_packs(native, "ages", 0, room, 0, companion)
                store(directory / f"ages-atlas-{atlas_key(key, context)}.orta", art)
                store(directory / f"ages-metatiles-{profile.hex()}.ormt", collisions)
                dungeon = native.read("wDungeonIndex") & 15
                rows.extend(bytes((room, companion, profile[1] << 4 | dungeon)) +
                            key[:5] + bytes((native.read("wTilesetLayoutGroup"),)) + key[5:])
    assert len(rows) > 5
    write(directory / "ages-companion-tilesets.orcx", rows)


def mount(native, x, y):
    native.run("setLinkID", argument=9)
    native.memory[1, native.labels["w1Link.state"][1]] = 0
    for field, value in (("enabled", 3), ("id", 12), ("state", 5), ("direction", 0), ("angle", 0xff),
                         ("visible", 0x81), ("collisionType", 0x80), ("collisionRadiusY", 6),
                         ("collisionRadiusX", 6), ("yh", y), ("xh", x), ("var3c", 0xff)):
        native.memory[1, native.labels["w1Companion." + field][1]] = value
    native.write("wLinkObjectIndex", 0xd1)
    native.run("setCameraFocusedObjectToLink")
    native.run("specialObjectSetAnimation", object_page=0xd1, argument=0)


def verify(game, rom, directory):
    ages = game == "ages"
    game_id = 1 if ages else 2
    source, cave, x, y = (0x0037, 0x05b8, 0x18, 0x2c) if ages else (0x002e, 0x05bc, 0x20, 0x73)
    with NativeLookup(game, rom, PINS[game]) as native:
        # Each row: interaction subtype, trigger kind, Y/X radii (or minimum Y), group, room, landing.
        if ages:
            a = rom_bytes(native, "interactionCode1f@subid1State2@warpDestVariables", 5)
            b = rom_bytes(native, "interactionCode1f@subid2@warpDestVariables", 5)
            assert a[3:] == bytes((0x93, 3)) and b[3:] == bytes((0x22, 3))
            rules = bytes((1, 0, 8, 16, a[0], a[1], a[3], 2, 1, 0xa8, 0, b[0], b[1], b[3]))
        else:
            table = rom_bytes(native, "specialWarp_subid4@table_51e5", 24)
            rules = b"".join(bytes((index+2, 0 if index < 3 else 2, 0x0a, row[3], *row[:3]))
                             for index in range(6) if (row := table[index*4:index*4+4]))

        native.write("wAnimalCompanion", 12)
        if ages:
            native.write("wRoomStateModifier", 1)
        load_room(native, game, source)
        for label, value in (("wScreenTransitionState", 2), ("wDimitriState", 0xa3 if ages else 0xa4),
                             ("wAnimalCompanion", 12), ("wEssencesObtained", 7), ("wCompanionTutorialTextShown", 0xff)):
            native.write(label, value)
        if ages:
            native.write("wcc05", 0xff)  # keeps ordinary interaction admission enabled on the subsequent room load
        # A player overlapping the native gate on foot never changes its destination.
        before = BytesIO()
        native.emulator.save_state(before)
        native.write("wWarpDestGroup", 0xff)
        gate_y = 0x18 if ages else 0x58
        place_link(native, 0x20, gate_y + 24)
        native.run("updateInteractions")
        place_link(native, 0x20, gate_y)
        native.run("updateInteractions")
        assert native.read("wWarpDestGroup") == 0xff
        before.seek(0)
        native.emulator.load_state(before)
        place_link(native, x, y)
        mount(native, x, y)
        rows = bytearray()
        previous = 0
        frame = 0
        companion = native.labels["w1Companion"][1]
        visible_room = source
        visible_vram = None
        crossed_return_edge = False

        def record(pad, phase=0, white=0):
            logical_room = native.read("wActiveGroup") << 8 | native.read("wActiveRoom")
            if logical_room != visible_room:
                # The Seasons return intercepts an attempted south scroll before its staged
                # room's graphics reach VRAM. The source cave is still what the player sees.
                assert not ages and visible_room == cave and logical_room == cave + 0x10
                assert b"".join(bytes(native.memory[bank, 0x9800:0x9fff]) for bank in (0, 1)) == visible_vram
            rows.extend(struct.pack("<BHBB", pad, visible_room, phase, white))
            rows.extend(bytes(native.memory[1, companion+10:companion+14]))
            rows.extend(bytes((native.memory[1, companion+8], bool(native.memory[1, companion+0x38]))))
            assert native.read("wLinkObjectIndex") == 0xd1

        def step(pad):
            nonlocal previous, frame
            frame += 1
            native.write("wFrameCounter", frame & 255)
            native.write("wKeysPressed", pad)
            native.write("wKeysJustPressed", pad & ~previous)
            previous = pad
            native.run("cutscene01")
            native.write("hVBlankFunctionQueueTail", 0)
            return native.read("wWarpDestGroup") != 0xff

        for leg, expected_room, button in ((0, cave, 0x40), (1, source, 0x80)):
            native.write("wWarpDestGroup", 0xff)
            for age in range(1, 100):
                pad = button if age >= 4 else 0
                pending = step(pad)
                crossed_return_edge |= native.read("wActiveRoom") == (cave & 255) + 0x10
                record(pad, int(pending))
                if pending:
                    break
            else:
                raise RuntimeError(f"{game}: did not reach native mounted cave gate")
            group, room, tile, _, _ = (native.read(label) for label in FIELDS)
            assert (group & 7) << 8 | room == expected_room
            assert age == ((38, 20) if ages else (58, 23))[leg], (game, leg, age)
            for shade in range(1, 33):
                native.run("paletteFadeHandler", ram_bank=2)
                if shade == 32:
                    assert native.read("wPaletteThread_mode") == 0
                    native.run("cutscene04")
                    visible_room = expected_room
                    visible_vram = b"".join(bytes(native.memory[bank, 0x9800:0x9fff]) for bank in (0, 1))
                else:
                    assert native.memory[FADE_OFFSET] == shade
                record(0, 1, min(shade, 31))
            assert native.read("wActiveGroup") << 8 | native.read("wActiveRoom") == expected_room
            assert native.memory[1, companion+11] == (tile & 0xf0) + 8
            assert native.memory[1, companion+13] == (tile & 15) * 16 + 8
            for age in range(1, 34):
                native.run("paletteFadeHandler", ram_bank=2)
                assert native.memory[FADE_OFFSET] == max(0, 32 - age)
                record(0, int(age != 33), max(0, 32 - age))
            assert not native.read("wPaletteThread_mode")
        assert crossed_return_edge != ages
        native.write("wWarpDestGroup", 0xff)
        for _ in range(6):
            assert not step(0)
            record(0)
        write(directory / f"{game}-mounted-warp-rules.ormw", b"ORMW\x01" + bytes((game_id,)) + rules)
        write(directory / f"{game}-mounted-warp.orcw", b"ORCW\x01" +
              struct.pack("<BHBBH", game_id, source, x, y, len(rows)//11) + rows)
        print(f"{game}: native mounted waterfall round trip matches {len(rows)//11} original updates")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("directory", type=Path)
    args = parser.parse_args()
    args.directory.mkdir(parents=True, exist_ok=True)
    if args.game == "ages":
        import_ages_companion_tilesets(args.rom, args.directory)
    verify(args.game, args.rom, args.directory)
