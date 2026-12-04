"""Capture the native Maku Road pushblock and staircase with its original input loop."""

import argparse
from io import BytesIO
from hashlib import md5, sha256
from importlib.metadata import version
from pathlib import Path
import re
import tempfile

from pyboy import PyBoy

from capture_tileset_atlas import FIELDS

ROM_MD5 = "c4639cc61c049e5a085526bb6cac03bb"
PROGRAM, LINK, BLOCK = 0xc2c0, 0xd000, 0xd140
HUD, ANCHOR, SIZE = 16, 12, 24
MASK = bytes((248, 0, 248))


def capture(rom, symbols, room=9, verify_reward_route=False, verify_east=False, capture_doors=False, capture_button=False):
    labels = {name: (int(bank, 16), int(address, 16)) for bank, address, name in re.findall(
        r"^([0-9a-f]{2}):([0-9a-f]{4}) (\S+)$", symbols, re.M)}
    labels.update({name: (1, int(address, 16))
                   for address, name in re.findall(r"^0000([0-9a-f]{4}) (\S+)$", symbols, re.M)})
    emulator = PyBoy(str(rom), window="null", cgb=True,
                     sound_emulated=False, log_level="ERROR")
    memory = emulator.memory

    def write(name, value):
        memory[labels[name][1]] = value

    def read(name):
        return memory[labels[name][1]]

    def block(name, length):
        bank, start = labels[name]
        return bytes(memory[bank, start:start + length])

    def set_link(field, value):
        memory[1, labels["w1Link." + field][1]] = value

    def run(*routines, boot=False):
        code = [0xf3, 0x31, 0x10, 0xc1, 0xaf, 0xe0, 0x40, 0x3e, 1, 0xe0, 0x70]
        for routine, arg in routines:
            bank, address = labels[routine]
            code.extend((0x3e, bank or 1, 0xe0, 0x97, 0xea, 0, 0x20, 0x3e, arg, 0x16, 0xd0,
                         0xcd, address & 255, address >> 8))
        code.extend((0x18, 0xfe))
        memory[PROGRAM:PROGRAM + len(code)] = code
        if boot:
            def start(_):
                write("wLinkObjectIndex", 0xd0)
                write("wcc05", 3 if room in (0x0a, 0x0b) else 1)
                if room in (0x0a, 0x0b):
                    seed = (0x5a, 0x71) if room == 0x0a else (0xe3, 0xa2)
                    memory[0xff94], memory[0xff95] = seed
                    write("wScrollMode", 8)
                    write("wScreenTransitionDirection", int(room == 0x0b))
                    if room == 0x0b:
                        set_link("yh", 0x52)
                        set_link("xh", 0xea)
                write("wActiveGroup", 4)
                write("wActiveRoom", room)
                write("wMakuTreeState", 4)
                write("wLoadedTilesetLayout", 0xff)
                memory[labels["wGlobalFlags"][1] + 2] = 4
                memory[labels["wGroup1RoomFlags"][1] + 0x48] = 1
                emulator.register_file.PC = PROGRAM
            emulator.hook_register(0, 0x100, start, None)
        else:
            emulator.register_file.PC = PROGRAM
        for _ in range(120):
            emulator.tick(1, False)
            if emulator.register_file.PC == PROGRAM + len(code) - 2:
                return
        raise RuntimeError(f"Native stairs call did not return: {routines}")

    def color_palette(index_register, bytes_):
        memory[index_register] = 0x80
        for value in bytes_:
            memory[index_register + 1] = value

    def raster(top, left, height, width, lcdc, camera_x=0, camera_y=0):
        memory[0xff42] = camera_y
        memory[0xff43] = camera_x
        memory[0xff40] = lcdc
        emulator.tick(3, True)
        return emulator.screen.ndarray[top:top + height, left:left + width, :3].tobytes()

    def tile_patch(index):
        for bank, name in ((0, "w3VramTiles"), (1, "w3VramAttributes")):
            memory[bank, 0x9800:0x9ac0] = list(block(name, 704))
        color_palette(0xff68, block("w2TilesetBgPalettes", 64))
        x, y = (index & 15) * 16, (index >> 4) * 16
        camera_x = min(80, x)
        return raster(y, x - camera_x, 16, 16, 0x81, camera_x=camera_x)

    def picture(x, y, size=SIZE, anchor=ANCHOR, camera_y=0, hide_link_sprite=False):
        # The block and later smoke use actual OBJ data; hide Link only.
        oam = labels["wOam"][1]
        link_mask = LINK + (0x1a if hide_link_sprite else 0x24)
        visible = memory[1, link_mask]
        memory[1, link_mask] = 0
        write("hOamTail", 0)
        write("hCameraX", 80)
        write("hCameraY", camera_y)
        memory[oam:oam + 160] = [0] * 160
        run(("drawAllSpritesUnconditionally", 0))
        memory[1, link_mask] = visible
        if not read("hOamTail"):
            raise RuntimeError("The native pushblock or staircase smoke emitted no OAM.")
        memory[0, 0x97f0:0x9800] = [0] * 16
        memory[0, 0x9800:0x9c00] = [0x7f] * 1024
        memory[1, 0x9800:0x9c00] = [0] * 1024
        color_palette(0xff68, (0x1f, 0x7c))
        color_palette(0xff6a, block("w2TilesetSprPalettes", 64))
        memory[0xfe00:0xfea0] = list(memory[oam:oam + 160])
        rgb = raster(y + HUD - anchor - camera_y, x - 80 - anchor, size, size, 0x87, camera_y=camera_y)
        rgba = b"".join(bytes(4) if rgb[i:i + 3] == MASK else rgb[i:i + 3] + b"\xff"
                        for i in range(0, len(rgb), 3))
        if not any(rgba) or rgba[:4] != bytes(4):
            raise RuntimeError("Native block or puff pixels were not separated from the mask.")
        write("hCameraX", 0)
        return rgba

    def descend():
        if (read("wWarpDestGroup"), read("wWarpDestRoom"), read("wWarpTransition")) != (6, 0, 2):
            raise RuntimeError("The original stairs did not request the side-view reward room.")
        memory[1, LINK + 4] = 0x0a
        memory[1, LINK + 5:LINK + 7] = [0, 0]
        run(("linkState0a", 0))
        if not read("wWarpTransition2"):
            raise RuntimeError("The native stairs did not hand off in one source update.")
        run(("applyWarpDest", 0), ("loadScreenMusicAndSetRoomPack", 0), ("loadTilesetData", 0),
            ("loadTilesetAndRoomLayout", 0), ("loadRoomCollisions", 0),
            ("initializeRoomBoundaryAndLoadAnimations", 0), ("initializeRoom", 0), ("setEnteredWarpPosition", 0))
        if read("wWarpTransition") != 0xf3:
            raise RuntimeError("The native reward entrance selected incorrect flags.")
        write("wWarpTransition2", 0)
        write("wLinkForceState", 0)
        write("wScrollMode", 1)
        memory[1, LINK + 4] = 0x0a
        memory[1, LINK + 5:LINK + 7] = [0, 0]
        run(("linkState0a", 0))
        if memory[1, LINK + 4] == 0x0a:
            raise RuntimeError("The native reward entrance did not settle in one update.")
        return (bytes((read("wActiveGroup"), read("wActiveRoom"))) +
                bytes(memory[1, LINK + 10:LINK + 14]) + bytes((memory[1, LINK + 8],)))

    def verify_reward_and_return():
        # Keep the actual reward interaction and text request. The text
        # scheduler is exercised separately by capture_maku_rupee.py.
        def defer_text_thread(_):
            registers = emulator.register_file
            sp = registers.SP
            registers.PC = memory[sp] | (memory[sp + 1] << 8)
            registers.SP = sp + 2
        emulator.hook_register(*labels["threadRestart"], defer_text_thread, None)

        write("wDisabledObjects", 0)
        write("wDisableLinkCollisionsAndMenu", 0)
        def advance(frame, key, check_edge=False):
            write("wKeysPressed", key)
            write("wFrameCounter", frame & 255)
            run(("updateSpecialObjects", 0), ("updateEnemies", 0), ("updateInteractions", 0),
                ("updateParts", 0), ("loadLinkAndCompanionAnimationFrame", 0))
            if check_edge:
                run(("screenTransitionState2", 0), ("func_60e9", 0))
            run(("updateCamera", 0))

        pickup = [0x80]*113 + [0x10]*64 + [0x40]*48 + [0x10]*20
        chamber_flags = labels["wGroup4RoomFlags"][1] + 5
        for frame, key in enumerate(pickup):
            advance(frame, key)
            if bool(read("wTextIsActive")) != (frame == len(pickup) - 1):
                raise RuntimeError(f"Native reward textbox latch differed at {frame}.")
        item = read("wNumRupees"), memory[chamber_flags], read("wTextIndexH"), read("wTextIndexL")
        if item != (0x30, 0x20, 4, 5):
            raise RuntimeError(f"Native connected reward differed: {item}.")
        write("wTextIsActive", 0)
        write("wTextboxFlags", 0)
        write("wScreenTransitionState", 2)

        climb = [0x20]*20 + [0x80]*48 + [0x20]*64 + [0x40]*116
        for frame, key in enumerate(climb):
            advance(frame, key, check_edge=True)
            if (read("wScrollMode") == 0) != (frame == len(climb) - 1):
                raise RuntimeError(f"Native return edge request differed at {frame}.")
        if (read("wWarpDestGroup"), read("wWarpDestRoom"), read("wWarpTransition")) != (4, 8, 0x33):
            raise RuntimeError("The original ladder did not request the return warp.")
        if bytes(memory[1, LINK + 10:LINK + 14]) != bytes.fromhex("00060028"):
            raise RuntimeError("The original ladder did not clamp at the expected return coordinate.")

        def begin_warp():
            memory[1, LINK + 4] = 0x0a
            memory[1, LINK + 5:LINK + 7] = [0, 0]

        begin_warp()
        for update in range(1, 18):
            run(("linkState0a", 0))
            expected_y = (6 - min(update - 1, 15)) & 255
            if (bytes(memory[1, LINK + 10:LINK + 14]) != bytes((0, expected_y, 0, 0x28)) or
                    bool(read("wWarpTransition2")) != (update == 17)):
                raise RuntimeError(f"Original source walk-off differed at {update}.")
        run(("applyWarpDest", 0), ("loadScreenMusicAndSetRoomPack", 0), ("loadTilesetData", 0),
            ("loadDungeonLayout", 0), ("loadTilesetAndRoomLayout", 0), ("loadRoomCollisions", 0),
            ("initializeRoomBoundaryAndLoadAnimations", 0), ("initializeRoom", 0), ("setEnteredWarpPosition", 0))
        state = read("wActiveGroup"), read("wActiveRoom"), read("wWarpTransition"), read("wEnteredWarpPosition")
        layout = labels["wRoomLayout"][1]
        if state != (4, 9, 0x84, 0x1a) or tuple(memory[layout + i] for i in (0x1a, 0x2a, 0x2b)) != (0x45, 0x19, 0xa2):
            raise RuntimeError("The original return did not preserve the stairs and reset the block.")

        write("wWarpTransition2", 0)
        write("wLinkForceState", 0)
        write("wScrollMode", 1)
        begin_warp()
        run(("linkState0a", 0))
        if (bytes(memory[1, LINK + 10:LINK + 14]) != bytes.fromhex("001800a8") or
                memory[1, LINK + 8] != 1 or memory[1, LINK + 4] == 0x0a):
            raise RuntimeError("The original return did not settle on the open stair.")
        print("Native connected reward: 245 approach, 248 return approach, 17 source and 1 arrival update.")

    try:
        emulator.set_emulation_speed(0)
        run(("loadCommonGraphics", 0), ("loadPaletteHeader", 0x0f), ("loadScreenMusicAndSetRoomPack", 0),
            ("loadTilesetData", 0), ("loadTilesetGraphics", 0), ("loadDungeonLayout", 0),
            ("loadTilesetAndRoomLayout", 0), ("loadRoomCollisions", 0), ("generateVramTilesWithRoomChanges", 0),
            ("initializeRoomBoundaryAndLoadAnimations", 0), ("initializeRoom", 0), boot=True)
        facing, x, y = {9: (1, 0x96, 0x28), 8: (0, 0xb8, 0x58), 0x0c: (0, 0x78, 0xa6),
                        0x0a: (0, 0x78, 0xa6), 0x0b: (1, 0x09, 0x52)}[room]
        if capture_button:
            facing, x, y = 0, 0x78, 0xa6
        for field, value in (("enabled", 1), ("state", 1), ("direction", facing), ("yh", y), ("xh", x),
                             ("collisionType", 0xc1), ("visible", 0x80),
                             ("collisionRadiusY", 6), ("collisionRadiusX", 6)):
            set_link(field, value)
        memory[1, LINK + 0x29] = 1
        write("wDisabledObjects", 0)
        write("wLinkHealth", 12)
        write("wLinkMaxHealth", 12)
        write("wActiveRing", 0xff)
        write("wScrollMode", 1)
        run(("specialObjectSetOamVariables", 0), ("animateLinkStanding", 0))
        if read("wDungeonIndex") != 13:
            raise RuntimeError("The pushblock fixture did not load the native past dungeon.")

        def control(tick, key, check_warp=False):
            write("wFrameCounter", tick)
            write("wKeysPressed", key)
            run(("updateSpecialObjects", 0), ("updateEnemies", 0), ("updateInteractions", 0),
                ("updateParts", 0), ("loadLinkAndCompanionAnimationFrame", 0), ("updateChangedTileQueue", 0))
            if check_warp:
                run(("func_60e9", 0))

        if room == 0x0b:
            if capture_doors:
                layout, collision = labels["wRoomLayout"][1], labels["wRoomCollisions"][1]
                write("wScreenTransitionState", 2)
                run(("resetCamera", 0))
                patches = {}
                def capture_tile(tile):
                    value = memory[layout + tile]
                    saved = BytesIO()
                    emulator.save_state(saved)
                    run(("generateVramTilesWithRoomChanges", 0))
                    pixels = tile_patch(tile)
                    saved.seek(0)
                    emulator.load_state(saved)
                    if value in patches and patches[value] != pixels:
                        raise RuntimeError(f"Native shutter tile {value:02x} inconsistent after reuse.")
                    patches[value] = pixels

                capture_tile(0x07)
                capture_tile(0x50)
                for tick in range(1, 58):
                    memory[0xffa3] = 0
                    if read("wPaletteThread_mode") > 0x0e:
                        write("wPaletteThread_mode", 0)
                    if tick == 40:
                        write("wNumEnemies", 0)
                        for slot in range(0xd080, 0xe000, 0x100):
                            if memory[1, slot+1] == 0x43:
                                memory[1, slot] = 0
                    control(tick, 0x10 if tick <= 31 else 0)
                    run(("screenTransitionState2", 0), ("updateCamera", 0))
                    if tick == 25:
                        if (memory[layout+0x50], memory[collision+0x50]) != (0x7b, 15):
                            raise RuntimeError("The original west shutter did not close.")
                        capture_tile(0x50)
                    if tick == 51:
                        if any(memory[layout+i] != 0xa0 or memory[collision+i] != 15 for i in (0x07,0x50)):
                            raise RuntimeError("The original shutter art did not change ahead of solidity.")
                if any(memory[collision+i] != 0 for i in (0x07,0x50)):
                    raise RuntimeError("The original doors did not clear solidity after opening.")
                capture_tile(0x07)
                packed = b"".join(bytes((tile,)) + pixels for tile, pixels in sorted(patches.items()))
                print("Native dungeon shutter tiles SHA-256:", sha256(packed).hexdigest())
                return b"ORSH" + bytes((1, len(patches))) + packed

            slots = [slot for slot in range(0xd080, 0xe000, 0x100)
                     if memory[1, slot] and memory[1, slot+1] == 0x43]
            positions = [(memory[1, slot+13], memory[1, slot+11]) for slot in slots]
            if positions != [(0x88, 0x48), (0x48, 0x58), (0x78, 0x58)]:
                raise RuntimeError(f"Native Gel placement changed: {positions}.")
            if bytes(memory[0xff94:0xff96]) != bytes.fromhex("1873"):
                raise RuntimeError("The Gel shuffle did not advance to the original RNG state.")
            def trace_pose(slot, raw, animation, art):
                address = raw[0x1e:0x20]
                poses = art.setdefault(animation, {})
                if address not in poses:
                    saved = BytesIO()
                    emulator.save_state(saved)
                    for other in slots:
                        if other != slot:
                            memory[1, other+0x1a] = 0
                    memory[1, slot+11] = 0x48
                    memory[1, slot+13] = 0x78
                    memory[1, slot+14:slot+16] = [0, 0]
                    poses[address] = picture(0x78, 0x48, hide_link_sprite=True)
                    saved.seek(0)
                    emulator.load_state(saved)
                return animation + list(poses).index(address)

            stable = BytesIO()
            emulator.save_state(stable)
            trace, art = bytearray(), {}
            for tick in range(512):
                write("wFrameCounter", tick & 255)
                run(("setEnemyTargetToLinkPosition", 0), ("updateEnemies", 0))
                trace.extend(memory[0xff94:0xff96])
                for slot in slots:
                    raw = bytes(memory[1, slot:slot+48])
                    animation = 2 if raw[4] == 10 else 0
                    pose = trace_pose(slot, raw, animation, art)
                    trace.extend(raw[10:16] + raw[0x14:0x16] + raw[4:5] + raw[6:7] + raw[9:10])
                    trace.extend((pose, raw[0x20]))
            print("Native Gel motion SHA-256:", sha256(trace).hexdigest())
            print("Native Gel motion art SHA-256:", sha256(b"".join(list(art[0].values()) + list(art[2].values()))).hexdigest())

            stable.seek(0)
            emulator.load_state(stable)
            run(("setEnemyTargetToLinkPosition", 0), ("updateEnemies", 0))
            contact_start = BytesIO()
            emulator.save_state(contact_start)
            latch = bytearray()
            for scenario in ("hit", "miss", "pulse"):
                contact_start.seek(0)
                emulator.load_state(contact_start)
                for other in slots[1:]:
                    memory[1, other] = 0
                first = slots[0]
                memory[1, LINK+10:LINK+14] = [0x80, 0x48, 0x80, 0x90 if scenario == "miss" else 0x8f]
                set_link("collisionType", 0x80)
                write("wScreenTransitionState", 2)
                for tick in range(1, 161):
                    key = (0x10 if 4 < tick < 26 else 0) | int(scenario == "pulse" and tick > 4 and tick % 2 == 0)
                    write("wKeysPressed", key)
                    write("wFrameCounter", tick)
                    run(("updateSpecialObjects", 0), ("setEnemyTargetToLinkPosition", 0), ("updateEnemies", 0),
                        ("updateInteractions", 0), ("updateChangedTileQueue", 0), ("screenTransitionState2", 0),
                        ("updateCamera", 0), ("checkEnemyAndPartCollisionsIfTextInactive", 0))
                    raw = bytes(memory[1, first:first+48])
                    animation = 4 if raw[4] == 13 else 2 if raw[4] == 10 else 0
                    pose = trace_pose(first, raw, animation, art)
                    gates = int(bool(read("wLinkImmobilized") & 32)) | (int(bool(read("wccd8") & 32)) << 1)
                    latch.extend(bytes((key,)) + bytes(memory[1, LINK+10:LINK+14]) +
                                 bytes((read("wLinkHealth"), memory[1, LINK+9], gates)))
                    latch.extend(raw[10:16] + raw[0x14:0x16] + bytes((raw[4], raw[6], raw[7], raw[9],
                                 pose, raw[0x20], int(bool(raw[0x24] & 128)), raw[0x1a] & 7)))
                    latch.extend(memory[0xff94:0xff96])
            contact_start.seek(0)
            emulator.load_state(contact_start)
            for other in slots[1:]:
                memory[1, other] = 0
            write("wNumEnemies", 1)
            write("wInventoryA", 5)
            write("wSwordLevel", 1)
            memory[1, LINK+10:LINK+14] = [0x80, 0x58, 0x80, 0x88]
            set_link("direction", 0)
            set_link("collisionType", 0x80)
            defeat, smoke_frames = bytearray(), {}
            for tick in range(60):
                write("wFrameCounter", tick)
                write("wKeysPressed", int(tick == 0))
                run(("updateSpecialObjects", 0), ("updateItems", 0), ("setEnemyTargetToLinkPosition", 0),
                    ("updateEnemies", 0), ("updateParts", 0), ("loadLinkAndCompanionAnimationFrame", 0),
                    ("updateItemsPost", 0), ("checkEnemyAndPartCollisionsIfTextInactive", 0))
                actor = bytes(memory[1, slots[0]:slots[0]+0x40])
                part = next((address for address in range(0xd0c0,0xe000,0x100)
                             if memory[1,address] and memory[1,address+1] == 2), None)
                defeat.extend(bytes((int(actor[0] != 0),)) + actor[10:14] +
                              bytes((actor[4], actor[6], actor[0x29], actor[0x2b], actor[0x2d], read("wNumEnemies"))))
                if part is None:
                    defeat.extend(bytes((0xff, 0, 0, 0, 0, 0)))
                else:
                    pointer = bytes(memory[1,part+0x22:part+0x24])
                    frame = smoke_frames.setdefault(pointer, len(smoke_frames))
                    defeat.extend(bytes((frame, memory[1,part+0x1c] & 1)) + bytes(memory[1,part+10:part+14]))
            if len(smoke_frames) != 7:
                raise RuntimeError("The original Gel defeat did not produce its full smoke sequence.")
            print("Native Gel defeat SHA-256:", sha256(defeat).hexdigest())
            if [len(art.get(i, {})) for i in (0, 2, 4)] != [2, 2, 4]:
                raise RuntimeError("The original Gel did not exercise the eight expected art poses.")
            pixels = b"".join(pixel for i in (0, 2, 4) for pixel in art[i].values())
            print("Native Gel latch SHA-256:", sha256(latch).hexdigest())
            print("Native Gel art SHA-256:", sha256(pixels).hexdigest())
            return b"ORGE" + bytes((3, 8)) + pixels + trace + latch + defeat

        if room == 0x0a:
            slots = [slot for slot in range(0xd080, 0xe000, 0x100)
                     if memory[1, slot] and memory[1, slot+1] == 0x32]
            positions = [(memory[1, slot+13], memory[1, slot+11]) for slot in slots]
            if positions != [(0x88, 0x48), (0x18, 0x28), (0x48, 0x68)]:
                raise RuntimeError(f"Native Keese placement changed: {positions}.")
            if verify_east:
                set_link("collisionType", 0x80)
                write("wScreenTransitionState", 2)
                write("wScreenOffsetY", 0xa0)  # two incoming north scrolls in the circular tile map
                run(("resetCamera", 0))
                layout, collision = labels["wRoomLayout"][1], labels["wRoomCollisions"][1]
                steps = (0x40,)*38 + (0x20,)*16 + (0x40,)*8 + (0x10,)*60 + (0x20,)*8 + (0x40,)*40 + (0x10,)*119
                trace, patches, sprite = bytearray(), [], None
                for tick, key in enumerate(steps, 1):
                    control((tick - 1) & 255, key)
                    run(("screenTransitionState2", 0), ("updateCamera", 0),
                        ("checkEnemyAndPartCollisionsIfTextInactive", 0))
                    requested = bool(read("wScrollMode") & 4)
                    moving = bytes(memory[1, BLOCK+10:BLOCK+14]) if memory[1, BLOCK] else bytes(4)
                    trace.extend(bytes(memory[1, LINK+10:LINK+14]) +
                                 bytes(memory[layout+i] for i in (0x76, 0x77, 0x78)) +
                                 bytes(memory[collision+i] for i in (0x77, 0x78)) + moving)
                    if requested != (tick == len(steps)) or read("wLinkHealth") != 12:
                        raise RuntimeError(f"Native east approach diverged at {tick}.")
                    if tick in (87, 118):
                        saved = BytesIO()
                        emulator.save_state(saved)
                        patches.append(tile_patch(0x77 if tick == 87 else 0x78))
                        if tick == 87:
                            for slot in slots:
                                memory[1, slot+0x1a] = 0
                            sprite = picture(memory[1, BLOCK+13], memory[1, BLOCK+11], camera_y=32, hide_link_sprite=True)
                        saved.seek(0)
                        emulator.load_state(saved)
                actual = sha256(trace).hexdigest()
                if actual != "a2c28a8fd620dded3454aeed14ceb68df3ae305e39163ab84b960b2d7674a595":
                    raise RuntimeError(f"Native east approach trace changed: {actual}.")
                print("Native east approach:", actual)
                return b"".join(patches) + sprite

            snapshot = BytesIO()
            emulator.save_state(snapshot)
            for x, name, digest in (
                    (0x90, "hit", "5f97941797306d4868ae201dd7b6ca40611a38e382fa38fa0d481f190b844f35"),
                    (0x94, "miss", "d502bfcbf1f27d95b5d2e889895ac3b80085e2ee60347ff8a464318c2234bad9")):
                snapshot.seek(0)
                emulator.load_state(snapshot)
                control(0, 0)
                for other in slots[1:]:
                    memory[1, other] = 0
                write("wNumEnemies", 1)
                memory[1, LINK+10:LINK+14] = [0x80, 0x48, 0x80, x]
                set_link("direction", 3)
                set_link("health", 1)
                set_link("collisionType", 0x80)
                contact = bytearray()
                for tick in range(18):
                    control(tick, 0)
                    run(("checkEnemyAndPartCollisionsIfTextInactive", 0))
                    link = bytes(memory[1, LINK:LINK+0x40])
                    contact.extend(link[10:14] + bytes((read("wLinkHealth"), link[0x25])) + link[0x2b:0x2e])
                if sha256(contact).hexdigest() != digest:
                    raise RuntimeError(f"Native Keese {name} contact trace changed: {sha256(contact).hexdigest()}.")
                print("Native Keese contact", name, "SHA-256:", digest)
            snapshot.seek(0)
            emulator.load_state(snapshot)
            # Isolated L1 tap against an actual ordinary Keese. Start one
            # tile below it without changing native contact or item routines.
            control(0, 0)
            for other in slots[1:]:
                memory[1, other] = 0
            write("wNumEnemies", 1)
            write("wSwordLevel", 1)
            write("wInventoryA", 5)
            memory[1, LINK+10:LINK+14] = [0x80, 0x58, 0x80, 0x88]
            set_link("direction", 0)
            set_link("health", 1)
            set_link("collisionType", 0x80)
            defeat, smoke_poses, frames = bytearray(), {}, {}
            for tick in range(60):
                write("wFrameCounter", tick)
                write("wKeysPressed", int(tick == 0))
                run(("updateSpecialObjects", 0), ("updateItems", 0), ("setEnemyTargetToLinkPosition", 0),
                    ("updateEnemies", 0), ("updateParts", 0), ("loadLinkAndCompanionAnimationFrame", 0),
                    ("updateItemsPost", 0), ("checkEnemyAndPartCollisionsIfTextInactive", 0))
                actor = bytes(memory[1, slots[0]:slots[0]+0x40])
                part = next((address for address in range(0xd0c0,0xe000,0x100)
                             if memory[1,address] and memory[1,address+1] == 2), None)
                frame = 0xff
                if part is not None:
                    pointer = bytes(memory[1,part+0x22:part+0x24])
                    frame = frames.setdefault(pointer, len(frames))
                    if (frame, 0) not in smoke_poses:
                        saved_flags = memory[1,part+0x1c]
                        visible = memory[1, LINK + 0x1a]
                        memory[1, LINK + 0x1a] = 0
                        for palette in range(2):
                            memory[1,part+0x1c] = (saved_flags & 0xfe) | palette
                            smoke_poses[frame, palette] = picture(memory[1,part+13], memory[1,part+11], 32, 16)
                        memory[1,part+0x1c] = saved_flags
                        memory[1, LINK + 0x1a] = visible
                defeat.extend(bytes((int(actor[0] != 0),)) + actor[10:14] +
                              bytes((actor[0x29], actor[0x2b], actor[0x2c], actor[0x2d],
                                     read("wNumEnemies"), frame)))
            if len(frames) != 7:
                raise RuntimeError(f"The native Keese defeat emitted {len(frames)} smoke frames.")
            puff = b"".join(smoke_poses[frame, palette] for frame in range(7) for palette in range(2))
            print("Native Keese sword defeat SHA-256:", sha256(defeat).hexdigest())
            print("Native Ages death puff SHA-256:", sha256(puff).hexdigest())
            snapshot.seek(0)
            emulator.load_state(snapshot)
            artwork, trace = [], bytearray()
            hit = None
            bank, address = labels["applyDamageToLink@damageTypeTable"]
            response = bytes(memory[bank, address + 5:address + 7])
            for tick in range(650):
                control(tick & 255, 0)
                trace.extend((memory[0xff94], memory[0xff95]))
                for slot in slots:
                    trace.extend(memory[1, slot+10:slot+14])
                    trace.extend(memory[1, slot+i] for i in (4, 6, 9, 0x1e, 0x20))
                if tick == 0:
                    hit = bytes(memory[1, slots[0]+0x26:slots[0]+0x29]) + response
                    if hit != bytes((4, 6, 0xfc, 0x22, 0x0f)):
                        raise RuntimeError(f"Native Keese contact rule differed: {hit.hex()}.")
                if tick in (0, 32):
                    visibility = [memory[1, slot+0x1a] for slot in slots[1:]]
                    for slot in slots[1:]:
                        memory[1, slot+0x1a] = 0
                    artwork.append(picture(memory[1, slots[0]+13], memory[1, slots[0]+11]))
                    for slot, previous in zip(slots[1:], visibility):
                        memory[1, slot+0x1a] = previous
            print("Native Keese trace SHA-256:", sha256(trace).hexdigest())
            print("Native Keese art SHA-256:", sha256(b"".join(artwork)).hexdigest())
            return (b"ORKE" + bytes((3, 4, room)) + hit + b"".join(artwork) + trace + defeat,
                    b"ORDP" + bytes((1, 1)) + puff)

        if room == 0x0c:
            indices = (0x47, 0x37, 7)
            layout, collision = labels["wRoomLayout"][1], labels["wRoomCollisions"][1]
            write("wScreenTransitionState", 2)
            steps = (0x40,)*155 + (0x20,)*17 + (0x40,)*36 + (0x10,)*17 + (0x40,)*25
            raw, patches, sprite = bytearray(), [], None
            for tick, key in enumerate(steps, 1):
                control(tick, key)
                run(("screenTransitionState2", 0), ("updateCamera", 0))
                requested = bool(read("wScrollMode") & 4)
                raw.extend(bytes((key,)) + bytes(memory[1, LINK+10:LINK+14]) +
                           bytes(memory[layout+i] for i in indices) +
                           bytes((memory[collision+indices[-1]], read("wNumEnemies"), int(requested))))
                if requested != (tick == len(steps)):
                    raise RuntimeError(f"Native north shutter crossing differs at tick {tick}.")
                if tick == 105:
                    patches.append(tile_patch(indices[0]))
                    sprite = picture(0x78, memory[1, BLOCK+11], hide_link_sprite=True)
                elif tick in (136, 152):
                    patches.append(tile_patch(indices[len(patches)]))
            run(("getNextActiveRoom", 0))
            if read("wActiveRoom") != 0x0a or sprite is None or len(patches) != 3:
                raise RuntimeError("The original shutter did not open to the next room.")
            print("Native shutter trace SHA-256:", sha256(raw).hexdigest())
            print("Native shutter art SHA-256:", sha256(b"".join(patches) + sprite).hexdigest())
            return b"ORGW" + bytes((1, 4, room, len(steps))) + b"".join(patches) + sprite + raw

        if room == 8 and capture_button:
            layout, collision = labels["wRoomLayout"][1], labels["wRoomCollisions"][1]
            write("wScreenTransitionState", 2)
            run(("resetCamera", 0))
            indices = (0x87, 0x77, 0x4b, 0x3b, 0x4c, 0x4d, 0x17, 0x57)
            inputs = ((0x40,64),(0x10,64),(0x80,20),(0x10,32),(0x40,48),(0x20,32),
                      (0x40,100),(0x10,60),(0x40,46),(0x20,80),(0,30))
            trace, tiles, puff = bytearray(), [], []
            for tick, key in enumerate((key for key, length in inputs for _ in range(length)), 1):
                memory[0xffa3] = 0
                control(tick & 255, key)
                run(("screenTransitionState2", 0), ("updateCamera", 0))
                block_xy = (bytes(memory[1, BLOCK+10:BLOCK+14])
                         if memory[1,BLOCK] and memory[1,BLOCK+1] == 0x14 else bytes(4))
                has_puff = any(memory[1, slot] == 0x81 and memory[1,slot+1] == 5
                              for slot in range(0xd040,0xe000,0x100))
                trace.extend(bytes((key,)) + bytes(memory[1,LINK+10:LINK+14]) + block_xy +
                             bytes(memory[layout+i] for i in indices) + bytes(memory[collision+i] for i in indices) +
                             bytes((read("wActiveTriggers"),int(has_puff),read("wLinkHealth"))))
                if tick in (543,562) or has_puff:
                    saved = BytesIO()
                    emulator.save_state(saved)
                    if tick in (543,562):
                        tiles.append(tile_patch(0x17 if tick == 543 else 0x57))
                    if has_puff:
                        puff.append(picture(0x78, 0x58, hide_link_sprite=True))
                    saved.seek(0)
                    emulator.load_state(saved)
            if len(puff) != 19 or len(tiles) != 2 or read("wLinkHealth") != 12:
                raise RuntimeError(f"Native pressure chest differs: tiles={len(tiles)}, puff={len(puff)}.")
            approach = ((0x10,80),(0x80,85),(0x10,12),(0x80,48),(0x20,32),(0x40,19),
                        (0x20,144),(0x40,46),(0x20,16),(0x40,32),(0x10,16),(0x40,32),
                        (0x10,32),(0x80,48),(0x10,48),(0x20,16),(0x80,32),(0x10,16),
                        (0x40,14),(1,1),(0,33))
            chest_route = bytearray()
            key_index = labels["wDungeonSmallKeys"][1] + read("wDungeonIndex")
            slot = labels["w1ReservedInteraction0"][1]
            for tick, key in enumerate((key for key, length in approach for _ in range(length)), 577):
                memory[0xffa3] = 0
                control(tick & 255, key)
                run(("screenTransitionState2", 0), ("updateCamera", 0))
                item_y = bytes(memory[1, slot+10:slot+12]) if memory[1, slot+5] else bytes(2)
                chest_route.extend(bytes((key,)) + bytes(memory[1,LINK+10:LINK+14]) + item_y +
                                   bytes((memory[layout+0x57], memory[key_index], bool(read("wTextIsActive")))))
            if (tick != 1378 or chest_route[-10:] != bytes.fromhex("00006200780048f00101") or
                    (read("wTextIndexH"), read("wTextIndexL")) != (4, 0x1a)):
                raise RuntimeError(f"Native chest award proof ended unexpectedly at {tick}: {chest_route[-10:].hex()}.")
            print("Native chest approach and opening SHA-256:", sha256(chest_route).hexdigest())
            art = b"".join(tiles)
            print("Native pressure chest route SHA-256:", sha256(trace).hexdigest())
            print("Native pressure chest art SHA-256:", sha256(art).hexdigest())
            return b"ORPC\x03" + art + trace + chest_route, b"".join(puff)

        if room == 8:
            # Exercise the same native motion in a second room and on a
            # different axis, without relying on the staircase script.
            layout, collision = labels["wRoomLayout"][1], labels["wRoomCollisions"][1]
            indices = (0x4b, 0x3b)
            if tuple(memory[layout + i] for i in indices) != (0x1c, 0xa0):
                raise RuntimeError("The northbound push fixture does not contain its original floor block.")
            raw = bytes(memory[collision:collision + 192])
            native_collision = b"ORCL" + bytes((1, 1, 4, room, 12, read("wTilesetLayout"),
                                                  read("wTilesetGfx"), read("wTilesetPalette"))) + raw
            keys = (0,) * 4 + (0x40,) * 75 + (0,) * 10
            data = bytearray()
            for tick, key in enumerate(keys):
                control(tick, key)
                data.extend(bytes((key,)) + bytes(memory[1, LINK + 10:LINK + 14]) +
                            bytes(memory[1, BLOCK + 10:BLOCK + 14]) +
                            bytes(memory[layout + i] for i in indices) +
                            bytes(memory[collision + i] for i in indices))
            if tuple(memory[layout + i] for i in indices) != (0xa0, 0x1d):
                raise RuntimeError("The northbound native block did not settle on its destination.")
            print("Native second-room block trace SHA-256:", sha256(data).hexdigest())
            return b"ORNP" + bytes((1, 4, room, x, y, facing, *indices, len(keys))) + native_collision + data

        start = BytesIO()
        emulator.save_state(start)
        rooms, artwork, captured = [], [], []
        arrival = None
        inputs = (
            (0,) * 4 + (0x10,) * 86 + (0,) + (0x40,) * 15,
            (0,) * 4 + (0x10,) * 20 + (0,) * 3 + (0x10,) * 88,
            (0,) * 100,
        )
        indices = (0x2a, 0x2b, 0x1a)
        layout, collision = labels["wRoomLayout"][1], labels["wRoomCollisions"][1]
        for scenario, keys in enumerate(inputs):
            start.seek(0)
            emulator.load_state(start)
            trace = bytearray()
            for tick, key in enumerate(keys):
                control(tick, key, check_warp=True)
                block_xy = bytes(memory[1, BLOCK + 10:BLOCK + 14])
                puff = any(memory[1, slot] == 0x81 and memory[1, slot + 1] == 5
                           for slot in range(0xd240, 0xe000, 0x100))
                trace.extend(bytes((key,)) + bytes(memory[1, LINK + 10:LINK + 14]) + block_xy +
                             bytes(memory[layout + i] for i in indices) +
                             bytes(memory[collision + i] for i in indices) +
                             bytes((read("wNumEnemies"), memory[labels["wGroup4RoomFlags"][1] + 9],
                                    int(puff), int(read("wScrollMode") == 0))))
                if scenario == 0:
                    if tick in (30, 61, 79):
                        rooms.append(tile_patch(indices[len(rooms)]))
                        if tick == 30:
                            artwork.append(picture(0xa8, 0x26, hide_link_sprite=True))
                    if puff:
                        artwork.append(picture(0xa8, 0x18, hide_link_sprite=True))
            captured.append(bytes((len(keys),)) + trace)
            if scenario == 0:
                arrival = descend()
                if verify_reward_route:
                    verify_reward_and_return()
        if len(rooms) != 3 or len(artwork) != 20:
            raise RuntimeError(f"Native room patch or smoke duration changed: {len(rooms)}, {len(artwork)}.")
        image = b"".join(rooms + artwork)
        trace = b"".join(captured)
        print("Native pushblock PPU SHA-256:", sha256(image).hexdigest())
        print("Native pushblock trace SHA-256:", sha256(trace).hexdigest())
        if arrival is None:
            raise RuntimeError("Missing native descent arrival.")
        print("Native stair arrival:", arrival.hex())
        tileset = bytes(read(field) for field in FIELDS)
        return b"ORPB" + bytes((1, 4, 9, len(inputs))) + image + trace + arrival, tileset
    finally:
        emulator.stop(save=False)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ages", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--verify-reward-route", action="store_true")
    parser.add_argument("--verify-east-route", action="store_true")
    args = parser.parse_args()
    if version("pyboy") != "2.9.0":
        raise RuntimeError("Install the pinned PyBoy 2.9.0 dependency.")
    source = args.ages.read_bytes()
    if len(source) != 0x100000 or md5(source, usedforsecurity=False).hexdigest() != ROM_MD5:
        raise ValueError("Ages ROM does not match the pinned build.")
    symbols = args.ages.with_suffix(".sym").read_text(encoding="utf-8")
    with tempfile.TemporaryDirectory() as work:
        rom = Path(work) / "ages.gbc"
        rom.write_bytes(source)
        pack, tileset = capture(rom, symbols, verify_reward_route=args.verify_reward_route)
        north = capture(rom, symbols, room=8)
        button, chest_puff = capture(rom, symbols, room=8, capture_button=True)
        stair_puff_start = 8 + 3*16*16*3 + SIZE*SIZE*4
        if chest_puff != pack[stair_puff_start:stair_puff_start+len(chest_puff)]:
            raise RuntimeError("The original chest and stair reveal puffs differ.")
        print("Native shared reveal puff SHA-256:", sha256(chest_puff).hexdigest())
        shared_art = b"ORBA\x01\x01" + tileset + pack[8 + 3*16*16*3:stair_puff_start] + chest_puff
        print("Native floor part tileset:", tileset.hex())
        shutter = capture(rom, symbols, room=0x0c)
        keese, puff = capture(rom, symbols, room=0x0a)
        gels = capture(rom, symbols, room=0x0b)
        doors = capture(rom, symbols, room=0x0b, capture_doors=True)
        if args.verify_east_route:
            east_art = capture(rom, symbols, room=0x0a, verify_east=True)
            east_reference = shutter[8:8+2*16*16*3] + shutter[8+3*16*16*3:8+3*16*16*3+SIZE*SIZE*4]
            if east_art != east_reference:
                raise RuntimeError(f"Native east floor-block art differs: {sha256(east_art).hexdigest()} vs {sha256(east_reference).hexdigest()}.")
            print("Native east floor block shares both metatile patches and moving OBJ pixels.")
    args.output.mkdir(parents=True, exist_ok=True)
    for name, content in (("ages-floor-parts.orba", shared_art), ("ages-maku-push.orpb", pack), ("ages-maku-push-north.ornp", north),
                          ("ages-maku-shutter.orgw", shutter), ("ages-keese.orke", keese), ("ages-enemy-defeat.ordp", puff), ("ages-gels.orge", gels), ("ages-dungeon-shutters.orsh", doors), ("ages-pressure-chest.orpc", button)):
        target = args.output / name
        temporary = target.with_suffix(".tmp")
        temporary.write_bytes(content)
        temporary.replace(target)


if __name__ == "__main__":
    main()
