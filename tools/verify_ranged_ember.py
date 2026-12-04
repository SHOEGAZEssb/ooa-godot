"""Record original ranged Ember flight, wall impact, and torch ignition."""

import argparse
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS
import native_sound_queue
from verify_dungeon_treasure import load_room

CASES = {
    # Room, torch, facing, update count, first ignition.
    "ages": ((0x05a8, 0x56, 0, 10, 9), (0x05a8, 0x56, 2, 37, 36)),
    "seasons": ((0x0464, 0x34, 1, 15, 9), (0x0464, 0x34, 3, 64, None)),
}


def verify(game, rom, case, rows):
    room, target, facing, updates, ignition = case
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        memory = native.memory
        native.run("updateInteractions")
        native.run("updateParts")
        native.run("updateParts")
        torch, = [slot for slot in range(0xd0c0, 0xe000, 0x100) if memory[1, slot]
                  and bytes(memory[1, slot+1:slot+3]) == b"\x06\0"
                  and (memory[1, slot+11] & 0xf0 | memory[1, slot+13] >> 4) == target]
        x, y = memory[1, torch+13], memory[1, torch+11]
        tile = native.labels["wRoomLayout"][1] + target
        ages = game == "ages"
        if not ages:
            x, y = x - 32, y - 32  # start on ordinary floor west of this torch
        for label, value in (("wInventoryA", 0x0f if ages else 0x13),
                             ("wNumEmberSeeds", 2), ("wShooterSelectedSeeds", 0)):
            native.write(label, value)
        if not ages:
            native.write("wSlingshotLevel", 1)
        for offset, value in ((0, 1), (4, 1), (8, facing), (11, y+32), (13, x),
                              (0x24, 0x80), (0x26, 6), (0x27, 6), (0x29, 1)):
            memory[1, 0xd000+offset] = value
        native.run("animateLinkStanding")

        trace = bytearray()
        for tick in range(1, updates + 1):
            for label, value in (("wFrameCounter", tick-1), ("wKeysPressed", int(tick <= 3)),
                                 ("wGameKeysJustPressed", int(tick == 1))):
                native.write(label, value)
            native_sound_queue.reset(native)
            for label in ("updateSpecialObjects", "updateInteractions", "updateItems", "updateParts",
                          "loadLinkAndCompanionAnimationFrame", "updateItemsPost",
                          "checkEnemyAndPartCollisionsIfTextInactive"):
                native.run(label)
            flames = native_sound_queue.commands(native).count(0x72)
            assert flames == (2 if tick == ignition else 1 if not ages and ignition is None and tick == 4 else 0), (game, facing, tick, flames)
            seed = 0xd700
            active = memory[1, seed] != 0 and memory[1, seed+1] == 0x20
            state = bytes(memory[1, seed+offset] for offset in (4, 9, 10, 11, 12, 13, 14, 15)) if active else bytes(8)
            lit = ignition is not None and tick >= ignition
            assert (memory[tile], native.read("wNumTorchesLit"), native.read("wNumEmberSeeds")) == (
                9 if lit else 8, int(lit), 2 if ages and tick < 4 else 1), (game, room, tick)
            trace.extend(state + bytes((memory[tile], lit)))
            if rows:
                print(tick, state.hex(), memory[tile], int(lit))
        print(f"{game} ${room:04x} facing={facing}: {updates} updates SHA256={sha256(trace).hexdigest()}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--rows", action="store_true")
    args = parser.parse_args()
    for case in CASES[args.game]:
        verify(args.game, args.rom, case, args.rows)
