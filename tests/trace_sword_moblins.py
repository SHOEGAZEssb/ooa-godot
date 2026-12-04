"""Trace fixed Sword Masked Moblins and their linked parts in pinned ROM rooms."""

import argparse
from hashlib import sha256
from importlib.metadata import version
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools"))
from native_lookup import NativeLookup, PINS

from capture_sword_moblins import ENEMY_PAGES, FIXTURES, load_fixed_enemies

ENEMY_FIELDS = (1, 2, 4, 6, 7, 8, 9, 10, 11, 12, 13, 0x10, 0x20, 0x21, 0x25, 0x29, 0x30)
PART_FIELDS = (1, 2, 4, 11, 13, 0x17, 0x24, 0x26, 0x27, 0x28, 0x30)


def trace(game, rom, seed, target, tick_count, show_rows=False):
    room, _ = FIXTURES[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        enemies = load_fixed_enemies(native, game)
        memory = native.memory

        def read_fields(page, offset, fields):
            return bytes(memory[1, page + offset + field] for field in fields)

        native.write("hRng1", seed & 0xff)
        native.write("hRng2", seed >> 8)
        native.write("wScrollMode", 1)
        memory[1, 0xd00b], memory[1, 0xd00d] = target

        rows = bytearray()
        movement = bytearray()
        sword_shape = bytearray()
        mixed = bytearray()
        first_arrow = None
        for tick in range(1, tick_count + 1):
            native.write("wFrameCounter", tick & 0xff)
            native.run("setEnemyTargetToLinkPosition")
            native.run("updateEnemies")
            native.run("updateParts")
            enemy_rows = [read_fields(page, 0x80, ENEMY_FIELDS) for page in enemies]
            parts = [(slot, read_fields(page, 0xc0, PART_FIELDS)) for slot, page in enumerate(ENEMY_PAGES)
                     if memory[1, page + 0xc0] and memory[1, page + 0xc1] in (0x1a, 0x1d)]
            rng = bytes((native.read("hRng1"), native.read("hRng2")))
            rows.extend(rng)
            movement.extend(rng)
            mixed.extend(rng)
            for page, actor in zip(enemies, enemy_rows):
                if actor[0] == 0x4a:
                    fields = actor[2:11] + actor[12:14]
                    movement.extend(fields)
                else:
                    fields = actor[7:11] + bytes((actor[2], actor[3], actor[6], actor[13] & 1, actor[12],
                                                  memory[1, page + 0xb0]))
                mixed.extend(bytes((actor[0],)) + fields)
            mixed.append(len(parts))
            for data in enemy_rows:
                rows.extend(data)
            rows.append(len(parts))
            for slot, data in parts:
                rows.extend((slot, *data))
                mixed.extend((slot, data[0]))
                if data[0] == 0x1d:
                    sword_shape.extend((slot, data[3], data[4], data[7], data[8]))
                    mixed.extend((data[3], data[4], data[7], data[8]))
                else:
                    if first_arrow is None:
                        first_arrow = (tick, slot)
                    mixed.extend(read_fields(ENEMY_PAGES[slot], 0xc0, (10, 11, 12, 13, 14, 15, 9, 6)))
            if show_rows:
                print(tick, "actors", *(row.hex() for row in enemy_rows),
                      "parts", *((slot, data.hex()) for slot, data in parts))
        print(f"{game} ${room:04x} seed=${seed:04x} target={target}: "
              f"{tick_count} updates, SHA={sha256(rows).hexdigest()}, movement={sha256(movement).hexdigest()}, "
              f"sword_shape={sha256(sword_shape).hexdigest()}, first_arrow={first_arrow}, "
              f"mixed={sha256(mixed).hexdigest()}")


def trace_contact(rom):
    game = "seasons"
    points = {"body": (10, 4), "front": (4, -15), "overlap": (4, -6), "miss": (13, 0)}
    for name, (dx, dy) in points.items():
        with NativeLookup(game, rom, PINS[game]) as native:
            page, = load_fixed_enemies(native, game)
            memory = native.memory
            base = page + 0x80
            x, y = memory[1, base + 13], memory[1, base + 11]
            native.write("wScrollMode", 1)
            native.run("updateEnemies")
            memory[1, base + 8] = memory[1, base + 9] = 0
            native.run("enemySetAnimation", object_page=page >> 8, argument=0)
            native.run("updateParts")

            for field, value in (("enabled", 1), ("state", 1), ("collisionType", 0x80),
                                 ("collisionRadiusY", 6), ("collisionRadiusX", 6), ("health", 1)):
                memory[1, native.labels["w1Link." + field][1]] = value
            native.write("wActiveRing", 0xff)
            native.write("wLinkHealth", 12)
            native.write("wLinkMaxHealth", 12)
            memory[1, 0xd00a:0xd00e] = [0x80, y + dy, 0x80, x + dx]
            native.run("animateLinkStanding")
            trace = bytearray()
            for tick in range(50):
                native.write("wFrameCounter", tick)
                native.run("updateSpecialObjects")
                native.run("setEnemyTargetToLinkPosition")
                native.write("hActiveObjectType", 0x80)
                native.run("swordEnemy_updateEnemyCollisionMode", object_page=page >> 8)
                native.run("updateParts")
                native.run("checkEnemyAndPartCollisionsIfTextInactive")
                trace.extend(bytes(memory[1, 0xd00a:0xd00e]))
                trace.extend((native.read("wLinkHealth"), memory[1, 0xd025], memory[1, 0xd02b],
                              memory[1, 0xd02c], memory[1, 0xd02d]))
            print(f"{game} $00cc {name}: SHA={sha256(trace).hexdigest()}, first={trace[:18].hex()}, "
                  f"last={trace[-9:].hex()}")



def trace_blade(rom, rear, defeat=False):
    game = "seasons"
    with NativeLookup(game, rom, PINS[game]) as native:
        page, = load_fixed_enemies(native, game)
        memory = native.memory
        base = page + 0x80
        x, y = memory[1, base + 13], memory[1, base + 11]
        native.write("wScrollMode", 1)
        native.write("wSwordLevel", 1)
        native.write("wInventoryA", 5)
        native.write("wActiveRing", 0xff)
        native.write("wLinkHealth", 12)
        native.write("wLinkMaxHealth", 12)
        native.run("specialObjectSetOamVariables")
        native.run("updateEnemies")
        memory[1, base + 8], memory[1, base + 9] = 1, 8
        native.run("enemySetAnimation", object_page=page >> 8, argument=1)
        native.run("updateParts")

        for field, value in (("enabled", 1), ("state", 1), ("collisionType", 0x80),
                             ("collisionRadiusY", 6), ("collisionRadiusX", 6), ("health", 1),
                             ("direction", 1 if rear else 3), ("visible", 0xc1), ("yh", y),
                             ("xh", x + (-17 if rear else 17)), ("invincibilityCounter", 90)):
            memory[1, native.labels["w1Link." + field][1]] = value
        native.run("animateLinkStanding")
        if defeat:
            memory[1, base + 0x29] = 1
        trace = bytearray()
        for tick in range(60 if defeat else 16):
            native.write("wFrameCounter", tick)
            native.write("wKeysPressed", int(tick == 0))
            native.run("updateSpecialObjects")
            native.run("updateItems")
            native.run("setEnemyTargetToLinkPosition")
            if memory[1, base + 0x2b] or memory[1, base + 0x2d] or defeat and not memory[1, base + 0x29]:
                native.run("updateEnemies")
            else:
                native.write("hActiveObjectType", 0x80)
                native.run("swordEnemy_updateEnemyCollisionMode", object_page=page >> 8)
            native.run("updateParts")
            native.run("loadLinkAndCompanionAnimationFrame")
            native.run("updateItemsPost")
            native.run("checkEnemyAndPartCollisionsIfTextInactive")
            row = (bytes(memory[1, 0xd00a:0xd00e]) + bytes(memory[1, 0xd02c:0xd02e])
                   + bytes(memory[1, base + 0x0a:base + 0x0e])
                   + bytes(memory[1, base + offset] for offset in (0x29, 0x2b, 0x2c, 0x2d)))
            trace.extend(row)
            if defeat:
                parts = [(slot, memory[1, page + 0xc1], memory[1, page + 0xc6])
                         for slot, page in enumerate(ENEMY_PAGES) if memory[1, page + 0xc0]
                         and memory[1, page + 0xc1] in (2, 0x1d)]
                print(f"{tick + 1:02d}", row.hex(), native.read("wNumEnemies"), parts)
            else:
                print(f"{tick + 1:02d}", row.hex())
        print(f"{game} $00cc {'defeat' if defeat else 'rear' if rear else 'front'} blade: SHA={sha256(trace).hexdigest()}")



def trace_mixed_contacts(rom):
    game = "ages"
    with NativeLookup(game, rom, PINS[game]) as native:
        archer, _, sword, _ = load_fixed_enemies(native, game)
        memory = native.memory
        for fields, page in (((0x50, 0x78), archer), ((0x60, 0x78), sword)):
            memory[1, page + 0x8b], memory[1, page + 0x8d] = fields
        native.write("wScrollMode", 1)
        native.write("hRng1", 0x5a)
        native.write("hRng2", 0x71)
        native.run("updateEnemies")
        native.run("updateParts")
        for field, value in (("enabled", 1), ("state", 1), ("collisionType", 0x80),
                             ("collisionRadiusY", 6), ("collisionRadiusX", 6), ("health", 1)):
            memory[1, native.labels["w1Link." + field][1]] = value
        native.write("wLinkHealth", 12)
        native.write("wLinkMaxHealth", 12)
        native.write("wActiveRing", 0xff)
        memory[1, 0xd00a:0xd00e] = [0x80, 0x58, 0x80, 0x78]
        native.run("setEnemyTargetToLinkPosition")
        native.run("checkEnemyAndPartCollisionsIfTextInactive")
        overlap = bytes(memory[1, 0xd025:0xd02e])
        # Suppress the earlier enemy, repeat in exactly the same geometry.
        memory[1, archer + 0xa4] &= 0x7f
        for field in (0x25, 0x2a, 0x2b, 0x2c, 0x2d):
            memory[1, 0xd000 + field] = 0
        native.run("checkEnemyAndPartCollisionsIfTextInactive")
        sword_only = bytes(memory[1, 0xd025:0xd02e])
        print(f"Ages $0441 overlapping bodies: {overlap.hex()}, sword body only: {sword_only.hex()}")



def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(FIXTURES))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--rows", action="store_true")
    parser.add_argument("--contact", action="store_true", help="trace held native body and sword contacts in Seasons")
    parser.add_argument("--blade", choices=("front", "rear", "defeat"), help="trace a native L1 tap against the sword or rear body")
    parser.add_argument("--mixed-contacts", action="store_true", help="trace competing fixed body hits in Ages")
    args = parser.parse_args()
    if version("pyboy") != "2.9.0":
        raise RuntimeError("Install the pinned PyBoy 2.9.0 dependency.")
    if args.mixed_contacts:
        if args.game != "ages":
            parser.error("--mixed-contacts requires Ages")
        trace_mixed_contacts(args.rom)
        return
    if args.blade:
        if args.game != "seasons":
            parser.error("--blade currently uses the single Seasons Sword Masked Moblin")
        trace_blade(args.rom, args.blade != "front", defeat=args.blade == "defeat")
        return
    if args.contact:
        if args.game != "seasons":
            parser.error("--contact currently uses the single Seasons Sword Masked Moblin")
        trace_contact(args.rom)
        return
    cases = ((0x1234, (0x18, 0x18)), (0x715a, (0x58, 0x60))) if args.game == "seasons" \
        else ((0x1234, (0x58, 0x58)), (0x715a, (0x88, 0x90)))
    for seed, target in cases:
        trace(args.game, args.rom, seed, target, 384, args.rows)


if __name__ == "__main__":
    main()
