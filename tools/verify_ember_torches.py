"""Trace an ordinary Ember Seed Satchel throw in each original game."""

import argparse
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS
import native_sound_queue
from native_sprite_capture import capture_sprite
from verify_dungeon_treasure import load_room

FIXTURES = {"ages": (0x05a8, 0x56, 8), "seasons": (0x0461, 0x3c, 8)}
GAME_ID = {"ages": 1, "seasons": 2}


def verify(game, rom, outcome, art=None, rows=False):
    room, tile, lit_tick = FIXTURES[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        memory = native.memory
        native.run("updateInteractions")
        native.run("updateParts")
        native.run("updateParts")
        torch, = [slot for slot in range(0xd0c0, 0xe000, 0x100) if memory[1, slot]
                  and bytes(memory[1, slot+1:slot+3]) == b"\x06\0"
                  and (memory[1, slot+11] & 0xf0 | memory[1, slot+13] >> 4) == tile]
        x, y = memory[1, torch+13], memory[1, torch+11]
        layout = native.labels["wRoomLayout"][1] + tile
        assert memory[layout] == 8
        for label, value in (("wInventoryA", 0x19), ("wSeedSatchelLevel", 1),
                             ("wNumEmberSeeds", 2), ("wSatchelSelectedSeeds", 0)):
            native.write(label, value)
        for offset, value in ((0, 1), (4, 1), (8, 2 if outcome == "miss" else 0), (11, y+16), (13, x),
                              (0x24, 0x80), (0x26, 6), (0x27, 6), (0x29, 1)):
            memory[1, 0xd000+offset] = value
        native.run("animateLinkStanding")

        trace = bytearray()
        pictures = []
        for tick in range(1, (lit_tick + 1 if outcome == "hit" else 11)):
            native_sound_queue.reset(native)
            press = int(tick == 1 and outcome != "idle")
            for label, value in (("wFrameCounter", tick-1), ("wKeysPressed", press), ("wGameKeysJustPressed", press)):
                native.write(label, value)
            for label in ("updateSpecialObjects", "updateInteractions", "updateItems", "updateParts",
                          "loadLinkAndCompanionAnimationFrame", "updateItemsPost",
                          "checkEnemyAndPartCollisionsIfTextInactive"):
                native.run(label)
            seed = 0xd700
            active = memory[1, seed] != 0 and memory[1, seed+1] == 0x20
            state = bytes(memory[1, seed+offset] for offset in (4, 10, 11, 12, 13, 14, 15)) if active else bytes(7)
            expected_lit = outcome == "hit" and tick >= lit_tick
            sounds = native_sound_queue.commands(native)
            expected_sounds = b"\x72\x72" if expected_lit else b"\x52\x72" if outcome == "miss" and tick == 9 else b""
            assert sounds == expected_sounds, (game, tick, sounds)
            lit, seeds = native.read("wNumTorchesLit"), native.read("wNumEmberSeeds")
            assert (memory[layout], lit, seeds) == (9 if expected_lit else 8, int(expected_lit), 2 if outcome == "idle" else 1)
            trace.extend(state + bytes((memory[layout], lit, seeds)))
            if rows:
                print(tick, state.hex(), memory[layout], lit, seeds, bytes(memory[1, 0xd00a:0xd00e]).hex())
            if art is not None and outcome == "hit" and tick in (1, lit_tick):
                pictures.append(capture_sprite(native, seed))
        print(f"{game} ${room:04x} {outcome}: {len(trace)//10} updates SHA256={sha256(trace).hexdigest()}")
        if pictures:
            art.mkdir(parents=True, exist_ok=True)
            out = art / f"{game}-ember-satchel.orse"
            temporary = out.with_suffix(".tmp")
            temporary.write_bytes(b"ORSE\x01" + bytes((GAME_ID[game],)) + b"".join(pictures))
            temporary.replace(out)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    parser.add_argument("--rows", action="store_true")
    args = parser.parse_args()
    for outcome in ("hit", "miss", "idle"):
        verify(args.game, args.rom, outcome, art=args.art_directory, rows=args.rows)
