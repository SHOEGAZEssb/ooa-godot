"""Capture native dialogue and chest presentations from the pinned Oracle ROMs."""

import argparse
from hashlib import md5, sha256
from importlib.metadata import version
from io import BytesIO
from pathlib import Path
import re
import struct
import tempfile
import zlib
from native_sound_queue import pack_text_audio

from pyboy import PyBoy

ROM_MD5 = "c4639cc61c049e5a085526bb6cac03bb"
SEASONS_MD5 = "d109f98637a19c57af16c5e5396a8d51"
PROGRAM = 0xc2c0
LEFT, WIDTH, HEIGHT = 8, 144, 40
LINK = 0xd000


SCENES = {
    "advice": (0x38, 0, 9, 3, 80),
    "first-sword": (6, 4, 4, 0x1c, None),
    "title": (4, 4, 6, 0, 8),
    "cave-keese": (4, 4, 0, 0, None),
    "past-title": (0x0d, 4, 6, 0x0d, 8),
    "moonlit-title": (0x66, 4, 6, 0x03, 8),
    "crystal-break": (0x5d, 4, 0x16, 0x00, None),
    "crystal-finale": (0x63, 4, 0x16, 0x01, None),
    "rupees": (5, 4, 4, 5, 79),
    "small-key": (8, 4, 4, 0x1a, 78),
    "heart-piece": (6, 4, 4, 0x17, None),
    "saved-sprout": (0x38, 1, 9, 0xd5, None),
    "rescue-warning": (0x38, 1, 9, 0xd1, None),
    "rescue-clear": (0x38, 1, 9, 0xd2, None),
    "rescue-thanks": (0x38, 1, 9, 0xd3, None),
    "rescue-farewell": (0x38, 1, 9, 0xd6, None),
    "rescue-departure": (0x38, 1, 9, 0xd4, None),
    "rescue-opening-taunt": (0x38, 1, 0x16, 0x02, None),
    "rescue-opening-plea": (0x38, 1, 9, 0xd0, None),
    "rescue-opening-challenge": (0x38, 1, 0x16, 0x03, None),
}


