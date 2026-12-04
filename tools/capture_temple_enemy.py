"""Capture admission and the initial Darknut sprite from southern Temple Remains."""

import argparse
from hashlib import md5, sha256
from importlib.metadata import version
from pathlib import Path
import tempfile

from pyboy import PyBoy

ROM_MD5 = "d109f98637a19c57af16c5e5396a8d51"
PROGRAM = 0xc2c0
SLOT_BASE = 0xd000
ENEMY = 0x80
ROOM = 0x24
DARKNUT = 0x48
SIZE = 32
ANCHOR = 16
MASK = bytes((248, 0, 248))


def capture(rom, symbols, season, trace_target=None, contact_case=None, pair_trace=False, pair_art=False, producer_case=None):
    labels = {}
    for line in symbols.splitlines():
        fields = line.split()
        if len(fields) != 2:
            continue
        location, label = fields
        if ":" in location:
            bank, address = location.split(":")
            labels[label] = int(bank, 16), int(address, 16)
        elif len(location) == 8 and location.startswith("0000"):
            labels[label] = 0, int(location, 16)

    emulator = PyBoy(str(rom), window="null", cgb=True,
                     sound_emulated=False, log_level="ERROR")
    memory = emulator.memory

    def write(name, value):
        memory[labels[name][1]] = value

    def run(*routines, boot=False, slot_page=0xd0):
        code = [
            0xf3, 0x31, 0x10, 0xc1, 0xaf, 0xe0, 0x40,   # DI, stack, LCD off
            0x3e, 1, 0xe0, 0x70,                        # WRAM bank 1
        ]
        for routine, arg in routines:
            bank, address = labels[routine]
            code.extend((0x3e, bank or 1, 0xe0, 0x97, 0xea, 0, 0x20, 0x16, slot_page,
                         0x3e, arg, 0xcd, address & 255, address >> 8))
        code.extend((0x18, 0xfe))
        memory[PROGRAM:PROGRAM + len(code)] = code
        if boot:
            def start(_):
                group, room = (4, 0xcc) if pair_trace or pair_art else (0, ROOM)
                if producer_case == "cave":
                    group, room = 5, 0xb3
                write("wActiveGroup", group)
                write("wActiveRoom", room)
                write("wRoomStateModifier", season)
                write("wLinkObjectIndex", 0xd0)
                emulator.register_file.PC = PROGRAM
            emulator.hook_register(0, 0x100, start, None)
        else:
            emulator.register_file.PC = PROGRAM
        for _ in range(120):
            emulator.tick(1, False)
            if emulator.register_file.PC == PROGRAM + len(code) - 2:
                return
        raise RuntimeError(f"Native object routine did not return: {routines}")

    def slot(index):
        start = SLOT_BASE + index * 0x100 + ENEMY
        return bytes(memory[1, start:start + 64])

    def pose(x, y):
        write("hOamTail", 0)
        run(("drawAllSpritesUnconditionally", 0))
        oam = labels["wOam"][1]
        # Sixteen-pixel-tall CGB objects: body and sword.
        if memory[labels["hOamTail"][1]] not in (12, 16):
            raise RuntimeError(f"Bad OAM count {memory[labels['hOamTail'][1]]}")
        memory[0, 0x9800:0x9c00] = [0] * 0x400
        memory[1, 0x9800:0x9c00] = [0] * 0x400
        memory[0, 0x87f0:0x8800] = [0] * 16
        memory[0, 0x9800:0x9c00] = [0x7f] * 0x400
        memory[0xff68] = 0x80
        for color in (0x1f, 0x7c):
            memory[0xff69] = color
        memory[0xff6a] = 0x80
        bank, palette_at = labels["w2TilesetSprPalettes"]
        for color in memory[bank, palette_at:palette_at + 64]:
            memory[0xff6b] = color
        memory[0xfe00:0xfea0] = list(memory[oam:oam + 160])
        memory[0xff42] = 0
        memory[0xff43] = 0
        memory[0xff40] = 0x97
        emulator.tick(3, True)
        top, left = y + 16 - ANCHOR, x - ANCHOR
        rgb = emulator.screen.ndarray[top:top + SIZE, left:left + SIZE, :3].tobytes()
        rgba = b"".join(bytes(4) if rgb[i:i + 3] == MASK else rgb[i:i + 3] + b"\xff"
                        for i in range(0, len(rgb), 3))
        if not any(rgba) or rgba[:4] != bytes(4):
            raise RuntimeError("Native Darknut sprite did not render on the expected background.")
        return rgba

    try:
        emulator.set_emulation_speed(0)
        run(("loadPaletteHeader", 9),
            ("loadScreenMusicAndSetRoomPack", 0), ("loadTilesetData", 0), ("loadTilesetGraphics", 0),
            ("loadTilesetAndRoomLayout", 0), ("loadRoomCollisions", 0), ("generateVramTilesWithRoomChanges", 0),
            ("initializeRoomBoundaryAndLoadAnimations", 0), ("refreshObjectGfx", 0), ("parseObjectData", 0),
            boot=True)
        enemies = [(index, slot(index)) for index in range(16) if slot(index)[0]]
        # No enemies are defeated in this fixture. The fresh-room loader must
        # produce the same occupied slots on another visit under this state.
        run(("clearEnemies", 0), ("parseObjectData", 0))
        reloaded = [(index, slot(index)) for index in range(16) if slot(index)[0]]
        if [item[:2] for item in reloaded] != [item[:2] for item in enemies]:
            raise RuntimeError(f"Native season {season} enemy slots changed after reloading the same room.")
        actors = [(index, data) for index, data in enemies if data[1] == DARKNUT]
        if producer_case:
            producers = [(index, data) for index, data in enemies if data[1] == 0x59]
            expected = (0, 0x38, 0x58) if producer_case == "cave" else (8, 0x18, 0x48)
            if [(data[2], data[13], data[11]) for _, data in producers] != [expected]:
                raise RuntimeError("The original room did not admit the expected item-drop producer.")
            index, producer = producers[0]
            tile = (producer[11] & 0xf0) | (producer[13] >> 4)
            tile_at = labels["wRoomLayout"][1] + tile
            killed = labels["wEnemiesKilledList"][1]
            room = labels["wActiveRoom"][1]
            memory[killed:killed + 2] = [memory[room], 0]
            treasure = labels["wObtainedTreasureFlags"][1] + 0x23 // 8
            memory[treasure] = 0 if producer_case == "unavailable" else 1 << (0x23 & 7)
            write("wc608", 0xff)
            write("wScrollMode", 1)
            write("hRng1", 0x34)
            write("hRng2", 0x12)
            initial = memory[tile_at]
            rows = bytearray()
            for tick in range(1, 6):
                if tick == 3:
                    memory[tile_at] = initial ^ 1
                if tick == 5 and producer_case == "blocked":
                    run(("clearParts", 0))
                run(("updateEnemies", 0))
                data = slot(index)
                parts = [(memory[1, base + 2], memory[1, base + 13], memory[1, base + 11])
                    for page in range(16) if memory[1, (base := SLOT_BASE + page * 0x100 + 0xc0)]
                    and memory[1, base + 1] == 1]
                row = bytes((data[0], data[4], data[0x30], memory[killed + 1],
                    memory[labels["wNumEnemies"][1]], memory[labels["hRng1"][1]],
                    memory[labels["hRng2"][1]], len(parts), *(value for part in parts for value in part)))
                rows += row
                print(f"{tick:03d} {row.hex()}")
                if tick == 2 and producer_case == "blocked":
                    for page in range(16):
                        memory[1, SLOT_BASE + page * 0x100 + 0xc0] = 1
            print(f"Native tile-change producer ({producer_case}): {sha256(rows).hexdigest()}")
            return b"", None, None
        if pair_trace:
            expected = [(0, 0x78, 0x78), (0, 0xd8, 0x18)]
            if [(actor[2], actor[13], actor[11]) for _, actor in actors] != expected:
                raise RuntimeError("The original pair of fixed Darknuts did not load.")
            write("wScrollMode", 1)
            write("hRng1", 0x34)
            write("hRng2", 0x12)
            memory[1, 0xd00b] = 0x68
            memory[1, 0xd00d] = 0x88
            trace = bytearray()
            for tick in range(1, 385):
                write("wFrameCounter", tick & 0xff)
                run(("setEnemyTargetToLinkPosition", 0), ("updateEnemies", 0), ("updateParts", 0))
                row = b"".join(slot(index)[10:14] + bytes(slot(index)[offset] for offset in
                    (4, 6, 7, 8, 9, 0x20, 0x21, 0x29)) for index, _ in actors)
                rng = bytes((memory[labels["hRng1"][1]], memory[labels["hRng2"][1]]))
                trace.extend(row + rng)
                print(f"{tick:03d} {(row + rng).hex()}")
            print(f"Native pair $04cc, 384 frames: {sha256(trace).hexdigest()}")
            return b"", None, None
        if not actors:
            return bytes((0,)), None, None
        if pair_art:
            if len(actors) != 2 or any(actor[2] != 0 for _, actor in actors):
                raise RuntimeError("The ROM did not load the expected red Darknut pair.")
            run(("updateEnemies", 0), ("updateParts", 0))
            keep = actors[0][0]
            for other, _ in actors[1:]:
                memory[1, SLOT_BASE + other * 0x100 + ENEMY] = 0
            for index in range(16):
                address = SLOT_BASE + index * 0x100 + 0xc0
                if memory[1, address + 1] == 0x1d and memory[1, address + 0x17] != 0xd0 + keep:
                    memory[1, address] = 0
            enemy = SLOT_BASE + keep * 0x100 + ENEMY
            memory[1, enemy + 0x0b] = 72
            memory[1, enemy + 0x0d] = 80
            actors = [(keep, slot(keep))]
        if len(actors) != 1:
            raise RuntimeError("The ROM did not load exactly one expected Darknut.")
        index, spawn = actors[0]
        x, y = spawn[13], spawn[11]
        write("wScrollMode", 1)
        if trace_target is not None:
            # Reset to the room spawn then exercise the original active object pass.
            run(("clearEnemies", 0), ("parseObjectData", 0))
            write("hRng1", 0x34)
            write("hRng2", 0x12)
            link_x, link_y = trace_target
            memory[1, 0xd00b] = link_y
            memory[1, 0xd00d] = link_x
            trace = bytearray()
            for tick in range(1, 385):
                write("wFrameCounter", tick & 0xff)
                run(("setEnemyTargetToLinkPosition", 0), ("updateEnemies", 0), ("updateParts", 0))
                step = slot(index)
                values = step[10:14] + bytes((step[4], step[6], step[7], step[8], step[9],
                    step[0x20], step[0x21],
                    memory[labels["hRng1"][1]], memory[labels["hRng2"][1]]))
                print(f"{tick:03d} {values.hex()}")
                trace.extend(values)
            print(f"Native trace {trace_target}: {sha256(trace).hexdigest()}")
            return b"", None, None

        if not pair_art:
            run(("updateEnemies", 0), ("updateParts", 0))
        if contact_case:
            # Keep the initialized body and sword still while the native
            # collision pass and Link response run on their normal ticks.
            for field, value in (("enabled", 1), ("state", 1), ("collisionType", 0x80),
                                 ("collisionRadiusY", 6), ("collisionRadiusX", 6), ("health", 1)):
                memory[1, labels["w1Link." + field][1]] = value
            write("wActiveRing", 0xff)
            write("wLinkHealth", 12)
            write("wLinkMaxHealth", 12)
            body = slot(index)
            sword = bytes(memory[1, 0xd0c0:0xd100])
            print("native body", body[:0x30].hex(), "native sword", sword[:0x30].hex())
            dx, dy = {"body": (10, 4), "sword": (4, -15), "overlap": (4, -6), "miss": (12, 0)}[contact_case]
            memory[1, 0xd00a:0xd00e] = [0x80, y + dy, 0x80, x + dx]
            run(("animateLinkStanding", 0))
            results = bytearray()
            for tick in range(50):
                write("wFrameCounter", tick)
                run(("updateSpecialObjects", 0), ("updateParts", 0), ("checkEnemyAndPartCollisionsIfTextInactive", 0))
                link = bytes(memory[1, 0xd000:0xd040])
                fields = link[10:14] + bytes((memory[labels["wLinkHealth"][1]], link[0x25],
                    link[0x2b], link[0x2c], link[0x2d]))
                print(f"{tick:02d}", fields.hex())
                results.extend(fields)
            print(f"Native {contact_case} contact SHA-256: {sha256(results).hexdigest()}")
            return b"", None, None

        data = slot(index)
        sword = bytes(memory[1, 0xd0c0:0xd100])
        poses = []
        enemy_slot = SLOT_BASE + index * 0x100 + ENEMY
        for direction in range(4):
            memory[1, enemy_slot + 8] = direction
            memory[1, enemy_slot + 9] = direction * 8
            run(("enemySetAnimation", direction), slot_page=0xd0 + index)
            for frame in range(2):
                run(("updateParts", 0))
                poses.append(pose(x, y))
                duration = slot(index)[0x20]
                if duration != 12 or slot(index)[0x21] != frame:
                    raise RuntimeError("Unexpected native Darknut walk timing.")
                for _ in range(duration):
                    run(("enemyAnimate", 0), slot_page=0xd0 + index)
        return bytes((1, index, spawn[1], spawn[2], x, y, data[8], data[4], (spawn[0] >> 4) & 7)), b"".join(poses), data[0x26:0x29] + bytes((sword[0x28], data[0x29]))

    finally:
        emulator.stop(save=False)


