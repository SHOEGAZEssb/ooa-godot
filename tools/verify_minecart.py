"""Verify original dungeon-static cart admission, boarding, and ordinary rail motion."""

import argparse
from hashlib import sha256
from io import BytesIO
from pathlib import Path

from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprites
from verify_dungeon_treasure import load_room

# Real static dungeon carts; start one tile away on an admitted floor.
CASES = {"ages": (0x0478, 4, 0x78, 0x88, 83, 0, 0, 16, 0x40),
         "seasons": (0x0415, 1, 0x78, 0x28, 67, 3, 16, 0, 0x20)}


def verify(game, rom, art_directory):
    room, dungeon, x, y, updates, facing, dx, dy, key = CASES[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        native.run("initializeDungeonStuff")
        native.run("parseStaticObjects")
        memory = native.memory
        assert native.read("wDungeonIndex") == dungeon
        cart, = (slot for slot in range(0xd040, 0xe000, 0x100) if memory[1, slot] and memory[1, slot + 1] == 0x16)
        assert bytes(memory[1, cart + offset] for offset in (13, 11)) == bytes((x, y))
        for offset, value in ((0, 1), (4, 1), (8, facing), (11, y + dy), (13, x + dx), (0x1a, 0xc1),
                              (0x24, 0xc0), (0x26, 6), (0x27, 6), (0x29, 1)):
            memory[1, 0xd000 + offset] = value
        native.run("animateLinkStanding")

        trace = bytearray()
        parked = mounted = None
        for tick in range(1, updates + 1):
            for label, value in (("wFrameCounter", tick - 1), ("wKeysPressed", key),
                                 ("wKeysJustPressed", key if tick == 1 else 0),
                                 ("wGameKeysJustPressed", key if tick == 1 else 0)):
                native.write(label, value)
            for label in ("updateSpecialObjects", "updateInteractions", "updateItems", "loadLinkAndCompanionAnimationFrame"):
                native.run(label)
            stationary = memory[1, cart + 4]
            riding = native.read("wLinkObjectIndex") == 0xd1
            if riding:
                native.run("func_410d")
            companion = 0xd100 if riding else cart
            if stationary == 3:
                companion = 0xd100
            phase = 3 if riding else 2 if stationary == 3 else 1 if stationary == 2 else 0
            assert phase == (0 if tick < 8 else 1 if tick < 34 else 2 if tick == 34 else 3), (game, tick, phase)
            player = 0xd100 if riding else 0xd000
            trace.append(phase)
            trace.extend(bytes(memory[1, player + 10:player + 16]))
            trace.append(memory[1, companion + 8])
            trace.extend(bytes(memory[1, companion + 10:companion + 14]))
            if art_directory is not None and tick == 1:
                parked = capture_sprites(native, (cart,), size=40)
            if art_directory is not None and tick == 35:
                checkpoint = BytesIO()
                native.emulator.save_state(checkpoint)
                mounted = []
                for direction in range(4):
                    checkpoint.seek(0)
                    native.emulator.load_state(checkpoint)
                    memory[1, 0xd108] = direction
                    memory[1, 0xd109] = direction * 8
                    native.run("specialObjectSetAnimation", object_page=0xd1, argument=direction)
                    native.run("func_410d")
                    native.run("loadLinkAndCompanionAnimationFrame")
                    mounted.append(capture_sprites(native, (0xd100, 0xd000), size=40, preserve_elevation=True))
                checkpoint.seek(0)
                native.emulator.load_state(checkpoint)

        print(f"{game} ${room:04x}: {updates} updates SHA256={sha256(trace).hexdigest()}")
        if art_directory is not None:
            art_directory.mkdir(parents=True, exist_ok=True)
            out = art_directory / f"{game}-minecart.ormv"
            tmp = out.with_suffix(".tmp")
            tmp.write_bytes(b"ORMV\x02" + bytes((1 if game == "ages" else 2,)) + parked + b"".join(mounted))
            tmp.replace(out)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, args.art_directory)