def capture(rom, symbols, scene, return_only=False):
    room, group, text_high, text_low, expected_top = SCENES[scene]
    labels = {name: (int(bank, 16), int(address, 16)) for bank, address, name in re.findall(
        r"^([0-9a-f]{2}):([0-9a-f]{4}) (\S+)$", symbols, re.M)}
    labels.update({name: (0, int(address, 16))
                   for address, name in re.findall(r"^0000([0-9a-f]{4}) (\S+)$", symbols, re.M)})
    emulator = PyBoy(str(rom), window="null", cgb=True,
                     sound_emulated=False, log_level="ERROR")
    memory = emulator.memory

    def write(name, value):
        memory[labels[name][1]] = value

    def run(*routines, boot=False):
        code = [0xf3, 0x31, 0x10, 0xc1, 0xaf, 0xe0, 0x40, 0x3e, 1, 0xe0, 0x70]
        for routine, arg in routines:
            bank, address = labels[routine]
            code.extend((0x3e, bank or 1, 0xe0, 0x97, 0xea, 0, 0x20, 0x16, 0xd0))
            if routine == "showText":
                code.extend((0x01, arg & 255, arg >> 8))
            else:
                code.extend((0x3e, arg))
            code.extend((0xcd, address & 255, address >> 8))
        code.extend((0x18, 0xfe))
        memory[PROGRAM:PROGRAM + len(code)] = code
        if boot:
            def start(_):
                write("wLinkObjectIndex", 0xd0)
                # Select the dynamic object-loading path.
                if scene in ("first-sword", "cave-keese"):
                    write("wLoadedObjectGfxIndex", 3)
                else:
                    write("wcc05", 3 if scene in ("small-key", "heart-piece", "saved-sprout") else 1)
                write("wActiveGroup", group)
                write("wActiveRoom", room)
                write("wLoadedTilesetLayout", 0xff)
                if scene not in ("first-sword", "cave-keese"):
                    write("wMakuTreeState", 1 if scene == "saved-sprout" else 4)
                    globals_at = labels["wGlobalFlags"][1]
                    memory[globals_at + 1] = 0x10  # Maku Tree disappeared
                    memory[globals_at + 2] = 0x04  # Maku Tree saved
                    memory[labels["wGroup1RoomFlags"][1] + 0x48] = 1
                emulator.register_file.PC = PROGRAM
            emulator.hook_register(0, 0x100, start, None)
        else:
            emulator.register_file.PC = PROGRAM
        for _ in range(120):
            emulator.tick(1, False)
            if emulator.register_file.PC == PROGRAM + len(code) - 2:
                return
        raise RuntimeError(f"Native dialogue fixture call did not return: {routines}")

    def text_pixels(top, camera_x, camera_y):
        bank, palette_at = labels["w2TilesetBgPalettes"]
        memory[0xff68] = 0x80
        for value in memory[bank, palette_at:palette_at + 64]:
            memory[0xff69] = value
        memory[0xff42] = camera_y
        memory[0xff43] = camera_x
        memory[0xff40] = 0x81  # LCD on, signed BG tile mode, no separate HUD
        emulator.tick(3, True)
        return emulator.screen.ndarray[top:top + HEIGHT, LEFT:LEFT + WIDTH, :3].tobytes()

    def load():
        run(("loadPaletteHeader", 0x0f), ("loadScreenMusicAndSetRoomPack", 0),
            ("loadTilesetData", 0), ("loadTilesetGraphics", 0), ("loadDungeonLayout", 0),
            ("loadTilesetAndRoomLayout", 0), ("loadRoomCollisions", 0),
            ("generateVramTilesWithRoomChanges", 0), ("initializeRoomBoundaryAndLoadAnimations", 0),
            ("initializeRoom", 0), boot=True)
        write("wDisabledObjects", 0)

    def offer(x, y, facing, keys):
        memory[1, LINK + 8] = facing
        memory[1, LINK + 11] = y
        memory[1, LINK + 13] = x
        write("wGameKeysJustPressed", keys)
        write("wKeysJustPressed", 0)
        run(("linkInteractWithAButtonSensitiveObjects", 0), ("updateInteractions", 0))
        return memory[labels["wTextIsActive"][1]] != 0

    def title_interaction(mode):
        memory[1, LINK] = 1
        memory[1, LINK + 8] = 0
        memory[1, LINK + 11] = 0xb0
        memory[1, LINK + 13] = 0x78
        memory[1, LINK + 0x26:LINK + 0x28] = [6, 6]
        write("wScrollMode", mode)
        run(("updateInteractions", 0))
        for y in range(0xaf, 0x94, -1):
            memory[1, LINK + 11] = y
            write("wScrollMode", 0)
            run(("updateInteractions", 0))
            if memory[labels["wTextIsActive"][1]]:
                return y
        return None

    def reward_picture(x=0x88, y=0x48, visible=0xd024):
        # The room's actual producer has already loaded the collectible.
        # Publish only its native OAM over a transparent CGB mask.
        oam = labels["wOam"][1]
        saved = memory[1, visible]
        memory[1, visible] = 0
        write("hOamTail", 0)
        write("hCameraX", 0)
        write("hCameraY", 0)
        memory[oam:oam + 160] = [0] * 160
        run(("drawAllSpritesUnconditionally", 0))
        memory[1, visible] = saved
        if not memory[labels["hOamTail"][1]]:
            raise RuntimeError("The captured actor did not emit OAM.")
        memory[0, 0x97f0:0x9800] = [0] * 16
        memory[0, 0x9800:0x9c00] = [0x7f] * 1024
        memory[1, 0x9800:0x9c00] = [0] * 1024
        mask = bytes((248, 0, 248))
        memory[0xff68] = 0x80
        for value in (0x1f, 0x7c):
            memory[0xff69] = value
        bank, palette_at = labels["w2TilesetSprPalettes"]
        memory[0xff6a] = 0x80
        for value in memory[bank, palette_at:palette_at + 64]:
            memory[0xff6b] = value
        memory[0xfe00:0xfea0] = list(memory[oam:oam + 160])
        memory[0xff42] = 0
        memory[0xff43] = 0
        memory[0xff40] = 0x87
        emulator.tick(3, True)
        top, left = y + 16 - 12, x - 12
        rgb = emulator.screen.ndarray[top:top + 24, left:left + 24, :3].tobytes()
        rgba = b"".join(bytes(4) if rgb[i:i + 3] == mask else rgb[i:i + 3] + b"\xff"
                        for i in range(0, len(rgb), 3))
        if not any(rgba) or rgba[:4] != bytes(4):
            raise RuntimeError("The captured actor did not rasterize on a transparent mask.")
        return rgba

    def defer_text_thread():
        def defer_thread(_):
            # showText writes the real request; this test runs its thread
            # directly below rather than starting the scheduler mid-call.
            registers = emulator.register_file
            sp = registers.SP
            registers.PC = memory[sp] | (memory[sp + 1] << 8)
            registers.SP = sp + 2

        emulator.hook_register(*labels["threadRestart"], defer_thread, None)

    def reward_interaction():
        defer_text_thread()
        run(("loadCommonGraphics", 0))
        memory[1, LINK] = 1
        memory[1, LINK + 4] = 1
        memory[1, LINK + 8] = 1
        memory[1, LINK + 10:LINK + 14] = [0, 0x49, 0, 0x68]
        memory[1, LINK + 0x1a] = 0xc1
        memory[1, LINK + 0x24] = 0x80
        memory[1, LINK + 0x26:LINK + 0x28] = [6, 6]
        write("wLinkHealth", 12)
        write("wLinkMaxHealth", 12)
        write("wActiveRing", 0xff)
        write("wScrollMode", 1)
        run(("specialObjectSetOamVariables", 0), ("animateLinkStanding", 0), ("resetCamera", 0))
        trace = bytearray()
        art = None
        for tick in range(24):
            key = 0x10 if tick >= 3 else 0
            write("wKeysPressed", key)
            run(("updateSpecialObjects", 0), ("updateInteractions", 0), ("updateCamera", 0))
            cash = labels["wNumRupees"][1]
            flags = labels["wGroup4RoomFlags"][1] + room
            scripted = int(memory[1, 0xd240] != 0)
            reward = memory[1, 0xd344]
            text = memory[labels["wTextIsActive"][1]]
            trace.extend(bytes((key,)) + bytes(memory[1, LINK + 10:LINK + 14]) +
                         bytes((scripted, reward, memory[cash], memory[flags], text)))
            if tick == 2:
                art = b"ORRP" + bytes((1, 4, 5, 0x88, 0x48, 30)) + reward_picture()
                run(("resetCamera", 0))
            if tick == 22 and (not text or memory[cash] != 0x30 or memory[flags] & 0x20 == 0):
                raise RuntimeError("The native ground reward did not give 30 Rupees and set the room flag.")
        if art is None:
            raise RuntimeError("Missing Rupee art.")
        print("Native reward route SHA-256:", sha256(trace).hexdigest())
        return art + trace

    def chest_interaction():
        room_layout = labels["wRoomLayout"][1]
        chest = 0x57
        memory[1, LINK] = 1
        memory[1, LINK + 8] = 0
        memory[1, LINK + 11] = 0x62
        memory[1, LINK + 13] = 0x78
        memory[1, LINK + 0x26:LINK + 0x28] = [6, 6]
        write("wDungeonIndex", 13)
        write("wScrollMode", 0)
        # The pressure-switch route independently proves the reveal. For
        # the isolated item fixture begin on the resulting native tile.
        memory[room_layout + chest] = 0xf1
        memory[labels["wRoomCollisions"][1] + chest] = 15
        write("wGameKeysJustPressed", 1)
        run(("specialObjectUpdateAdjacentWallsBitset", 0), ("interactWithTileBeforeLink", 0))
        slot = labels["w1ReservedInteraction0"][1]
        keys = labels["wDungeonSmallKeys"][1] + 13
        if memory[room_layout + chest] != 0xf0 or bytes(memory[1, slot:slot + 4]) != b"\x81\x60\x30\x03":
            raise RuntimeError(f"Native chest did not spawn its small key: {memory[room_layout + chest]:02x}, " +
                               bytes(memory[1, slot:slot + 4]).hex())
        run(("updateInteractions", 0))
        for tick in range(1, 34):
            write("wPaletteThread_mode", 0)
            write("wKeysPressed", 0)
            write("wFrameCounter", tick)
            run(("updateSpecialObjects", 0), ("updateInteractions", 0))
            expected_y = 0x5000 - (tick - 1) * 0x40
            y = int.from_bytes(bytes(memory[1, slot + 10:slot + 12]), "little")
            if y != expected_y or memory[keys] != int(tick == 33):
                raise RuntimeError(f"Native chest small key differs on tick {tick}: y={y:#x}, keys={memory[keys]}, slot={bytes(memory[1, slot:slot+48]).hex()}.")
        run(("updateChangedTileQueue", 0))
        checkpoint = BytesIO()
        emulator.save_state(checkpoint)
        for bank, name in ((0, "w3VramTiles"), (1, "w3VramAttributes")):
            address = labels[name][1]
            memory[bank, 0x9800:0x9ac0] = list(memory[3, address:address + 704])
        address = labels["w2TilesetBgPalettes"][1]
        memory[0xff68] = 0x80
        for color in memory[2, address:address + 64]:
            memory[0xff69] = color
        memory[0xff42] = 0
        memory[0xff43] = 0x50
        memory[0xff40] = 0x81
        emulator.tick(3, True)
        tile = emulator.screen.ndarray[0x50:0x60, 0x20:0x30, :3].tobytes()
        key = reward_picture(0x78, 0x48)
        checkpoint.seek(0)
        emulator.load_state(checkpoint)
        print("Native chest tile/key sprite SHA-256:", sha256(tile + key).hexdigest())
        return b"ORCT\x01" + tile + key

    def fixed_keese():
        # Isolate ordinary enemy updates after the native room loader, with
        # a non-zero fixed seed to exercise independent flight and rebounds.
        slots = [slot for slot in range(0xd080, 0xe000, 0x100)
                 if memory[1, slot] and memory[1, slot + 1] == 0x32]
        if [(memory[1, slot + 13], memory[1, slot + 11]) for slot in slots] != [(72, 8), (88, 8), (72, 24), (88, 24)]:
            raise RuntimeError("The fixed Keese stream did not load in native object order.")
        write("wScrollMode", 1)
        write("wPaletteThread_mode", 0)
        run(("loadCommonGraphics", 0))
        rng = labels["hRng1"][1]
        seed = bytes((0x5a, 0x71))
        memory[rng:rng + 2] = seed
        trace, poses = bytearray(), []
        contact_start = BytesIO()
        for tick in range(400):
            write("wFrameCounter", tick & 255)
            run(("updateEnemies", 0))
            trace.extend(memory[rng:rng + 2])
            for slot in slots:
                trace.extend(memory[1, slot + 10:slot + 14])
                trace.extend(memory[1, slot + i] for i in (4, 6, 9))
                trace.extend(({0xdf: 0, 0x03: 1}[memory[1, slot + 0x1e]], memory[1, slot + 0x20]))
            if tick == 0:
                emulator.save_state(contact_start)
            if tick in (0, 32):
                snapshot = BytesIO()
                emulator.save_state(snapshot)
                for other in slots[1:]:
                    memory[1, other + 0x1a] = 0
                poses.append(reward_picture(memory[1, slots[0] + 13], memory[1, slots[0] + 11], visible=LINK+0x1a))
                snapshot.seek(0)
                emulator.load_state(snapshot)
        art = b"".join(poses)
        print("Native fixed Keese:", sha256(trace).hexdigest(), sha256(art).hexdigest())
        # Prove body contact with one naturally placed, resting actor. Keep
        # Link just inside/outside the native horizontal contact boundary.
        bank, response = labels["applyDamageToLink@damageTypeTable"]
        profile = bytes(memory[1, slots[2] + 0x26:slots[2] + 0x29]) + bytes(memory[bank, response + 5:response + 7])
        contact = bytearray()
        for x in (0x50, 0x54):
            contact_start.seek(0)
            emulator.load_state(contact_start)
            for slot in slots:
                if slot != slots[2]:
                    memory[1, slot:slot + 0x40] = [0] * 0x40
            write("wNumEnemies", 1)
            write("wLinkHealth", 12)
            write("wLinkMaxHealth", 12)
            write("wActiveRing", 0xff)
            write("wLinkObjectIndex", LINK >> 8)
            memory[1, LINK] = 1
            memory[1, LINK+4:LINK+6] = [1, 0]
            memory[1, LINK+8] = 3
            memory[1, LINK+10:LINK+14] = [0x80, 0x18, 0x80, x]
            memory[1, LINK+0x24] = 0x80
            memory[1, LINK+0x26:LINK+0x28] = [6, 6]
            for tick in range(18):
                write("wFrameCounter", tick)
                write("wKeysPressed", 0)
                run(("updateSpecialObjects", 0), ("updateEnemies", 0), ("updateInteractions", 0),
                    ("updateParts", 0), ("loadLinkAndCompanionAnimationFrame", 0),
                    ("updateChangedTileQueue", 0), ("checkEnemyAndPartCollisionsIfTextInactive", 0))
                link = bytes(memory[1, LINK:LINK+0x40])
                contact.extend(link[10:14] + bytes((memory[labels["wLinkHealth"][1]], link[0x25])) + link[0x2b:0x2e])
        print("Native Seasons Keese contact:", profile.hex(), sha256(contact).hexdigest(),
              "hit", contact[:9].hex(), "miss", contact[18*9:19*9].hex())
        contact_start.seek(0)
        emulator.load_state(contact_start)
        for slot in slots:
            if slot != slots[2]:
                memory[1, slot:slot + 0x40] = [0] * 0x40
        write("wNumEnemies", 1)
        write("wSwordLevel", 1)
        write("wInventoryB", 5)
        write("wLinkHealth", 12)
        write("wLinkMaxHealth", 12)
        write("wActiveRing", 0xff)
        write("wLinkObjectIndex", LINK >> 8)
        memory[1, LINK] = 1
        memory[1, LINK+4:LINK+6] = [1, 0]
        memory[1, LINK+8] = 0
        memory[1, LINK+10:LINK+14] = [0x80, 0x28, 0x80, 0x48]
        memory[1, LINK+0x24] = 0x80
        memory[1, LINK+0x26:LINK+0x28] = [6, 6]
        defeat, smoke_poses = bytearray(), {}
        for tick in range(60):
            write("wFrameCounter", tick)
            write("wKeysPressed", 2 if tick == 0 else 0)
            run(("updateSpecialObjects", 0), ("updateItems", 0), ("setEnemyTargetToLinkPosition", 0),
                ("updateEnemies", 0), ("updateParts", 0), ("loadLinkAndCompanionAnimationFrame", 0),
                ("updateItemsPost", 0), ("checkEnemyAndPartCollisionsIfTextInactive", 0))
            actor = bytes(memory[1, slots[2]:slots[2]+0x40])
            puff = next((p for p in range(0xd0c0,0xe000,0x100) if memory[1,p] and memory[1,p+1] == 2), None)
            frame = 0xff
            if puff is not None:
                pointer = bytes(memory[1,puff+0x22:puff+0x24])
                frame = smoke_poses.setdefault(pointer, len(smoke_poses))
            defeat.extend(bytes((int(actor[0] != 0),)) + actor[10:14] +
                          bytes((actor[0x29], actor[0x2b], actor[0x2c], actor[0x2d],
                                 memory[labels["wNumEnemies"][1]], frame)))
        if len(smoke_poses) != 7 or memory[labels["wNumEnemies"][1]] != 0:
            raise RuntimeError("The original sword fixture didn't produce the full enemy defeat.")
        print("Native Seasons Keese defeat:", sha256(defeat).hexdigest())
        # Re-run native admission with the actual defeated-room list intact.
        # Save enabled slot bits and locations to prove the skipped ordinal.
        def reload_positions():
            memory[1, 0xd080:0xe000] = [0] * (0xe000 - 0xd080)
            run(("initializeRoom", 0))
            return bytes(value for slot in range(0xd080, 0xe000, 0x100)
                         if memory[1, slot] and memory[1, slot + 1] == 0x32
                         for value in (memory[1, slot] >> 4 & 7, memory[1, slot + 13], memory[1, slot + 11]))

        tail = labels["wEnemiesKilledList"][1]
        remembered = next(memory[address + 1] for address in range(tail, tail + 16, 2) if memory[address] == 4)
        after_defeat = reload_positions()
        for room in range(0x10, 0x18):
            write("wActiveRoom", room)
            run(("addRoomToEnemiesKilledList", 0))
        write("wActiveRoom", 4)
        after_eviction = reload_positions()
        if remembered != 8 or after_defeat != bytes((1,72,8,2,88,8,4,88,24)) or \
                after_eviction != bytes((1,72,8,2,88,8,3,72,24,4,88,24)):
            raise RuntimeError(f"Original Keese memory changed: {remembered:02x} {after_defeat.hex()} {after_eviction.hex()}")
        memory_proof = bytes((remembered,)) + after_defeat + after_eviction
        print("Native Seasons kept/evicted Keese:", memory_proof.hex())
        return (b"ORFK\x04" + seed + bytes((len(slots),)) + struct.pack("<H", len(trace) // (2 + 9 * len(slots))) +
                art + trace + profile + contact + defeat + memory_proof)


    def sword_return_presentation():
        # This runs from the original awarded sword, after the real textbox pack
        # has already covered the page/close gates. Initialize Link's draw slot.
        write("wTextIsActive", 0)
        write("wPaletteThread_mode", 0)
        write("wLinkHealth", 12)
        write("wLinkMaxHealth", 12)
        write("wActiveRing", 0xff)
        memory[1, LINK] = 1
        memory[1, LINK+4:LINK+6] = [0, 0]
        flag = labels["wGroup4RoomFlags"][1] + 6
        offset = 0xc2ff  # wPaletteThread_fadeOffset, an assembler alias
        poses, picture_index, counters = [], bytearray(), bytearray()
        for tick in range(91):
            write("wFrameCounter", tick)
            write("wKeysPressed", 0)
            run(("updateSpecialObjects", 0), ("updateItems", 0), ("updateInteractions", 0),
                ("loadLinkAndCompanionAnimationFrame", 0), ("updateItemsPost", 0))
            child = next((p for p in range(0xd240,0xe000,0x100) if memory[1,p] and memory[1,p+1] == 0x60), None)
            if child is None:
                raise RuntimeError("The original chest did not spawn its sword presentation.")
            counters.extend(bytes((int(bool(memory[flag] & 0x20)), memory[labels["wWarpTransition2"][1]],
                                   memory[1,child+4], memory[1,child+5], memory[labels["wcc63"][1]])))
            checkpoint = BytesIO()
            emulator.save_state(checkpoint)
            oam = labels["wOam"][1]
            write("hOamTail", 0)
            write("hCameraX", 0)
            write("hCameraY", 0)
            memory[oam:oam+160] = [0]*160
            run(("drawAllSpritesUnconditionally", 0))
            memory[0,0x97f0:0x9800] = [0]*16
            memory[0,0x9800:0x9c00] = [0x7f]*1024
            memory[1,0x9800:0x9c00] = [0]*1024
            memory[0xff68] = 0x80
            for value in (0x1f, 0x7c):
                memory[0xff69] = value
            bank, palette = labels["w2TilesetSprPalettes"]
            memory[0xff6a] = 0x80
            for value in memory[bank,palette:palette+64]:
                memory[0xff6b] = value
            memory[0xfe00:0xfea0] = list(memory[oam:oam+160])
            memory[0xff42] = memory[0xff43] = 0
            memory[0xff40] = 0x87
            emulator.tick(3, True)
            rgb = emulator.screen.ndarray[34:98,88:152,:3].tobytes()
            rgba = b"".join(bytes(4) if rgb[i:i+3] == bytes((248,0,248)) else rgb[i:i+3] + b"\xff"
                            for i in range(0,len(rgb),3))
            checkpoint.seek(0)
            emulator.load_state(checkpoint)
            if not any(rgba):
                raise RuntimeError("The original sword presentation did not emit visible pixels.")
            if rgba not in poses:
                poses.append(rgba)
            picture_index.append(poses.index(rgba))
            if bool(memory[flag] & 0x20) != (tick == 90):
                raise RuntimeError(f"Native room flag changed at update {tick+1}.")

        if [memory[labels[key][1]] for key in ("wWarpDestGroup", "wWarpDestRoom", "wWarpTransition", "wWarpDestPos", "wWarpTransition2")] != [0x80,0xd4,0,0x54,0x83]:
            raise RuntimeError("The original first-sword destination changed.")
        run(("applyWarpTransition2",0))
        out = bytearray()
        while memory[labels["wPaletteThread_mode"][1]] and len(out) < 126:
            run(("paletteFadeHandler",0))
            out.append(memory[offset] if memory[labels["wPaletteThread_mode"][1]] else 31)
        if len(out) != 125:
            raise RuntimeError("The original outgoing white fade changed.")
        run(("cutscene03",0))
        dest = bytes(memory[labels[key][1]] for key in ("wActiveGroup","wActiveRoom","wTilesetLayoutGroup","wRoomStateModifier"))
        if dest != bytes((0,0xd4,3,3)) or bytes(memory[1,LINK+10:LINK+14]) != bytes((0,0x58,0,0x48)):
            raise RuntimeError("The original direct warp landed in a different room or position.")
        incoming = bytearray()
        while memory[labels["wPaletteThread_mode"][1]] and len(incoming) < 34:
            run(("paletteFadeHandler",0))
            incoming.append(memory[offset])
        if len(incoming) != 33:
            raise RuntimeError("The original incoming white fade changed.")
        data = bytes((len(poses),))+picture_index+b"".join(poses)+counters+out+incoming
        print("Native scripted sword return:", sha256(data).hexdigest(), "poses", len(poses), "fade", len(out),len(incoming))

        # Complete native entrance initialization without changing the inventory.
        for _ in range(3):
            run(("cutscene00", 0))
        slot_a, slot_b, level = (memory[labels[key][1]] for key in ("wInventoryA","wInventoryB","wSwordLevel"))
        if (slot_a, slot_b, level) != (0, 5, 1):
            raise RuntimeError("The sword did not equip in the original empty B slot.")
        equipment = bytearray((slot_a, slot_b, level))
        parent = labels["w1ParentItem2"][1]
        for tick, key in enumerate([0x80]*3 + [1,0,2] + [0]*22):
            write("wFrameCounter", tick)
            write("wKeysPressed", key)
            run(("updateSpecialObjects", 0), ("updateItems", 0), ("loadLinkAndCompanionAnimationFrame", 0), ("updateItemsPost", 0))
            active = bool(memory[1,parent] and memory[1,parent+1] == 5)
            if active != (5 <= tick < 22):
                raise RuntimeError(f"Native equipped sword activation changed at update {tick+1}.")
            equipment.extend(bytes((key,)) + bytes(memory[1,LINK+10:LINK+14]) + bytes((memory[1,LINK+8], int(active))))
        print("Native equipped sword after return:", sha256(equipment).hexdigest())

        # Continue from that same session. Walk off the just-used doorway,
        # turn back north, then run the native room loader and walk-in state.
        entry = bytearray()

        def sample_entry(key, blocked):
            entry.extend(bytes((key, memory[labels["wActiveRoom"][1]])) +
                         bytes(memory[1,LINK+10:LINK+14]) + bytes((memory[1,LINK+8], int(blocked))))

        for index, key in enumerate([0x80]*5 + [0x40]*5):
            write("wKeysPressed", key)
            run(("updateSpecialObjects", 0), ("func_60e9", 0), ("updateCamera", 0))
            blocked = memory[labels["wScrollMode"][1]] == 0
            sample_entry(key, blocked)
            if blocked != (index == 9):
                raise RuntimeError(f"Native doorway activation changed at approach {index+1}.")
        fields = [memory[labels[key][1]] for key in ("wWarpDestGroup","wWarpDestRoom","wWarpTransition","wWarpDestPos")]
        if fields != [4,0,4,0x54]:
            raise RuntimeError(f"The native return door chose alternate warp fields: {fields!r}.")
        write("wKeysPressed", 0)
        run(("updateSpecialObjects",0))
        if memory[labels["wWarpTransition2"][1]] != 1:
            raise RuntimeError("The original entrance request did not hand off in one update.")
        sample_entry(0, True)

        run(("applyWarpDest",0), ("loadTilesetData",0), ("loadTilesetGraphics",0),
            ("loadDungeonLayout",0), ("loadTilesetAndRoomLayout",0), ("loadRoomCollisions",0),
            ("initializeRoomBoundaryAndLoadAnimations",0), ("setEnteredWarpPosition",0))
        write("wScrollMode", 1)
        write("wLinkForceState", 0)
        write("wWarpTransition2", 0)
        memory[1,LINK+4:LINK+7] = [0x0a,0,0]
        if memory[labels["wActiveRoom"][1]] != 4 or memory[labels["wWarpTransition"][1]] != 0x93:
            raise RuntimeError("The original entrance did not resolve the cave walk-in.")
        for tick in range(1,30):
            run(("linkState0a",0), ("updateCamera",0))
            locked = memory[1,LINK+4] == 0x0a
            sample_entry(0, locked)
            if locked != (tick < 29):
                raise RuntimeError("Unexpected duration of the original cave walk-in.")
        if bytes(memory[1,LINK+10:LINK+14]) != bytes((0,0x95,0,0x78)):
            raise RuntimeError("The first Hero's Cave room settled at an unexpected coordinate.")
        digest = sha256(entry).hexdigest()
        if digest != "ac9ee8eb189599236bf40fe89739f579f176d413a8da32851ea58a8cdc62657a":
            raise RuntimeError(f"The original cave entrance trace changed: {digest}.")
        print("Native Hero's Cave re-entry:", digest, len(entry)//8)
        return b"ORSR\x01"+data, b"OREQ\x01"+equipment, b"ORDE\x01"+entry

    def first_sword_interaction():
        defer_text_thread()
        run(("loadCommonGraphics", 0))
        memory[1, LINK+4] = 1
        memory[1, LINK+8] = 0
        memory[1, LINK+10:LINK+14] = [0, 0x32, 0, 0x78]
        memory[1, LINK+0x26:LINK+0x28] = [6, 6]
        write("wScrollMode", 1)
        run(("updateInteractions", 0), ("specialObjectUpdateAdjacentWallsBitset", 0))
        slot, = (p for p in range(0xd240,0xe000,0x100) if memory[1,p] and memory[1,p+1] == 0xc6)
        tile = labels["wRoomLayout"][1] + 0x27
        if not memory[1,slot+4] == 1 or memory[tile] != 0xf1 or memory[labels["wSwordLevel"][1]]:
            raise RuntimeError("The sword scene was not armed with a closed chest and empty inventory.")

        for key in (0, 1):
            write("wGameKeysJustPressed", key)
            run(("interactWithTileBeforeLink", 0))
            if memory[tile] != (0xf0 if key else 0xf1) or memory[labels["wcca2"][1]] != (0x27 if key else 0):
                raise RuntimeError("The native A-button chest signal changed.")

        trace = bytearray()
        for tick in range(33):
            write("wFrameCounter", tick)
            run(("updateInteractions", 0))
            yx = bytes(memory[1,slot+10:slot+14])
            sword, text, disabled = (memory[labels[name][1]] for name in
                                     ("wSwordLevel", "wTextIsActive", "wDisabledObjects"))
            trace.extend(yx + bytes((sword, text, disabled)))
            if (int.from_bytes(yx[:2], "little"), sword, bool(text), disabled) != (
                    0x2000-min(tick,31)*0x40, int(tick==32), tick==32, 0x81):
                raise RuntimeError(f"Native sword rise or reward changed at update {tick+1}.")

        run(("updateChangedTileQueue", 0), ("generateVramTilesWithRoomChanges", 0))
        checkpoint = BytesIO()
        emulator.save_state(checkpoint)
        for bank, name in ((0, "w3VramTiles"), (1, "w3VramAttributes")):
            address = labels[name][1]
            memory[bank, 0x9800:0x9ac0] = list(memory[3, address:address+704])
        address = labels["w2TilesetBgPalettes"][1]
        memory[0xff68] = 0x80
        for color in memory[2,address:address+64]:
            memory[0xff69] = color
        memory[0xff42] = memory[0xff43] = 0
        memory[0xff40] = 0x81
        emulator.tick(3, True)
        patch = emulator.screen.ndarray[0x20:0x30,0x70:0x80,:3].tobytes()
        sword = reward_picture(0x78, 0x18)
        checkpoint.seek(0)
        emulator.load_state(checkpoint)
        print("Native scripted sword chest:", sha256(trace).hexdigest(), "art", sha256(patch+sword).hexdigest())
        return b"ORSF\x01"+patch+sword+trace

    def heart_piece_interaction():
        defer_text_thread()
        run(("loadCommonGraphics", 0))
        memory[1, LINK] = 1
        memory[1, LINK + 4] = 1
        memory[1, LINK + 8] = 3
        memory[1, LINK + 10:LINK + 14] = [0x3e, 0x32, 0x3e, 0x54]
        memory[1, LINK + 0x1a] = 0xc1
        memory[1, LINK + 0x24] = 0x80
        memory[1, LINK + 0x26:LINK + 0x28] = [6, 6]
        write("wLinkHealth", 10)
        write("wLinkMaxHealth", 12)
        write("wActiveRing", 0xff)
        write("wScrollMode", 1)
        run(("specialObjectSetOamVariables", 0), ("animateLinkStanding", 0), ("resetCamera", 0))
        for _ in range(3):
            run(("updateInteractions", 0))
        slot = next(i for i in range(0xd240,0xe000,0x100) if memory[1,i] and memory[1,i+1] == 0x60)
        if bytes(memory[1,slot+0x30:slot+0x36]) != bytes.fromhex("2b0002080117") or memory[1,slot+4] != 2:
            raise RuntimeError("The fixed heart pickup did not initialize with the native ground treasure profile.")
        checkpoint = BytesIO()
        emulator.save_state(checkpoint)
        art = reward_picture(0x48, 0x38)
        checkpoint.seek(0)
        emulator.load_state(checkpoint)

        memory[1, LINK + 13] = 0x53
        run(("updateInteractions", 0))
        if memory[labels["wNumHeartPieces"][1]] != 1 or memory[labels["wGroup4RoomFlags"][1]+6] & 0x20 == 0:
            raise RuntimeError("The original heart pickup did not set its piece count and room flag.")
        # Keep the actual pickup text request; advance the hold pose in
        # an isolated snapshot so its presentation cannot change the gate.
        pickup_snapshot = BytesIO()
        emulator.save_state(pickup_snapshot)
        run(("updateInteractions", 0), ("updateSpecialObjects", 0), ("loadLinkAndCompanionAnimationFrame", 0))
        held_y, held_x = memory[1,slot+11], memory[1,slot+13]
        link = reward_picture(0x53, 0x32, visible=slot+0x24)
        pickup_snapshot.seek(0)
        emulator.load_state(pickup_snapshot)
        print("Native heart pickup art:", sha256(art + link).hexdigest(), "held", held_x, held_y)
        return b"ORHP\x01" + bytes((held_x - 0x53 & 255, held_y - 0x32 & 255)) + art + link

    def saved_sprout_interaction():
        defer_text_thread()
        run(("loadCommonGraphics", 0))
        memory[1, LINK] = 1
        memory[1, LINK + 4] = 1
        memory[1, LINK + 0x1a] = 0xc1
        memory[1, LINK + 0x24] = 0x80
        memory[1, LINK + 0x26:LINK + 0x28] = [6, 6]
        write("wLinkHealth", 12)
        write("wLinkMaxHealth", 12)
        write("wActiveRing", 0xff)
        write("wScrollMode", 1)
        run(("specialObjectSetOamVariables", 0), ("animateLinkStanding", 0))
        run(("updateInteractions", 0), ("updateInteractions", 0))
        slot = next(i for i in range(0xd240,0xe000,0x100) if memory[1,i] and memory[1,i+1] == 0x88)
        geometry = bytes(memory[1,slot+0x26:slot+0x28])
        if memory[1,slot+2] != 1 or geometry != bytes((8, 8)):
            raise RuntimeError("The rescued sprout did not admit its ordinary NPC script.")
        x, y = memory[1,slot+13], memory[1,slot+11]
        poses = []
        states = {}
        frames = bytearray()
        hold = BytesIO()
        emulator.save_state(hold)
        for tick in range(180):
            marker = bytes(memory[1,slot+0x1c:slot+0x21])
            if marker in states:
                loop = states[marker]
                break
            states[marker] = tick
            checkpoint = BytesIO()
            emulator.save_state(checkpoint)
            sprite = reward_picture(x, y)
            checkpoint.seek(0)
            emulator.load_state(checkpoint)
            if sprite not in poses:
                poses.append(sprite)
            frames.append(poses.index(sprite))
            run(("updateInteractions", 0))
        else:
            raise RuntimeError("The native sprout idle animation did not loop.")
        hold.seek(0)
        emulator.load_state(hold)
        grid = bytearray()
        for facing, (dx, dy) in enumerate(((0,-10),(10,0),(0,10),(-10,0))):
            for offset_y in range(-9, 10):
                for offset_x in range(-9, 10):
                    hold.seek(0)
                    emulator.load_state(hold)
                    grid.append(offer(x-dx+offset_x, y-dy+offset_y, facing, 1))
        hold.seek(0)
        emulator.load_state(hold)
        if offer(x, y+10, 0, 0) or not offer(x, y+10, 0, 1):
            raise RuntimeError("The original sprout did not use an A-button approach.")
        print("Native sprout idle:", len(frames), len(poses), loop, sha256(b"".join(poses)).hexdigest())
        print("Native sprout talk grid:", sha256(grid).hexdigest(), sum(grid))
        return b"ORNA\x01" + bytes((x, y, *geometry, loop, len(frames), len(poses))) + frames + b"".join(poses) + grid

    try:
        emulator.set_emulation_speed(0)
        load()
        reward = None
        if scene == "cave-keese":
            return None, fixed_keese()
        if scene == "rupees":
            reward = reward_interaction()
        elif scene == "first-sword":
            reward = first_sword_interaction()
            if return_only:
                return None, sword_return_presentation()
        elif scene == "small-key":
            reward = chest_interaction()
        elif scene == "heart-piece":
            reward = heart_piece_interaction()
        elif scene == "saved-sprout":
            reward = saved_sprout_interaction()
        elif scene.startswith(("rescue-", "crystal-")):
            run(("showText", (text_high - 4) << 8 | text_low))
        elif scene in ("title", "past-title", "moonlit-title"):
            snapshot = BytesIO()
            emulator.save_state(snapshot)
            if title_interaction(8) is not None:
                raise RuntimeError("The dungeon title retriggered on an ordinary scroll.")
            snapshot.seek(0)
            emulator.load_state(snapshot)
            if title_interaction(2) != 0x95:
                raise RuntimeError("The entrance title did not trigger at its native walk-in point.")
            respawn = labels["wDeathRespawnBuffer"][1]
            if bytes(memory[respawn:respawn + 6]) != bytes((4, room, 0, 0, 0x95, 0x78)):
                raise RuntimeError("The dungeon title did not set the native death respawn.")
            for slot in range(0xd240, 0xe000, 0x100):
                if memory[1, slot] and bytes(memory[1, slot + 1:slot + 3]) == bytes((0x12, 0)):
                    raise RuntimeError("The native entrance title survived after firing.")
            print("Native dungeon title at x=$78 y=$95; scroll re-entry does not retrigger.")
        else:
            for _ in range(4):
                run(("refreshLoadedTreeGfx", 0), ("updateInteractions", 0))
            write("wScrollMode", 1)
            for x, y, direction, keys in ((80, 82, 0, 1), (80, 66, 0, 1), (72, 74, 0, 1),
                                           (88, 74, 0, 1), (80, 74, 2, 1), (80, 74, 0, 0)):
                if offer(x, y, direction, keys):
                    raise RuntimeError("The native NPC accepted an ineligible interaction.")
            if not offer(80, 74, 0, 1):
                raise RuntimeError("The native NPC did not accept the centered A press.")
            if memory[labels["wMakuMapTextPresent"][1]] != 3:
                raise RuntimeError("The native Maku Tree did not update its map advice byte.")
        if (memory[labels["wTextIndexH"][1]], memory[labels["wTextIndexL"][1]]) != (text_high, text_low):
            raise RuntimeError(f"The native interaction selected a different text: {memory[labels['wTextIndexH'][1]]:02x}{memory[labels['wTextIndexL'][1]]:02x}.")

        run(("resetCamera", 0), ("loadCommonGraphics", 0), ("initTextbox", 0))
        vram = labels["w7TextboxVramPos"][1]
        state_address = labels["w7TextDisplayState"][1]
        address = int.from_bytes(bytes(memory[7, vram:vram + 2]), "little")
        camera_x = memory[labels["hCameraX"][1]]
        camera_y = memory[labels["hCameraY"][1]]
        top = (((address - 0x9800) // 32) * 8 - camera_y) & 255
        if expected_top is not None and top != expected_top:
            raise RuntimeError(f"The native textbox began at unexpected field pixel {top}.")

        # Sample settled VRAM publications. A dry run with immediate page
        # input gives the source's reveal and scroll sequence; waiting
        # records tell the runtime where the native sequence pauses.
        frames = []
        timeline = []
        audio = []
        def at_stop(state):
            # The original explicit \stop command pauses after the last
            # character in state 4/10, rather than entering the normal gate 5.
            flags = memory[7, labels["w7d0c1"][1]]
            column = memory[7, labels["w7NextTextColumnToDisplay"][1]]
            line = labels["w7LineTextBuffer"][1]
            # A heart-piece counter animation precedes any input gate.
            timed = flags & 0x20 or memory[7, labels["w7d0ea"][1]]
            return not timed and state in (2, 4, 10) and flags & 3 == 2 and (column == 16 or memory[7, line + column] == 0)

        for tick in range(4096):
            before = memory[7, state_address]
            write("wKeysJustPressed", 1 if before in (5, 15) or at_stop(before) else 0)
            if before == 16:
                # The full wrapper resumes the emulator's thread scheduler
                # on close. This fixture owns the caller's stack.
                run(("updateTextbox@standardTextState10", 0))
                if memory[labels["wTextIsActive"][1]]:
                    raise RuntimeError("The native textbox did not close.")
                break
            write("hMusicQueueHead", 0xa0)
            write("hMusicQueueTail", 0xa0)
            run(("updateTextbox", 0))
            end = 0xc0a0 + (memory[labels["hMusicQueueTail"][1]] & 15)
            audio.append(bytes(memory[0xc0a0:end]) if end > 0xc0a0 else b"")
            state = memory[7, state_address]
            pixels = text_pixels(top, camera_x, camera_y)
            if pixels not in frames:
                frames.append(pixels)
            index = frames.index(pixels)
            gate = 1 if state == 5 or at_stop(state) else 2 if state == 15 else 0
            arrow = 0xffff
            if gate == 1:
                checkpoint = BytesIO()
                emulator.save_state(checkpoint)
                write("wKeysJustPressed", 0)
                write("wFrameCounter", 0)
                # The native gate first clears, then draws the red arrow
                # on successive 16-frame boundaries.
                run(("updateTextbox", 0), ("updateTextbox", 0))
                alternate = text_pixels(top, camera_x, camera_y)
                if alternate not in frames:
                    frames.append(alternate)
                arrow = frames.index(alternate)
                checkpoint.seek(0)
                emulator.load_state(checkpoint)
            timeline.append((index, gate, arrow))
        else:
            raise RuntimeError("The native advice sequence did not finish.")
        print(f"Native text ${text_high - 4:02x}{text_low:02x}: {len(timeline)} ticks, {len(frames)} images; gates " +
              str([tick for tick, (_, gate, _) in enumerate(timeline) if gate]))
        print("Native timeline SHA-256:", sha256(b"".join(struct.pack("<HB", *row[:2]) for row in timeline)).hexdigest())
        print("Native textbox RGB SHA-256:", sha256(b"".join(frames)).hexdigest())
        header = b"ORDG" + bytes((2, LEFT, top, WIDTH, HEIGHT, text_low))
        box = header + struct.pack("<HH", len(timeline), len(frames)) + zlib.compress(
            b"".join(struct.pack("<HBH", *row) for row in timeline) + b"".join(frames) + pack_text_audio(audio))
        return box, reward
    finally:
        emulator.stop(save=False)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ages", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--small-key-only", action="store_true")
    parser.add_argument("--heart-piece-only", action="store_true")
    parser.add_argument("--saved-sprout-only", action="store_true")
    parser.add_argument("--rescue-battle-only", action="store_true")
    parser.add_argument("--rescue-gate-only", action="store_true")
    parser.add_argument("--rescue-exit-only", action="store_true")
    parser.add_argument("--moonlit-title-only", action="store_true")
    parser.add_argument("--crystal-text-only", action="store_true")
    parser.add_argument("--rescue-intro-only", action="store_true")
    parser.add_argument("--first-sword-only", action="store_true", help="capture the route from the Seasons ROM")
    args = parser.parse_args()
    if version("pyboy") != "2.9.0":
        raise RuntimeError("Install the pinned PyBoy 2.9.0 dependency.")
    source = args.ages.read_bytes()
    expected_md5 = SEASONS_MD5 if args.first_sword_only else ROM_MD5
    if len(source) != 0x100000 or md5(source, usedforsecurity=False).hexdigest() != expected_md5:
        raise ValueError("ROM does not match the pinned build.")
    symbols = args.ages.with_suffix(".sym").read_text(encoding="utf-8")
    with tempfile.TemporaryDirectory() as work:
        rom = Path(work) / "ages.gbc"
        rom.write_bytes(source)
        args.output.mkdir(parents=True, exist_ok=True)
        if args.first_sword_only:
            box, reward = capture(rom, symbols, "first-sword")
            _, (presentation, equipment, entry) = capture(rom, symbols, "first-sword", return_only=True)
            _, keese = capture(rom, symbols, "cave-keese")
            for extension, pack in (("ordg", box), ("orsf", reward), ("orsr", presentation), ("oreq", equipment),
                                    ("orde", entry), ("orfk", keese)):
                path = args.output / ("seasons-first-sword." + extension)
                temporary = path.with_suffix(".tmp")
                temporary.write_bytes(pack)
                temporary.replace(path)
            return
        if args.crystal_text_only:
            for index, scene in enumerate(("crystal-break", "crystal-finale")):
                box, _ = capture(rom, symbols, scene)
                target = args.output / f"ages-room-script-12{index:02x}.ordg"
                temporary = target.with_suffix(".tmp")
                temporary.write_bytes(box)
                temporary.replace(target)
            return
        if args.moonlit_title_only:
            box, _ = capture(rom, symbols, "moonlit-title")
            target = args.output / "ages-dungeon-title-0203.ordg"
            temporary = target.with_suffix(".tmp")
            temporary.write_bytes(box)
            temporary.replace(target)
            return
        for scene, name in (("advice", "ages-maku-advice"), ("title", "ages-maku-title"), ("past-title", "ages-maku-past-title"),
                            ("rupees", "ages-maku-rupee"), ("small-key", "ages-small-key"), ("heart-piece", "ages-heart-piece"), ("saved-sprout", "ages-saved-sprout"),
                            ("rescue-warning", "ages-rescue-warning"), ("rescue-clear", "ages-rescue-clear"),
                            ("rescue-thanks", "ages-rescue-thanks"), ("rescue-farewell", "ages-rescue-farewell"),
                            ("rescue-departure", "ages-rescue-departure"),
                            ("rescue-opening-taunt", "ages-rescue-opening-taunt"),
                            ("rescue-opening-plea", "ages-rescue-opening-plea"),
                            ("rescue-opening-challenge", "ages-rescue-opening-challenge")):
            if args.rescue_intro_only and not scene.startswith("rescue-opening-"):
                continue
            if args.rescue_exit_only and scene != "rescue-departure":
                continue
            if args.rescue_gate_only and scene not in ("rescue-thanks", "rescue-farewell"):
                continue
            if args.rescue_battle_only and scene not in ("rescue-warning", "rescue-clear"):
                continue
            if (args.small_key_only and scene != "small-key") or (args.heart_piece_only and scene != "heart-piece") or (args.saved_sprout_only and scene != "saved-sprout"):
                continue
            box, reward = capture(rom, symbols, scene)
            outputs = [("ordg", box)]
            if reward is not None:
                outputs.append(({"small-key": "orct", "heart-piece": "orhp", "rupees": "orrp", "saved-sprout": "orna"}[scene], reward))
            names = [name]
            if scene == "advice":
                names.append("ages-npc-0038-0503-4050")
            if scene == "saved-sprout":
                # Ordinary NPC resources use logical room, text id and position.
                x, y = reward[5:7]
                names.append(f"ages-npc-0138-05{box[5]:02x}-{y:02x}{x:02x}")
            if scene.startswith("rescue-"):
                room, group, text_high, text_low, _ = SCENES[scene]
                names.append(f"ages-encounter-opening-{group:02x}{room:02x}-{text_high - 4:02x}{text_low:02x}")
            for destination in names:
                for extension, pack in outputs:
                    temporary = args.output / (destination + ".tmp")
                    temporary.write_bytes(pack)
                    temporary.replace(args.output / (destination + "." + extension))



if __name__ == "__main__":
    main()
