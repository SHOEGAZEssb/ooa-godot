"""Trace fixed Moldorms in two original Ages dungeons and capture their sprite poses."""

import argparse
from io import BytesIO
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprite

FIELDS = (4, 6, 9, 10, 11, 12, 13, 0x20, 0x24, 0x29, 0x30, 0x31, 0x32, 0x33)
FIXTURES = ((0x0454, 0x1234), (0x0492, 0x715a))


ENEMY_PAGES = range(0xd080, 0xe000, 0x100)

def load_room(native, room):
    native.run("getChestData")
    for label, value in (("wActiveGroup", room >> 8), ("wActiveRoom", room & 255),
                         ("wLoadedTilesetLayout", 0xff), ("wLinkObjectIndex", 0xd0),
                         ("wcc05", 2), ("wScrollMode", 1)):
        native.write(label, value)
    for label in ("loadScreenMusicAndSetRoomPack", "loadTilesetData", "loadTilesetAndRoomLayout",
                  "loadRoomCollisions", "initializeRoomBoundaryAndLoadAnimations", "loadCommonGraphics",
                  "refreshObjectGfx", "clearEnemies", "parseObjectData"):
        native.run(label, argument=0)

def trace(rom, room, seed, rows=False, capture=False):
    with NativeLookup("ages", rom, PINS["ages"]) as native:
        load_room(native, room)
        memory = native.memory
        enemy_pages = ENEMY_PAGES
        spawner, = [slot for slot in enemy_pages if memory[1, slot] and memory[1, slot+1] == 0x4f]
        if bytes(memory[1, spawner+1:spawner+3]) != b"\x4f\0":
            raise RuntimeError("The original room does not contain a single fixed Moldorm.")
        print(f"Ages ${room:04x}: native spawner=({memory[1, spawner+13]:02x},{memory[1, spawner+11]:02x})")
        native.write("hRng1", seed & 255)
        native.write("hRng2", seed >> 8)
        frames = bytearray()
        poses = {}
        for tick in range(1, 257):
            native.write("wFrameCounter", tick & 255)
            native.run("updateEnemies")
            slots = {memory[1, slot+2]: slot for slot in enemy_pages if memory[1, slot] and memory[1, slot+1] == 0x4f}
            active = [slots[subtype] for subtype in (1, 2, 3)]
            rng = bytes((native.read("hRng1"), native.read("hRng2")))
            state = bytes((native.read("wNumEnemies"),))
            raw = [bytes(memory[1, at+field] for field in FIELDS) for at in active]
            # State, countdown, angle, position and head direction are gameplay data.
            # Tail emitters only need state and pixel position; the other bytes
            # in their object slots are unrelated or implementation-specific.
            frames.extend(rng + state + raw[0][:7] + raw[0][12:13])
            frames.extend(v for part in raw[1:] for v in (part[0], part[4], part[6]))
            if rows:
                print(tick, rng.hex(), state.hex(), *(part.hex() for part in raw))
            if capture and tick == 3:
                head, first, last = active
                profile = bytes(memory[1, head+field] for field in (0x26, 0x27, 0x28, 0x29))
                original = BytesIO()
                native.emulator.save_state(original)
                for pose in range(8):
                    native.run("enemySetAnimation", object_page=head >> 8, argument=pose)
                    poses[pose] = capture_sprite(native, head)
                poses[8] = capture_sprite(native, first)
                poses[9] = capture_sprite(native, last)
                original.seek(0)
                native.emulator.load_state(original)
        print(f"Ages ${room:04x}, seed ${seed:04x}: 256 updates SHA256={sha256(frames).hexdigest()}")
        return profile + b"".join(poses.values()) if capture else None


def combat(rom, room, seed, rows):
    with NativeLookup("ages", rom, PINS["ages"]) as native:
        load_room(native, room)
        memory = native.memory
        native.write("hRng1", seed & 255)
        native.write("hRng2", seed >> 8)
        native.write("wSwordLevel", 1)
        native.write("wInventoryA", 5)
        native.write("wActiveRing", 0xff)
        native.write("wLinkHealth", 12)
        native.write("wLinkMaxHealth", 12)
        native.run("specialObjectSetOamVariables")
        native.run("updateEnemies")
        native.run("updateEnemies")
        head, = [slot for slot in ENEMY_PAGES if memory[1, slot+2] == 1 and memory[1, slot+1] == 0x4f]
        x, y = memory[1, head+13], memory[1, head+11]
        for field, value in (("enabled", 1), ("state", 1), ("collisionType", 0x80),
                             ("collisionRadiusY", 6), ("collisionRadiusX", 6), ("health", 1),
                             ("direction", 1), ("visible", 0xc1), ("yh", y), ("xh", x - 17),
                             ("invincibilityCounter", 127)):
            memory[1, native.labels["w1Link." + field][1]] = value
        native.run("animateLinkStanding")
        trace = bytearray()
        for tick in range(96):
            still_alive = memory[1, head] != 0
            pressed = tick in (0, 20, 40, 60, 80)
            if pressed and still_alive:
                x, y = memory[1, head+13], memory[1, head+11]
                memory[1, 0xd00a:0xd00e] = [0, y, 0, x-17]
            native.write("wFrameCounter", tick)
            native.write("wKeysPressed", int(pressed))
            native.run("updateSpecialObjects")
            native.run("updateItems")
            native.run("setEnemyTargetToLinkPosition")
            native.run("updateEnemies")
            native.run("updateParts")
            native.run("loadLinkAndCompanionAnimationFrame")
            native.run("updateItemsPost")
            native.run("checkEnemyAndPartCollisionsIfTextInactive")
            smoke = [slot for slot in range(16) if memory[1, 0xd0c0 + slot * 0x100]
                     and memory[1, 0xd0c1 + slot * 0x100] == 2]
            position = bytes(memory[1, head + 10:head + 14])
            health = memory[1, head + 0x29]
            count = native.read("wNumEnemies")
            trace.extend(position + bytes((health, count, bool(smoke))))
            if rows:
                print(f"{tick + 1:02d}", position.hex(), f"{health:02x}", count, int(bool(smoke)))
        print(f"Ages ${room:04x} level-one sword, 96 updates SHA256={sha256(trace).hexdigest()}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("rom", type=Path)
    parser.add_argument("--rows", action="store_true")
    parser.add_argument("--art", type=Path, help="directory for generated Godot resources")
    parser.add_argument("--combat", action="store_true")
    args = parser.parse_args()
    if args.combat:
        combat(args.rom, *FIXTURES[0], args.rows)
        return
    for index, (room, seed) in enumerate(FIXTURES):
        capture = trace(args.rom, room, seed, args.rows, capture=args.art is not None and index == 0)
        if capture is not None:
            args.art.mkdir(parents=True, exist_ok=True)
            out = args.art / "ages-moldorm.ormo"
            temporary = out.with_suffix(".tmp")
            temporary.write_bytes(b"ORMO\x01\x01" + capture)
            temporary.replace(out)


if __name__ == "__main__":
    main()
