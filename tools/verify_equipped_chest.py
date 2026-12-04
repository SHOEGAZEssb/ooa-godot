"""Trace native contextual A with an equipped sword, including the Seasons puzzle approach."""

import argparse
from pathlib import Path
import struct

from native_lookup import NativeLookup, PINS
from verify_block_water import verify as capture_water
from verify_dungeon_treasure import load_room
from verify_flipper_acquisition import place_link


def verify(game, rom, directory):
    ages = game == "ages"
    room, start_tile, facing, chest, treasure, text = ((0x0513, 0x27, 0, 0x17, 0x4a, 0x0436) if ages else
                                                       (0x05bc, 0x47, 3, 0x1c, 0x54, 0x0470))
    if ages:
        pads = [0] * 3 + [1] * 75 + [0] * 26 + [2] + [0] * 36 + [0x40] * 15 + [1] + [0] * 36
    else:
        water = directory / "seasons-block-water.orhb"
        if not water.is_file():
            capture_water(game, rom, directory)
        pads = list(water.read_bytes()[15::13][:955]) + [0x12] + [0x10] * 65 + [0x40] * 15 + [1] + [0] * 36

    rows = bytearray()
    cues = bytearray()
    previous = 0
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        for label, value in (("wScreenTransitionState", 2), ("wInventoryA", 5), ("wSwordLevel", 1),
                             ("wInventoryB", 0x17), ("wActiveRing", 0xff)):
            native.write(label, value)
        place_link(native, (start_tile & 15) * 16 + 8, (start_tile & 0xf0) + 8, direction=facing)
        layout, link, obtained = (native.labels[x][1] for x in ("wRoomLayout", "w1Link", "wObtainedTreasureFlags"))
        mem = native.memory
        mem[obtained + 0x17 // 8] |= 1 << (0x17 % 8)
        mem[obtained + 5 // 8] |= 1 << (5 % 8)
        assert mem[layout + chest] == 0xf1
        for frame, pad in enumerate(pads, 1):
            native.write("wFrameCounter", frame & 255)
            native.write("wKeysPressed", pad)
            native.write("wKeysJustPressed", pad & ~previous)
            native.write("hMusicQueueHead", 0xa0)
            native.write("hMusicQueueTail", 0xa0)
            previous = pad
            for label in ("updateSpecialObjects", "updateItems", "updateInteractions", "updateParts",
                          "loadLinkAndCompanionAnimationFrame", "updateItemsPost", "updateChangedTileQueue"):
                native.run(label)
            native.write("hVBlankFunctionQueueTail", 0)
            end = 0xc0a0 + (native.read("hMusicQueueTail") & 15)
            commands = bytes(mem[0xc0a0:end]) if end > 0xc0a0 else b""
            cues.extend(bytes((len(commands),)) + commands)
            award = bool(mem[obtained + treasure // 8] & (1 << (treasure % 8)))
            active_text = native.read("wTextIndexH") << 8 | native.read("wTextIndexL") if native.read("wTextIsActive") else 0
            rows.extend(bytes((pad,)) + bytes(mem[1, link + 10:link + 14]) +
                        bytes((mem[layout + chest], award)) + struct.pack("<H", active_text))
        assert award and active_text == text and mem[layout + chest] == 0xf0, (game, rows[-9:].hex())

    packs = (
        ("equipped-chest.orec", b"OREC\x01" + struct.pack("<BHBBBH", 1 if ages else 2, room, start_tile, facing, chest, len(pads)) + rows),
        ("equipped-chest-audio.oraq", b"ORAQ\x01" + struct.pack("<BH", 1 if ages else 2, len(pads)) + cues),
    )
    for name, pack in packs:
        file = directory / f"{game}-{name}"
        temp = file.with_suffix(".tmp")
        temp.write_bytes(pack)
        temp.replace(file)
    print(f"{game}: chest at ${room:04x} opens with sword on A, records={len(pads)}, treasure=${treasure:02x}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("directory", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, args.directory)
