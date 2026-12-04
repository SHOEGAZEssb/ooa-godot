"""Verify native dungeon pot lifting and capture its original sprite poses."""

import argparse
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprites
from verify_dungeon_treasure import load_room

CASES = {"ages": (0x0415, 0x59), "seasons": (0x0428, 0x6c)}

def verify(game, rom, rows, art_directory):
    room, target = CASES[game]
    with NativeLookup(game, rom, PINS[game]) as n:
        load_room(n, game, room)
        m = n.memory
        end = n.labels["wRoomLayout"][1] + target
        collision = n.labels["wRoomCollisions"][1] + target
        item = n.labels["w1ReservedItemC"][1]
        for field, value in (("enabled", 1), ("state", 1), ("direction", 0), ("yh", (target & 0xf0) + 18),
                            ("xh", (target & 15) * 16 + 8), ("collisionType", 0xc1), ("visible", 0x80),
                            ("collisionRadiusY", 6), ("collisionRadiusX", 6)):
            m[1, n.labels[f"w1Link.{field}"][1]] = value
        m[1, 0xd029] = 1
        for key, value in (("wDisabledObjects", 0), ("wInventoryA", 0x16), ("wBraceletLevel", 1)):
            if key in n.labels:
                n.write(key, value)
        n.run("specialObjectSetOamVariables")
        n.run("animateLinkStanding")
        previous = 0
        trace = bytearray()
        lift_pictures = []
        carry_picture = pot_picture = None
        debris_pictures = [bytes(48 * 48 * 4)]  # the interaction is created one update before its first draw
        for tick in range(1, 68 if art_directory is not None else 52):
            keys = 1 if tick <= 4 else 0x81 if tick <= 30 else 1 if tick == 36 else 0
            for key, value in (("wFrameCounter", tick-1), ("wKeysPressed", keys),
                               ("wKeysJustPressed", keys & ~previous), ("wGameKeysJustPressed", keys & ~previous)):
                n.write(key, value)
            for label in ("updateSpecialObjects", "updateItems", "updateInteractions"):
                n.run(label)
            state = n.read("wLinkGrabState")
            if state & 0x80:
                n.run("updateGrabbedObjectPosition")
            for label in ("loadLinkAndCompanionAnimationFrame", "updateItemsPost", "updateChangedTileQueue"):
                n.run(label)
            previous = keys
            if art_directory is not None:
                if 2 <= tick <= 27:
                    slots = (0xd000, item) if tick >= 15 else (0xd000,)
                    lift_pictures.append(capture_sprites(n, slots, size=48, preserve_elevation=True))
                if tick == 30:
                    carry_picture = capture_sprites(n, (0xd000, item), size=48, preserve_elevation=True)
                    pot_picture = capture_sprites(n, (item,), size=48)
                if tick >= 52:
                    debris = [slot for slot in range(0xd040, 0xe000, 0x100)
                               if m[1, slot] and m[1, slot + 1] == 6 and m[1, slot + 2] == 0]
                    assert len(debris) == 1, (game, tick, debris)
                    debris_pictures.append(capture_sprites(n, (debris[0],), size=48))
            if tick > 51:
                continue
            assert state == (0 if tick == 1 or tick >= 36 else 0x41 if tick < 15 else 0xc2 if tick < 28 else 0x83)
            assert (m[end], m[collision]) == ((0x10, 15) if tick < 15 else (0xa0, 0))
            airborne = bool(m[1, item] and m[1, item + 4] == 3)
            assert airborne == (36 <= tick < 51)
            trace.extend(bytes((state, m[end], m[collision])))
            trace.extend(bytes(m[1, 0xd00a:0xd00e]))
            trace.append(airborne)
            trace.extend(bytes(m[1, item + 10:item + 16]) if airborne else bytes(6))
            if rows:
                print(tick, trace[-14:].hex())
        if art_directory is not None:
            art_directory.mkdir(parents=True, exist_ok=True)
            out = art_directory / f"{game}-dungeon-pot.orlu"
            tmp = out.with_suffix(".tmp")
            tmp.write_bytes(b"ORLU\x02" + bytes((1 if game == "ages" else 2, 0x10, 48)) +
                            b"".join(lift_pictures) + carry_picture + pot_picture + b"".join(debris_pictures))
            tmp.replace(out)
        print(f"{game} ${room:04x} pot ${target:02x}: 51 updates SHA256={sha256(trace).hexdigest()}")

if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--rows", action="store_true")
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, args.rows, args.art_directory)
