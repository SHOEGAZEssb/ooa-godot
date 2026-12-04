"""Verify the in-game Oracle bomb item's dry-ground drop and terrain updates."""

import argparse
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS
import native_sound_queue
from native_sprite_capture import capture_sprites
from verify_dungeon_treasure import load_room

CASES = {
    # Room, dry initial cell, original and replacement metatiles to its north.
    "ages": (0x0006, 0x52, 0xc5, 0x3a),
    "seasons": (0x0024, 0x61, 0xc4, 0x04),
}


def verify(game, rom, art_directory):
    room, start, before, after = CASES[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        memory = native.memory
        tile = native.labels["wRoomLayout"][1] + start - 16
        collision = native.labels["wRoomCollisions"][1] + start - 16
        link = 0xd000
        item = 0xd700
        for field, value in (("enabled", 1), ("state", 1), ("direction", 0), ("yh", (start & 0xf0) + 8),
                             ("xh", (start & 15) * 16 + 8), ("collisionType", 0xc1), ("visible", 0x80),
                             ("collisionRadiusY", 6), ("collisionRadiusX", 6)):
            memory[1, native.labels[f"w1Link.{field}"][1]] = value
        memory[1, link + 0x29] = 1
        for name, value in (("wInventoryA", 3), ("wNumBombs", 3), ("wDisabledObjects", 0)):
            native.write(name, value)
        native.run("animateLinkStanding")

        sequence = bytearray()
        frames = {}
        trace = bytearray()
        sounds = {1: b"\x9c", 24: b"\x51", 39: b"\x52", 55: b"\x52",
                  116: b"\x6f", 118: b"\x6d"}
        for tick in range(1, 152):
            native_sound_queue.reset(native)
            keys = int(tick in (1, 24))
            for key, value in (("wFrameCounter", tick - 1), ("wKeysPressed", keys),
                               ("wKeysJustPressed", keys), ("wGameKeysJustPressed", keys)):
                native.write(key, value)
            # Isolate object and terrain timing from enemy and Link damage.
            memory[1, native.labels["w1Link.invincibilityCounter"][1]] = 30
            for label in ("updateSpecialObjects", "updateItems", "updateInteractions", "updateParts"):
                native.run(label)
            held = bool(native.read("wLinkGrabState") & 0x80)
            if held:
                native.run("updateGrabbedObjectPosition")
            for label in ("loadLinkAndCompanionAnimationFrame", "updateItemsPost", "updateChangedTileQueue"):
                native.run(label)
            assert native_sound_queue.commands(native) == sounds.get(tick, b""), (game, tick, native_sound_queue.commands(native))
            active = bool(memory[1, item] and memory[1, item + 1] == 3)
            stock = native.read("wNumBombs")
            assert (active, held, stock) == (tick < 151, tick < 24, 2), (game, tick)
            assert memory[tile] == (before if tick < 118 else after), (game, tick)
            trace.extend(bytes((memory[1, item + 4] if active else 0, held, stock, memory[tile], memory[collision])))
            trace.extend(bytes(memory[1, item + 10:item + 16]) if active else bytes(6))
            if art_directory is not None and active:
                pose = (capture_sprites(native, (item,), size=48) if memory[1, item + 0x1a] & 0x80
                        else bytes(48 * 48 * 4))
                sequence.append(frames.setdefault(pose, len(frames)))
        if art_directory is not None:
            art_directory.mkdir(parents=True, exist_ok=True)
            out = art_directory / f"{game}-oracle-bomb.orbv"
            temp = out.with_suffix(".tmp")
            temp.write_bytes(b"ORBV\x01" + bytes((1 if game == "ages" else 2, len(frames))) + sequence + b"".join(frames))
            temp.replace(out)
        print(f"{game} ${room:04x}: 151 updates SHA256={sha256(trace).hexdigest()}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, args.art_directory)
