"""Trace and capture the native level-one sword swing in either game."""

import argparse
from hashlib import md5, sha256
from importlib.metadata import version
from pathlib import Path
import tempfile

from pyboy import PyBoy

ROM_MD5 = {"ages": "c4639cc61c049e5a085526bb6cac03bb", "seasons": "d109f98637a19c57af16c5e5396a8d51"}
PROGRAM = 0xc2c0
LINK = 0xd000
SIZE = 48
ANCHOR = 24
X = 0x68
Y = 0x38
MASK = bytes((248, 0, 248))
PUFF_SIZE = 32
PUFF_ANCHOR = 16


def capture(rom, symbols, facing, inputs, render=False, duel=None, distance=17, defeat=False, game="seasons", tile_break=False, cut_debris=False, season=0, cut_heart=False, terrain_seed=None, terrain_loot_kind=1, enemy_drop=False, observe=None, observe_probe=None):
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

    def read(name):
        return memory[labels[name][1]]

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
                if tile_break:
                    room = (0x06 if game == "ages" else 0x68) if terrain_seed is not None else (0x63 if game == "ages" else 0x1d)
                    write("wActiveRoom", room)
                    write("wRoomStateModifier", season)
                    write("wLoadedTilesetLayout", 0xff)
                elif game == "ages":
                    write("wActiveGroup", 4)
                    write("wActiveRoom", 0x0a)
                    write("wLoadedTilesetLayout", 0xff)
                else:
                    write("wActiveRoom", 0x24 if duel else 0x14)
                write("wLinkObjectIndex", 0xd0)
                emulator.register_file.PC = PROGRAM
            emulator.hook_register(0, 0x100, start, None)
        else:
            emulator.register_file.PC = PROGRAM
        for _ in range(120):
            emulator.tick(1, False)
            if emulator.register_file.PC == PROGRAM + len(code) - 2:
                return
        raise RuntimeError(f"Native swing routine did not return: {routines}")

    def picture(x=X, y=Y, size=SIZE, anchor=ANCHOR, blank_ok=False):
        oam = labels["wOam"][1]
        memory[oam:oam + 160] = [0] * 160
        write("hOamTail", 0)
        run(("drawAllSpritesUnconditionally", 0))
        memory[0, 0x97f0:0x9800] = [0] * 16
        memory[0, 0x9800:0x9c00] = [0x7f] * 1024
        memory[1, 0x9800:0x9c00] = [0] * 1024
        memory[0xff68] = 0x80
        for value in (0x1f, 0x7c):
            memory[0xff69] = value
        memory[0xff6a] = 0x80
        bank, palette_at = labels["w2TilesetSprPalettes"]
        for value in memory[bank, palette_at:palette_at + 64]:
            memory[0xff6b] = value
        memory[0xfe00:0xfea0] = list(memory[oam:oam + 160])
        memory[0xff42] = 0
        memory[0xff43] = 0
        memory[0xff40] = 0x87  # LCD on, signed BG tile mode, OBJ 8x16.
        emulator.tick(3, True)
        top, left = y + 16 - anchor, x - anchor
        rgb = emulator.screen.ndarray[top:top + size, left:left + size, :3].tobytes()
        rgba = b"".join(bytes(4) if rgb[i:i + 3] == MASK else rgb[i:i + 3] + b"\xff"
                        for i in range(0, len(rgb), 3))
        if (not blank_ok and not any(rgba)) or rgba[:4] != bytes(4):
            raise RuntimeError("The native sword pose did not rasterize on its transparent mask.")
        return rgba

    try:
        emulator.set_emulation_speed(0)
        dungeon = (("loadDungeonLayout", 0),) if game == "ages" and not tile_break else ()
        run(("loadPaletteHeader", 0x0f if game == "ages" else 9),
            ("loadScreenMusicAndSetRoomPack", 0), ("loadTilesetData", 0), ("loadTilesetGraphics", 0),
            *dungeon, ("loadTilesetAndRoomLayout", 0), ("loadRoomCollisions", 0), ("generateVramTilesWithRoomChanges", 0),
            ("initializeRoomBoundaryAndLoadAnimations", 0), ("specialObjectSetOamVariables", 0), boot=True)
        for field, value in (("enabled", 1), ("state", 1), ("direction", facing), ("visible", 0xc1),
                             ("collisionType", 0x80), ("collisionRadiusY", 6), ("collisionRadiusX", 6),
                             ("health", 1), ("yh", Y), ("xh", X)):
            memory[1, labels["w1Link." + field][1]] = value
        if tile_break:
            start, target, original = (0x47, 0x37, 0xc8) if game == "ages" else (0x56, 0x57, 0xe5)
            if terrain_seed is not None:
                start, target, original = (0x22, 0x23, 0xc5) if game == "ages" else (0x53, 0x54, 0xc4)
            memory[1, LINK + 11] = (start & 0xf0) | 8
            memory[1, LINK + 13] = ((start & 15) << 4) | 8
            tile_at = labels["wRoomLayout"][1] + target
            collision_at = labels["wRoomCollisions"][1] + target
            if memory[tile_at] != original or memory[labels["wRoomCollisions"][1] + start] != 0:
                raise RuntimeError(f"Native room did not load expected breakable tile and approach: "
                                   f"{memory[tile_at]:02x}/{memory[labels['wRoomCollisions'][1] + start]:02x}.")
            print(f"Native initial tile {target:02x}: {memory[tile_at]:02x} {memory[collision_at]:02x}")
        write("wScrollMode", 1)
        write("wSwordLevel", 1)
        write("wInventoryA", 5)
        write("wActiveRing", 0xff)
        write("wLinkHealth", 12)
        write("wLinkMaxHealth", 12)
        if duel:
            run(("refreshObjectGfx", 0), ("parseObjectData", 0))
            run(("updateEnemies", 0), ("updateParts", 0))
            # The blue Darknut's first live slot follows the item-drop producer.
            enemy = 0xd180
            if memory[1, enemy + 1] != 0x48:
                raise RuntimeError("The native fixture did not load the expected Darknut slot.")
            # Keep the initial enemy facing east on the safe corridor floor.
            memory[1, enemy + 8:enemy + 14] = [1, 8, 0, 0x68, 0, 0x40]
            run(("enemySetAnimation", 1), slot_page=0xd1)
            offset = distance if duel == "front" else -distance
            memory[1, LINK + 10:LINK + 14] = [0, 0x68, 0, 0x40 + offset]
            memory[1, LINK + 8] = 3 if duel == "front" else 1
            memory[1, LINK + 0x2b] = 90  # Isolate the player's sword, not incoming damage.
        if defeat:
            run(("loadCommonGraphics", 0))
            memory[1, enemy + 0x29] = 1  # Start one rear sword hit away from defeat.
            write("hRng1", 0x34)
            write("hRng2", 0x12)
        if enemy_drop:
            write("wc608", 0xff)
        if cut_debris and render:
            run(("loadCommonGraphics", 0), ("updateGrassAnimationModifier", 0))
            print(f"Native grass palette modifier: {read('wGrassAnimationModifier'):02x}")
        if terrain_seed is not None:
            run(("loadCommonGraphics", 0))
            write("wLinkHealth", 4)
            write("wc608", 0xff)
            write("wNumRupees", 0)
            memory[labels["wNumRupees"][1] + 1] = 0
        if cut_heart:
            if game == "ages":
                # Ordinary Ages room admission enables enemy pointer loading.
                write("wcc05", read("wcc05") | 2)
            run(("loadCommonGraphics", 0), ("refreshObjectGfx", 0), ("parseObjectData", 0))
            producers = [
                (memory[1, address] >> 4 & 7, memory[1, address + 2], memory[1, address + 13], memory[1, address + 11])
                for address in range(0xd080, 0xe000, 0x100)
                if memory[1, address] and memory[1, address + 1] == 0x59
            ]
            print("Native producers:", producers)
            write("wLinkHealth", 4)
            write("wc608", 0xff)
        run(("animateLinkStanding", 0))
        parent = labels["w1ParentItem2"][1]
        weapon = labels["w1WeaponItem"][1]
        poses = []
        trace = bytearray()
        duel_trace = bytearray()
        defeat_trace = bytearray()
        puff_poses = {}
        puff_frames = {}
        enemy_drop_seeded = False
        if observe_probe is not None:
            bank, address = labels["tryToBreakTile"]
            def terrain_probe(_):
                registers = emulator.register_file
                x, y = registers.C, registers.B
                tile = (y & 0xf0) | (x >> 4)
                observe_probe(tick, x - memory[1, LINK + 13], y - memory[1, LINK + 11],
                              tile, memory[labels["wRoomLayout"][1] + tile])
            emulator.hook_register(bank, address, terrain_probe, None)
        for tick, buttons in enumerate(inputs):
            if defeat or observe is not None:
                write("wFrameCounter", tick)
            if cut_heart or terrain_seed is not None:
                write("wFrameCounter", (tick + 1) & 255)
                if tick == 34:
                    memory[1, LINK + 11] = (target & 0xf0) | 8
                    memory[1, LINK + 13] = ((target & 15) << 4) | 8
            write("wKeysPressed", buttons)
            if duel:
                run(("updateSpecialObjects", 0), ("updateItems", 0), ("setEnemyTargetToLinkPosition", 0))
                # After the first hit let the original enemy process its knockback.
                if ((defeat and not memory[1, enemy + 0x29]) or
                        memory[1, enemy + 0x2b] or memory[1, enemy + 0x2d]):
                    run(("updateEnemies", 0))
                else:
                    run(("swordDarknut_updateEnemyCollisionMode", 0), slot_page=0xd1)
                if enemy_drop and not enemy_drop_seeded and any(
                        memory[1, address] and memory[1, address + 1] == 2
                        for address in range(0xd0c0, 0xe000, 0x100)):
                    # Seed the original death-part roll, after unrelated room RNG has run.
                    write("hRng1", 0x17)
                    write("hRng2", 0x01)
                    enemy_drop_seeded = True
                run(("updateParts", 0), ("loadLinkAndCompanionAnimationFrame", 0), ("updateItemsPost", 0))
                run(("checkEnemyAndPartCollisionsIfTextInactive", 0))
            else:
                if cut_heart:
                    interactions = (("updateEnemies", 0), ("updateInteractions", 0), ("updateParts", 0))
                elif terrain_seed is not None:
                    interactions = (("updateInteractions", 0), ("updateParts", 0))
                else:
                    interactions = (("updateInteractions", 0),) if cut_debris else ()
                sword_update = (("updateSpecialObjects", 0), ("updateItems", 0), *interactions,
                                ("loadLinkAndCompanionAnimationFrame", 0))
                if terrain_seed is not None and tick == 6:
                    run(*sword_update)
                    # Isolate the cut's RNG from unrelated room objects.
                    write("hRng1", terrain_seed & 255)
                    write("hRng2", terrain_seed >> 8)
                    run(("updateItemsPost", 0))
                else:
                    run(*sword_update, ("updateItemsPost", 0))
            p = bytes(memory[1, parent:parent + 0x40])
            link = bytes(memory[1, LINK:LINK + 0x40])
            active = bool(p[0] and p[4] == 1)
            phase = (p[0x21] & 7) >> 1 if active else 0xff
            trace.extend(link[0x0a:0x0e] + bytes((link[8], phase, p[0x20] if active else 0,
                                                int(bool(read("wLinkImmobilized"))))))
            blade = bytes(memory[1, weapon:weapon + 64])
            if observe is not None:
                observe(tick, p, link, blade, read("wLinkImmobilized"), picture)
            if cut_heart or terrain_seed is not None:
                parts = []
                for address in range(0xd0c0, 0xe000, 0x100):
                    data = bytes(memory[1, address + offset] for offset in range(0x40))
                    if data[0] and data[1] == 1:
                        parts.append((address, data))
                details = " ".join(
                    f"{address:04x} " + bytes(data[i] for i in
                        (0, 1, 2, 4, 6, 11, 13, 14, 15, 20, 21, 0x1a, 0x24)).hex()
                    for address, data in parts)
                rng = f"{read('hRng2'):02x}{read('hRng1'):02x} " if terrain_seed is not None else ""
                wallet = f"{read('wNumRupees'):02x} " if terrain_loot_kind != 1 else ""
                print(f"{tick + 1:02d} {memory[tile_at]:02x} {read('wLinkHealth'):02x} {rng}{wallet}{details}")
                if render and parts and tick == 7:
                    (_, heart), = parts
                    visible = [labels[name][1] for name in ("w1Link.visible", "w1WeaponItem.visible")]
                    visible += [address + 0x1a for address in range(0xd240, 0xe000, 0x100)
                                if memory[1, address] and memory[1, address + 1] == 0]
                    saved = [memory[1, address] for address in visible]
                    for address in visible:
                        memory[1, address] = 0
                    poses.append(picture(heart[13], heart[11], size=16, anchor=8))
                    for address, value in zip(visible, saved):
                        memory[1, address] = value
            elif cut_debris:
                effects = []
                for address in range(0xd240, 0xe000, 0x100):
                    data = bytes(memory[1, address + offset] for offset in range(0x40))
                    if data[0] and data[1] == 0:
                        effects.append((address, data))
                details = " ".join(
                    f"{address:04x} " + bytes(data[i] for i in
                        (0, 1, 2, 4, 8, 11, 13, 0x1a, 0x1b, 0x20, 0x21, 0x22, 0x23)).hex()
                    for address, data in effects)
                print(f"{tick + 1:02d} {memory[tile_at]:02x} {details}")
                if render and effects and tick in range(7, 40, 4):
                    (_, debris), = effects
                    visible = [labels[name][1] for name in ("w1Link.visible", "w1WeaponItem.visible")]
                    saved = [memory[1, address] for address in visible]
                    for address in visible:
                        memory[1, address] = 0
                    rgba = picture(debris[13], debris[11], size=32, anchor=16, blank_ok=tick == 39)
                    for address, value in zip(visible, saved):
                        memory[1, address] = value
                    poses.append(rgba)
            elif tile_break:
                print(f"{tick + 1:02d} {phase:02x} {memory[tile_at]:02x} {memory[collision_at]:02x}")
            if enemy_drop:
                slots = []
                for address in range(0xd0c0, 0xe000, 0x100):
                    data = bytes(memory[1, address + offset] for offset in range(64))
                    if data[0] and data[1] in (1, 2):
                        slots.append(f"{address:04x} " + bytes(data[offset] for offset in
                            (0, 1, 2, 4, 6, 7, 11, 13, 14, 15, 20, 21, 0x1a, 0x24)).hex())
                print(f"{tick + 1:02d} {read('wNumEnemies'):02x} {read('hRng2'):02x}{read('hRng1'):02x} " + " ".join(slots))
            elif defeat:
                slot = bytes(memory[1, enemy:enemy + 64])
                # The death part takes the first free slot; the Darknut sword vacates its slot that tick.
                address = next((i + 0xc0 for i in range(0xd000, 0xe000, 0x100)
                                if memory[1, i + 0xc0] and memory[1, i + 0xc1] == 2), None)
                part = bytes(memory[1, address + j] for j in range(64)) if address is not None else None
                frame = flags = 0xff
                if part:
                    pointer = part[0x22:0x24]
                    frame = puff_frames.setdefault(pointer, len(puff_frames))
                    flags = part[0x1c] & 1
                    if (frame, 0) not in puff_poses:
                        saved = memory[1, LINK + 0x1a]
                        memory[1, LINK + 0x1a] = 0
                        for palette in range(2):
                            memory[1, address + 0x1c] = (part[0x1c] & 0xfe) | palette
                            puff_poses[frame, palette] = picture(part[13], part[11], PUFF_SIZE, PUFF_ANCHOR)
                        memory[1, address + 0x1c] = part[0x1c]
                        memory[1, LINK + 0x1a] = saved
                death_pos = part[10:14] if part else bytes(4)
                row = bytes((slot[0x29], slot[0x2d], bool(slot[0]), frame, flags, read("wNumEnemies")))
                defeat_trace.extend(row + slot[10:14] + death_pos)
                if render:
                    print(f"{tick:02d} {(row + slot[10:14] + death_pos).hex()} LINK={link[0x2c:0x2e].hex()}")
            elif duel:
                slot = bytes(memory[1, enemy:enemy + 64])
                if tick < 16:
                    duel_trace.extend(link[0x0a:0x0e] + link[0x2c:0x2e] + slot[0x0a:0x0e]
                                      + bytes((slot[0x29], slot[0x2b], slot[0x2c], slot[0x2d])))
                print(f"{tick:02d}", f"P={phase:02x}", "LINK", link[0x0a:0x0e].hex(),
                      f"{link[0x2c]:02x}{link[0x2d]:02x}", "BODY", slot[0x0a:0x0e].hex(),
                      f"{slot[0x25]:02x}{slot[0x29]:02x}{slot[0x2a]:02x}{slot[0x2b]:02x}{slot[0x2c]:02x}{slot[0x2d]:02x}",
                      "WEAPON", blade[0x0a:0x0e].hex(), f"{blade[0x24]:02x}{blade[0x26]:02x}{blade[0x27]:02x}{blade[0x28]:02x}{blade[0x2a]:02x}{blade[0x2c]:02x}{blade[0x2d]:02x}")
            if render and not (cut_debris or cut_heart) and terrain_seed is None and active and not defeat:
                if phase == len(poses):
                    hitbox = bytes(((blade[0x0b] - link[0x0b]) & 255, (blade[0x0d] - link[0x0d]) & 255,
                                    blade[0x26], blade[0x27], blade[0x28]))
                    poses.append((p[0x20], hitbox, picture()))
                elif phase >= len(poses):
                    raise RuntimeError("The sword phases arrived out of order.")
        if enemy_drop:
            return poses, bytes(trace)
        if defeat:
            # Eight other newly added rooms overwrite the initial room entry.
            for room in (0x14, 0x24, 0x14, 0x15, 0x25, 0x34, 0x35, 0x36, 0x37, 0x38, 0x24):
                run(("clearEnemies", 0), ("clearParts", 0))
                write("wActiveRoom", room)
                run(("parseObjectData", 0))
                ids = [memory[1, i + 0x81] for i in range(0xd000, 0xe000, 0x100) if memory[1, i + 0x80]]
                if render:
                    print(f"Reparse room ${room:02x}: {ids}")
                if room == 0x24:
                    defeat_trace.append(0x48 in ids)
            print(f"Native defeat trace SHA-256: {sha256(defeat_trace).hexdigest()}")
            return b"".join(puff_poses[frame, palette] for frame in range(7) for palette in range(2))
        if duel:
            print(f"Native {duel} duel (16 ticks) SHA-256: {sha256(duel_trace).hexdigest()}")
        return poses, bytes(trace)
    finally:
        emulator.stop(save=False)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("rom", type=Path)
    parser.add_argument("--game", choices=("ages", "seasons"), default="seasons")
    parser.add_argument("output", type=Path)
    parser.add_argument("--trace", action="store_true", help="print the press, redirect, and recovery trace")
    parser.add_argument("--tile-break", action="store_true", help="trace an original outdoor tile cut")
    parser.add_argument("--cut-heart", action="store_true", help="trace the original outdoor cut-to-heart path")
    parser.add_argument("--heart-art", action="store_true", help="capture the native heart part")
    parser.add_argument("--random-heart", choices=("hit", "miss"), help="trace an original random terrain roll in Ages")
    parser.add_argument("--random-rupee", choices=("one", "five"), help="trace native random rupee terrain pickups")
    parser.add_argument("--rupee-art", choices=("one", "five"), help="capture native random drop rupee art")

    parser.add_argument("--cut-debris", action="store_true", help="trace the original cut grass interaction")
    parser.add_argument("--debris-art", action="store_true", help="capture the native debris poses")
    seasons = ("spring", "summer", "autumn", "winter")
    parser.add_argument("--debris-season", choices=seasons, default="spring")
    parser.add_argument("--duel", choices=("front", "rear", "miss"))
    parser.add_argument("--distance", type=int, default=17)
    parser.add_argument("--defeat", action="store_true", help="print the lethal rear swing and room re-entry trace")
    parser.add_argument("--enemy-drop", action="store_true", help="trace the original defeat part becoming a loot part")
    args = parser.parse_args()
    if version("pyboy") != "2.9.0":
        raise RuntimeError("Install the pinned PyBoy 2.9.0 dependency.")
    if args.game == "ages" and (args.defeat or args.duel):
        parser.error("The Darknut fixtures require Seasons.")
    data = args.rom.read_bytes()
    if len(data) != 0x100000 or md5(data, usedforsecurity=False).hexdigest() != ROM_MD5[args.game]:
        raise ValueError(f"{args.game} ROM does not match the pinned build.")
    symbols = args.rom.with_suffix(".sym").read_text(encoding="utf-8")
    with tempfile.TemporaryDirectory() as work:
        rom = Path(work) / f"{args.game}.gbc"
        rom.write_bytes(data)
        if args.random_rupee or args.rupee_art:
            variant = args.random_rupee or args.rupee_art
            kind, seed = (2, 0x0100) if variant == "one" else (3, 0x0163)
            poses, _ = capture(rom, symbols, 1, [1] + [0] * 44, game=args.game, tile_break=True,
                               terrain_seed=seed, terrain_loot_kind=kind, render=bool(args.rupee_art))
            if args.rupee_art:
                pixels, = poses
                target = args.output / f"{args.game}-ground-rupee-{variant}.orip"
                target.parent.mkdir(parents=True, exist_ok=True)
                temporary = target.with_suffix(".tmp")
                game_id = 1 if args.game == "ages" else 2
                temporary.write_bytes(b"ORIP\x01" + bytes((game_id, kind)) + pixels)
                temporary.replace(target)
                print(f"Native {variant}-rupee part: {sha256(pixels).hexdigest()}")
            return
        if args.random_heart:
            if args.game != "ages":
                parser.error("--random-heart uses the Ages native grass fixture.")
            seed = 0x011a if args.random_heart == "hit" else 0x715a
            capture(rom, symbols, 1, [1] + [0] * 44, game="ages", tile_break=True, terrain_seed=seed)
            return
        if args.cut_heart or args.heart_art:
            poses, _ = capture(rom, symbols, int(args.game == "seasons"), [1] + [0] * 44, game=args.game,
                               tile_break=True, cut_heart=True, render=args.heart_art)
            if args.heart_art:
                pixels, = poses
                target = args.output / f"{args.game}-ground-heart.orip"
                target.parent.mkdir(parents=True, exist_ok=True)
                temporary = target.with_suffix(".tmp")
                game_id = 1 if args.game == "ages" else 2
                temporary.write_bytes(b"ORIP\x01" + bytes((game_id, 1)) + pixels)
                temporary.replace(target)
                print(f"Native heart part: {sha256(pixels).hexdigest()}")
            return
        if args.tile_break or args.cut_debris or args.debris_art:
            debris = args.cut_debris or args.debris_art
            season = 0 if args.game == "ages" else seasons.index(args.debris_season)
            poses, _ = capture(rom, symbols, int(args.game == "seasons"), [1] + [0] * (64 if debris else 20),
                               game=args.game, tile_break=True, cut_debris=debris, render=args.debris_art, season=season)
            if args.debris_art:
                if len(poses) != 9 or poses[-2] != poses[-1]:
                    raise RuntimeError("Native grass debris frame count or terminal pose changed.")
                pixels = b"".join(poses[:-1])
                name = "ages-cut-grass" if args.game == "ages" else f"seasons-cut-grass-{args.debris_season}"
                path = args.output / f"{name}.ordb"
                path.parent.mkdir(parents=True, exist_ok=True)
                temporary = path.with_suffix(".tmp")
                game_id = 1 if args.game == "ages" else 2
                temporary.write_bytes(b"ORDB\x01" + bytes((game_id, season)) + pixels)
                temporary.replace(path)
                print(f"Native grass debris poses: {sha256(pixels).hexdigest()}")
            return
        if args.enemy_drop:
            if args.game != "seasons":
                parser.error("--enemy-drop uses the Seasons native Darknut fixture.")
            capture(rom, symbols, 1, [1] + [0] * 55, duel="rear", defeat=True, enemy_drop=True)
            return
        if args.defeat:
            capture(rom, symbols, 1, [1] + [0] * 40, render=True, duel="rear", defeat=True)
            return
        if args.duel:
            capture(rom, symbols, 1, [1] + [0] * 40, duel=args.duel, distance=args.distance)
            return
        if args.trace:
            inputs = [0x81] + [0x40] * 4 + [0x41] + [0x40] * 17 + [0x11] + [0x10] * 22
            _, trace = capture(rom, symbols, 1, inputs, game=args.game)
            print(f"Native sword input: {len(inputs)} ticks SHA-256 {sha256(trace).hexdigest()}")
            for start in range(0, len(trace), 8):
                print(f"{start // 8:02d}", trace[start:start + 8].hex())
            return

        all_poses = bytearray()
        hitboxes = bytearray()
        for direction in range(4):
            poses, _ = capture(rom, symbols, direction, [1] + [0] * 20, render=True, game=args.game)
            durations = bytes(duration for duration, _, _ in poses)
            if durations != bytes((3, 3, 8, 3)):
                raise RuntimeError(f"Unexpected native swing phase durations: {durations.hex()}")
            all_poses.extend(b"".join(pixels for _, _, pixels in poses))
            hitboxes.extend(b"".join(box for _, box, _ in poses))
        args.output.mkdir(parents=True, exist_ok=True)
        if args.game == "seasons":
            death_puff = capture(rom, symbols, 1, [1] + [0] * 40, duel="rear", defeat=True)
            death_temporary = args.output / "seasons-temple-defeat.tmp"
            death_temporary.write_bytes(b"ORDP" + bytes((1, 2)) + death_puff)
            death_temporary.replace(args.output / "seasons-temple-defeat.ordp")
        game_id = 1 if args.game == "ages" else 2
        temporary = args.output / f"{args.game}-link-swing.tmp"
        temporary.write_bytes(b"ORSW" + bytes((2, game_id)) + durations + hitboxes + all_poses)
        temporary.replace(args.output / f"{args.game}-link-swing.orsw")
        print(f"Native swing PPU RGBA SHA-256: {sha256(all_poses).hexdigest()}")


if __name__ == "__main__":
    main()