def bytes_at(data, symbols, label, size):
    location, _ = next(line.split() for line in symbols.splitlines()
                       if line.endswith(" " + label))
    bank, address = (int(value, 16) for value in location.split(":"))
    offset = bank * 0x4000 + (address & 0x3fff)
    return data[offset:offset + size]


def write_red_art(output, poses):
    output.mkdir(parents=True, exist_ok=True)
    target = output / "seasons-darknut-red.ordv"
    temporary = target.with_suffix(".tmp")
    temporary.write_bytes(b"ORDV\x01\x00" + poses)
    temporary.replace(target)
    print(f"Native red Darknut poses: {sha256(poses).hexdigest()}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("seasons", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--trace", choices=("far", "near"))
    parser.add_argument("--contact", choices=("body", "sword", "overlap", "miss"))
    parser.add_argument("--pair-trace", action="store_true", help="trace the original subtype-0 pair in Seasons $04cc")
    parser.add_argument("--pair-art", action="store_true", help="capture all eight subtype-0 poses from Seasons $04cc")
    parser.add_argument("--producer", choices=("unavailable", "eligible", "blocked", "cave"),
                        help="trace an original tile-change producer through allocation")
    args = parser.parse_args()
    if version("pyboy") != "2.9.0":
        raise RuntimeError("Install the pinned PyBoy 2.9.0 dependency.")
    data = args.seasons.read_bytes()
    if len(data) != 0x100000 or md5(data, usedforsecurity=False).hexdigest() != ROM_MD5:
        raise ValueError("Seasons ROM does not match the pinned build.")
    symbols = args.seasons.with_suffix(".sym").read_text(encoding="utf-8")
    with tempfile.TemporaryDirectory() as work:
        rom = Path(work) / "seasons.gbc"
        rom.write_bytes(data)
        if args.producer:
            capture(rom, symbols, 0, producer_case=args.producer)
            return
        if args.pair_trace:
            capture(rom, symbols, 0, pair_trace=True)
            return
        if args.pair_art:
            _, poses, _ = capture(rom, symbols, 0, pair_art=True)
            write_red_art(args.output, poses)
            return
        if args.contact:
            capture(rom, symbols, 0, contact_case=args.contact)
            return
        if args.trace:
            capture(rom, symbols, 0, (0x68, 0x09) if args.trace == "far" else (0x30, 0x69))
            return
        records = []
        pictures = []
        hitboxes = []
        for season in range(4):
            record, rgba, hitbox = capture(rom, symbols, season)
            records.append(record)
            if rgba is not None:
                pictures.append(rgba)
                hitboxes.append(hitbox)
            print(f"Season {season}: {record.hex()}, pose SHA-256 {sha256(rgba or b'').hexdigest()}")
        _, red_poses, _ = capture(rom, symbols, 0, pair_art=True)
    if not pictures or any(pose != pictures[0] for pose in pictures[1:]):
        raise RuntimeError("This capture format requires a shared initial pose.")
    args.output.mkdir(parents=True, exist_ok=True)
    # Native side-view wall offsets, pit-blocking stripes, target-angle
    # octants and two 32-angle velocity tables used by this enemy.
    tables = bytes_at(data, symbols, "ecom_sideviewAdjacentWallOffsetTable", 64)
    tables += bytes_at(data, symbols, "checkGivenCollision_disallowHoles@specialCollisions", 16)
    tables += bytes_at(data, symbols, "pushDirectionData", 64)
    tables += bytes_at(data, symbols, "ecom_updateAnimationFromAngle@angleToAnimIndex", 32)
    for speed in (0x14, 0x1e):
        start = 0xc09b - 0x50 + speed * 16
        for angle in range(32):
            address = start + angle * 2
            tables += data[address:address + 2] + data[address + 16:address + 18]
    if any(box != hitboxes[0] for box in hitboxes[1:]):
        raise RuntimeError("Contact parameters differ across the admitted seasons.")
    tables += bytes_at(data, symbols, "partCode1d@table_524d", 16)
    tables += bytes_at(data, symbols, "partCode1d@table_525d", 4)
    tables += hitboxes[0][:4]
    tables += bytes_at(data, symbols, "applyDamageToLink@damageTypeTable", 8)[5:7]
    tables += bytes_at(data, symbols, "swordEnemy_checkIgnoreCollision@angleBits", 16)
    tables += bytes_at(data, symbols, "checkGivenCollision_allowHoles@specialCollisions", 16)
    tables += bytes_at(data, symbols, "applyDamageToEnemyOrPart@damageTypeTable", 4)[1:3]
    tables += bytes_at(data, symbols, "applyDamageToEnemyOrPart@damageTypeTable", 0x50)[0x4d:0x4f]
    tables += bytes_at(data, symbols, "applyDamageToLink@damageTypeTable", 0x3c)[0x3a:0x3b]
    tables += hitboxes[0][4:]
    # The enemy's short knockbacks (including L1 hits and a sword clash) use speed $200.
    start = 0xc09b - 0x50 + 0x50 * 16
    for angle in range(32):
        address = start + angle * 2
        tables += data[address:address + 2] + data[address + 16:address + 18]
    pack = b"ORDE" + bytes((5, 2, ROOM)) + b"".join(records) + tables + pictures[0]
    temporary = args.output / "seasons-temple-darknut.tmp"
    temporary.write_bytes(pack)
    temporary.replace(args.output / "seasons-temple-darknut.orde")
    write_red_art(args.output, red_poses)


if __name__ == "__main__":
    main()
