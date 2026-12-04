"""Measure two continuous pushes of the same native statue in both Oracle games."""

import argparse
from hashlib import sha256
from pathlib import Path
import struct

from capture_tileset_atlas import FIELDS
from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprite
from verify_dungeon_treasure import load_room
from verify_flipper_acquisition import place_link

CASES = {
    # Room, dry spawn, native button, facing, tiles, transitions, original floor.
    "ages": (0x04bc, 0x56, 0x40, 0, (0x46, 0x36, 0x26), (30, 61, 82, 113), 0xa0),
    "seasons": (0x05bc, 0x44, 0x20, 3, (0x43, 0x42, 0x41), (28, 59, 80, 111), 0xef),
}
LENGTH = 125


def verify(game, rom, directory):
    room, start, button, direction, cells, edges, original_floor = CASES[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        native.write("wScreenTransitionState", 2)
        key = bytes(native.read(field) for field in FIELDS)
        place_link(native, (start & 15) * 16 + 8, (start & 0xf0) + 8, direction=direction)
        layout, collision, block, link = (native.labels[name][1] for name in
                                          ("wRoomLayout", "wRoomCollisions", "w1ReservedInteraction1", "w1Link"))
        mem = native.memory
        rows = bytearray()
        art = None
        for frame in range(1, LENGTH + 1):
            keys = button if frame >= 4 else 0
            native.write("wFrameCounter", frame)
            native.write("wKeysPressed", keys)
            for label in ("updateSpecialObjects", "updateInteractions", "loadLinkAndCompanionAnimationFrame", "updateChangedTileQueue"):
                native.run(label)
            active = bool(mem[1, block] and mem[1, block + 1] == 0x14)
            start_first, land_first, start_second, land_second = edges
            tiles = tuple(mem[layout + cell] for cell in cells)
            assert active == (start_first <= frame < land_first or start_second <= frame < land_second)
            assert tiles == (0x2a if frame < start_first else 0xa0,
                             0x2a if land_first <= frame < start_second else original_floor,
                             0x2a if frame >= land_second else original_floor), (game, frame, tiles)
            walls = bytes(mem[collision + cell] for cell in cells)
            assert walls == bytes(15 if value == 0x2a else 0 for value in tiles), (game, frame, walls)
            actor = bytes(mem[1, block + 10:block + 14]) if active else bytes(4)
            rows.extend(bytes((keys,)) + bytes(mem[1, link + 10:link + 14]) + actor + bytes(tiles) + walls)
            if directory is not None and frame == start_first:
                art = capture_sprite(native, block)

    print(f"{game} ${room:04x}: {edges}, restores original floor ${original_floor:02x}, SHA-256={sha256(rows).hexdigest()}")
    if directory is not None:
        directory.mkdir(parents=True, exist_ok=True)
        for suffix, payload in (
            ("orqr", b"ORQR\x01" + struct.pack("<BHBBBBBB", 1 if game == "ages" else 2, room, start, direction, *cells, LENGTH) + rows),
            ("orqa", b"ORQA\x01\x2a" + key + art),
        ):
            target = directory / f"{game}-repeat-statue.{suffix}"
            temporary = target.with_suffix(".tmp")
            temporary.write_bytes(payload)
            temporary.replace(target)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    opts = parser.parse_args()
    verify(opts.game, opts.rom, opts.art_directory)
