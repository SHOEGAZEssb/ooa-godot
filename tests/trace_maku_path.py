"""Trace the Ages Maku Path entrance, arrival, and large-room camera in the pinned ROM."""

import argparse
from io import BytesIO
from hashlib import md5, sha256
from importlib.metadata import version
from pathlib import Path
import re
import tempfile

from pyboy import PyBoy

from trace_ground_walking import BASE, LINK, PINS

LOAD_ROOM = ("loadScreenMusicAndSetRoomPack", "loadTilesetData", "loadTilesetGraphics",
             "loadTilesetAndRoomLayout", "loadRoomCollisions", "generateVramTilesWithRoomChanges",
             "initializeRoomBoundaryAndLoadAnimations")


def trace(rom, symbols, connected=False, door_grid=False, scroll=False, road=False, road_exit=False, past_doorway=False, past_interior=False, past_east=False, past_gel_sword=False, past_gel_clear=False, chest_return=None, key_door=False, west_stairs=False, connected_reward=False, north_switch=False, stalfos=False, stalfos_sword=False, heart_piece=False, past_tree=False, saved_sprout=False, south_gate=False, masked_moblin=False, gel_loot=False):
    past_gel_clear = past_gel_clear or chest_return is not None
    past_east = past_east or past_gel_sword or past_gel_clear
    past = past_doorway or past_interior or past_east
    labels = {name: (int(bank, 16), int(address, 16)) for bank, address, name in re.findall(
        r"^([0-9a-f]{2}):([0-9a-f]{4}) (\S+)$", symbols, re.M)}
    labels.update({name: (0, int(address, 16))
                   for address, name in re.findall(r"^0000([0-9a-f]{4}) (\S+)$", symbols, re.M)})
    emulator = PyBoy(str(rom), window="null", cgb=True,
                     sound_emulated=False, log_level="ERROR")
    memory = emulator.memory

    def read(name):
        return memory[labels[name][1]]

    def write(name, value):
        memory[labels[name][1]] = value

    def run(*routines, boot=False):
        code = [0xf3, 0x31, 0x10, 0xc1, 0xaf, 0xe0, 0x40, 0x3e, 1, 0xe0, 0x70]
        for routine in routines:
            if routine == "copy_angle":
                _, address = labels["wLinkAngle"]
                code.extend((0xfa, address & 255, address >> 8, 0xea, 9, 0xd0))
            else:
                name, argument, *page = routine if isinstance(routine, tuple) else (routine, None)
                bank, address = labels[name]
                code.extend((0x3e, bank or 1, 0xe0, 0x97, 0xea, 0, 0x20, 0x16, page[0] if page else 0xd0))
                if argument is not None:
                    code.extend((0x3e, argument))
                code.extend((0xcd, address & 255, address >> 8))
        code.extend((0x18, 0xfe))
        memory[BASE:BASE + len(code)] = code
        if boot:
            def start(_):
                write("wActiveGroup", 1 if past else 0)
                write("wActiveRoom", 0x48)
                write("wLinkObjectIndex", 0xd0)
                write("wEnteredWarpPosition", 0xff)
                memory[labels["wGroup1RoomFlags"][1] + 0x48] = 1  # Maku rescued
                memory[labels["wGlobalFlags"][1] + 2] = 4  # GLOBALFLAG_MAKU_TREE_SAVED
                write("wLoadedTilesetLayout", 0xff)
                emulator.register_file.PC = BASE
            emulator.hook_register(0, 0x100, start, None)
        else:
            emulator.register_file.PC = BASE
        for _ in range(120):
            emulator.tick(1, False)
            if emulator.register_file.PC == BASE + len(code) - 2:
                return
        raise RuntimeError(f"Native Maku warp call did not return: {routines}")

    def position():
        return bytes(memory[1, LINK + 10:LINK + 14])

    def camera():
        return bytes((read("hCameraX"), read("hCameraY")))

    def walking(buttons):
        write("wKeysPressed", buttons)
        run("updateGameKeysPressed", "copy_angle", "specialObjectUpdateAdjacentWallsBitset",
            "updateLinkSpeed_standard", "specialObjectUpdatePosition", "screenTransitionState2")

    def arm_room():
        write("wLinkHealth", 12)
        write("wLinkMaxHealth", 12)
        write("wActiveRing", 0xff)
        write("wDisabledObjects", 0)
        write("wDisableLinkCollisionsAndMenu", 0)
        write("wMenuDisabled", 0)

    def state_snapshot():
        state = BytesIO()
        emulator.save_state(state)
        return state

    def restore(state):
        state.seek(0)
        emulator.load_state(state)

    def doorway_grid(xs, ys, suppressed_tile):
        def resume():
            write("wScrollMode", 1)
            write("wLinkForceState", 0)
            arm_room()

        snapshot = state_snapshot()
        grid = bytearray()
        for entered in (0xff, suppressed_tile):
            for y in ys:
                for x in xs:
                    resume()
                    write("wEnteredWarpPosition", entered)
                    memory[1, LINK + 11] = y
                    memory[1, LINK + 13] = x
                    run("func_60e9")
                    grid.append(not read("wScrollMode"))
        restore(snapshot)
        return grid

    def walking_and_warp(buttons):
        write("wKeysPressed", buttons)
        run("updateSpecialObjects", "screenTransitionState2", "func_60e9", "updateCamera")
        return position() + camera() + bytes((read("wActiveTileType"), int(not read("wScrollMode"))))

    def doorway_handoff(room):
        memory[1, LINK + 4] = 0x0a
        memory[1, LINK + 5:LINK + 7] = [0, 0]
        run("linkState0a")
        if read("wWarpTransition2") != 1:
            raise RuntimeError("The original tile warp did not hand off in one frame.")
        routines = list(LOAD_ROOM)
        if room == 1:  # northern Maku Road destination is a large room
            routines.insert(3, "loadDungeonLayout")
        run("applyWarpDest", *routines, "setEnteredWarpPosition")
        loaded = read("wActiveRoom")
        if loaded != room or read("wWarpTransition") != 0x81:
            raise RuntimeError(f"Unexpected Maku north door destination: {loaded:02x}.")
        write("wWarpTransition2", 0)
        write("wLinkForceState", 0)
        write("wScreenTransitionState", 2)
        write("wScrollMode", 1)
        memory[1, LINK + 4] = 0x0a
        memory[1, LINK + 5:LINK + 7] = [0, 0]
        run("linkState0a", "resetCamera")
        if memory[1, LINK + 4] == 0x0a:
            raise RuntimeError("The original position warp did not return control in one frame.")
        arm_room()
        return position() + camera() + bytes((memory[1, LINK + 8], read("wEnteredWarpPosition")))

    def chest_return_route(pressure_proof):
        pack = pressure_proof.read_bytes()
        if len(pack) != 5 + 2 * 16 * 16 * 3 + 576 * 28 + 802 * 10 or pack[:5] != b"ORPC\x03":
            raise ValueError("Invalid native pressure and chest trace.")
        layout, collision = labels["wRoomLayout"][1], labels["wRoomCollisions"][1]
        key_at = labels["wDungeonSmallKeys"][1] + read("wDungeonIndex")

        def unpause_presentation():
            memory[0xffa3] = 0  # isolated calls omit native queue interrupts
            if read("wPaletteThread_mode") > 0x0e:
                write("wPaletteThread_mode", 0)

        def admit_room():
            write("wcc05", 3)
            write("wScrollMode", 8)
            run("setObjectsEnabledTo2", "clearObjectsWithEnabled2", "initializeRoom")
            write("wPaletteThread_mode", 0)
            write("wScrollMode", 1)

        def step(key, tick):
            unpause_presentation()
            write("wKeysPressed", key)
            write("wFrameCounter", tick & 255)
            run("updateSpecialObjects", "updateEnemies", "updateInteractions", "updateParts",
                "loadLinkAndCompanionAnimationFrame", "updateChangedTileQueue", "screenTransitionState2", "updateCamera")

        admit_room()
        start = 5 + 2 * 16 * 16 * 3
        gauge = pack[start:start + 576 * 28:28] + pack[start + 576 * 28::10]
        for tick, key in enumerate(gauge, 1):
            step(key, tick)
        if (position() != bytes.fromhex("00620078") or not read("wTextIsActive") or memory[key_at] != 1):
            raise RuntimeError("The original chest return fixture did not acquire the key.")
        # The separate textbox hardware fixture verifies the input gates.
        # Resume at the original cleanup update after the text thread closes.
        write("wTextIsActive", 0)
        run("updateInteractions")
        proof = bytearray()
        scroll_frames = bytearray()

        def sample(key, slot_mask=0):
            room = read("wActiveRoom")
            north, west = (memory[layout+7], memory[layout+0x50]) if room == 0x0b else (0, 0)
            north_col, west_col = (memory[collision+7], memory[collision+0x50]) if room == 0x0b else (0, 0)
            return bytes((key, room)) + position() + camera() + bytes((read("wNumEnemies"), north, north_col, west,
                  west_col, read("wLinkHealth"), memory[key_at], slot_mask))

        def walk_and_scroll(sequence, room, destination, duration, digest, expected_arrival, expected_mask, actors,
                            *, record=None, remaining_keys=1, reset_room_triggers=False):
            record = record or (lambda key, mask: sample(key, mask))
            keys = [key for key, length in sequence for _ in range(length)]
            for index, key in enumerate(keys, 1):
                step(key, index + 1378)
                proof.extend(record(key, 0))
                if bool(read("wScrollMode") & 4) != (index == len(keys)):
                    raise RuntimeError(f"Native return {room:02x} route diverged on tick {index}.")
            run("getNextActiveRoom", "loadScreenMusic", "loadTilesetData")
            if read("wActiveRoom") != destination:
                raise RuntimeError("Native return selected a different destination.")
            if reset_room_triggers:
                # The full game calls func_49c9 here; the isolated runner only
                # needs its room-local trigger reset for this transition.
                write("wActiveTriggers", 0)
            write("wLoadingRoom", destination)
            write("wScrollMode", 8)
            run("loadTilesetAndRoomLayout", "loadRoomCollisions", "generateVramTilesWithRoomChanges")
            raw = bytearray()
            for tick in range(1, duration+1):
                unpause_presentation()
                run(f"screenTransitionState{read('wScreenTransitionState')}")
                raw.extend(position() + camera() +
                           bytes((read("wGfxRegs2.SCY"), read("wScreenTransitionState"), read("wScrollMode"))))
                if (read("wScreenTransitionState") == 2) != (tick == duration):
                    raise RuntimeError("Native return scroll duration changed.")
            if position() != bytes.fromhex(expected_arrival) or sha256(raw).hexdigest() != digest:
                raise RuntimeError(f"Native return scroll {room:02x} to {destination:02x} changed: {sha256(raw).hexdigest()}.")
            scroll_frames.extend(raw)
            admit_room()
            mask = read("wEnemyPlacement.killedEnemiesBitset")
            if mask != expected_mask or read("wNumEnemies") != actors or read("wLinkHealth") != 12 or memory[key_at] != remaining_keys:
                raise RuntimeError(f"Unexpected native return admission: {mask:02x} mask, {read('wNumEnemies')} enemies.")
            proof.extend(record(0, mask))
            print(f"Native return {room:02x}->{destination:02x}: {len(keys)} walk + {duration} scroll; "
                  f"landing {position().hex()}, {actors} enemies, remembered mask {mask:02x}.")

        walk_and_scroll(((0x20,16),(0x40,31),(0x20,32),(0x40,48),(0x20,32),(0x80,32),
                         (0x20,16),(0x80,32),(0x10,16),(0x80,48),(0x10,80),(0x80,39)),
                        8, 0x0b, 44, "8a4b4383dfe067615b57b3c87a5ba6895f1493f3584144629f963b9b42d229b8",
                        "00090078", 14, 0)
        walk_and_scroll(((0x80,73),(0x20,115)), 0x0b, 0x0a, 56,
                        "c5a16acdc8d543b4ca1894470a182523408fe846fc6b07e639ec0c9f05a6e17a",
                        "005200e7", 0, 3)
        print("Native return SHA-256:", sha256(proof).hexdigest())
        return_pack = pressure_proof.with_name("ages-chest-return.orcr")
        temporary = return_pack.with_suffix(".tmp")
        temporary.write_bytes(b"ORCR\x02" + scroll_frames + proof)
        temporary.replace(return_pack)

        if not key_door:
            return

        def write_palette(register, name):
            bank, address = labels[name]
            memory[register] = 0x80
            for color in memory[bank, address:address+64]:
                memory[register+1] = color

        def patch(tile):
            snapshot = state_snapshot()
            run("generateVramTilesWithRoomChanges")
            for bank, name in ((0, "w3VramTiles"), (1, "w3VramAttributes")):
                _, address = labels[name]
                memory[bank, 0x9800:0x9ac0] = list(memory[3, address:address+704])
            write_palette(0xff68, "w2TilesetBgPalettes")
            x, y = (tile & 15) * 16, (tile >> 4) * 16
            offset = min(x, 80)
            memory[0xff42], memory[0xff43], memory[0xff40] = 0, offset, 0x81
            emulator.tick(3, True)
            pixels = emulator.screen.ndarray[y:y+16, x-offset:x-offset+16, :3].tobytes()
            restore(snapshot)
            return pixels

        def sprite_pixels(slot):
            snapshot = state_snapshot()
            oam = labels["wOam"][1]
            for obj in range(0xd000, 0xe000, 0x40):
                if obj != slot:
                    memory[1, obj] = 0
            memory[1, slot+13] = 0x78
            memory[1, slot+11] = 0x58
            memory[1, slot+15] = 0
            write("hCameraX", 0)
            write("hCameraY", 0)
            write("hOamTail", 0)
            memory[oam:oam+160] = [0]*160
            # This isolated caller skips the normal game's common palette setup.
            run(("loadPaletteHeader", 0x0f), "loadCommonGraphics", "drawAllSpritesUnconditionally")
            memory[0, 0x97f0:0x9800] = [0]*16
            memory[0, 0x9800:0x9c00] = [0x7f]*1024
            memory[1, 0x9800:0x9c00] = [0]*1024
            memory[0xff68] = 0x80
            memory[0xff69] = 0x1f
            memory[0xff69] = 0x7c
            write_palette(0xff6a, "w2TilesetSprPalettes")
            memory[0xfe00:0xfea0] = list(memory[oam:oam+160])
            memory[0xff42], memory[0xff43], memory[0xff40] = 0, 0, 0x87
            emulator.tick(3, True)
            rgb = emulator.screen.ndarray[0x5c:0x74, 0x6c:0x84, :3].tobytes()
            transparent = bytes((248, 0, 248))
            rgba = b"".join(bytes(4) if rgb[i:i+3] == transparent else rgb[i:i+3]+b"\xff"
                            for i in range(0, len(rgb), 3))
            restore(snapshot)
            if not any(rgba) or rgba[:4] != bytes(4) or not any(
                    rgba[i+3] and any(rgba[i:i+3]) for i in range(0, len(rgba), 4)):
                raise RuntimeError("The original actor sprite did not rasterize with its palette.")
            return rgba

        proof.clear()
        scroll_frames.clear()
        pixels = {}
        flags = labels["wGroup4RoomFlags"][1]

        def sample_lock(key, _):
            room = read("wActiveRoom")
            tile = 0x50 if room == 10 else 0x5e
            sprite = next((slot for slot in range(0xd040, 0xe000, 0x40)
                           if memory[1, slot] and memory[1, slot+1] == 0x17 and memory[1, slot+4]), None)
            height = memory[1, sprite+15] if sprite else 0
            if sprite is not None and "key" not in pixels:
                pixels["key"] = sprite_pixels(sprite)
            if not memory[collision+tile] and room not in pixels:
                pixels[room] = patch(tile)
            return bytes((room,)) + position() + camera() + bytes((read("wNumEnemies"), memory[layout+tile],
                memory[collision+tile], read("wPushingAgainstTileCounter"), read("wLinkHealth"), memory[key_at],
                memory[flags+10] & 8, memory[flags+9] & 2, height))

        walk_and_scroll(((0x20,244),), 10, 9, 56, "0640e626cc20f6bd239c7421e69ae6e59e94a5e87bafc6b902165b22950aa5cf",
                        "005200e7", 0, 0, record=sample_lock, remaining_keys=0, reset_room_triggers=True)
        if proof[221*16+12] != 0 or proof[222*16+8] != 0xa0 or proof[228*16+9] != 0:
            raise RuntimeError("Original small-key spend, tile appearance or passage changed.")
        print("Native key-door trace SHA-256:", sha256(proof).hexdigest())
        art = pixels[10] + pixels[9] + pixels["key"]
        print("Native key-door art SHA-256:", sha256(art).hexdigest())
        target = pressure_proof.with_name("ages-key-door.orkd")
        temporary = target.with_suffix(".tmp")
        temporary.write_bytes(b"ORKD\x01" + art + scroll_frames + proof)
        temporary.replace(target)

        if not west_stairs:
            return

        inputs = ((0x20,111),(0x40,26),(0x10,65),(0x40,65),(0x10,85),(0x20,1))
        watched_tiles = (7, 0x5e, 0x38, 0x39, 0x28, 0x18, 0x2a, 0x2b, 0x1a)
        stairs_trace = bytearray()
        for tick, key in enumerate((key for key, count in inputs for _ in range(count)), 1):
            step(key, tick)
            slot = next((address for address in range(0xd040, 0xe000, 0x40)
                         if memory[1, address] and memory[1, address+1] == 0x14), None)
            mover = bytes(memory[1, slot+10:slot+14]) if slot is not None else bytes(4)
            puff = any(memory[1, slot] == 0x81 and memory[1, slot+1] == 5
                       for slot in range(0xd240, 0xe000, 0x100))
            stairs_trace.extend(bytes((key,)) + position() + camera() + mover +
                bytes(memory[layout+i] for i in watched_tiles) +
                bytes(memory[collision+i] for i in watched_tiles) +
                bytes((read("wNumEnemies"), read("wActiveTriggers"), bool(memory[flags+9] & 0x80),
                       puff, read("wLinkHealth"), read("wLinkLocalRespawnX"), read("wLinkLocalRespawnY"))))
            if read("wLinkHealth") != 12 or read("wScrollMode") & 4:
                raise RuntimeError(f"Original west stair route failed at {tick}.")
        if tick != 353 or memory[layout+0x1a] != 0x45 or not puff or position() != bytes.fromhex("002200ab"):
            raise RuntimeError("The original stairs failed to appear under the key door route.")
        print("Native west staircase approach SHA-256:", sha256(stairs_trace).hexdigest())
        target = pressure_proof.with_name("ages-west-stairs.orws")
        temporary = target.with_suffix(".tmp")
        temporary.write_bytes(b"ORWS\x01" + stairs_trace)
        temporary.replace(target)
        if not connected_reward:
            return

        rewards = bytearray()
        chamber_flags = labels["wGroup4RoomFlags"][1] + 5

        def reward_sample(key):
            return bytes((key, read("wActiveGroup"), read("wActiveRoom"))) + position() + camera() + bytes((
                memory[1, LINK+8], read("wNumRupees"), memory[chamber_flags],
                bool(read("wTextIsActive")), memory[flags+9] & 0x80))

        for index, key in enumerate([0x20]*3 + [0x40]*9, 354):
            step(key, index)
            run("func_60e9")
            rewards.extend(reward_sample(key))
            if bool(read("wScrollMode")) == (index == 365):
                raise RuntimeError(f"Native connected descent trigger differs at tick {index}.")
        if (read("wWarpDestGroup"), read("wWarpDestRoom"), read("wWarpTransition")) != (6, 0, 2):
            raise RuntimeError("The original stairs selected a different destination.")

        def begin_link_warp():
            memory[1, LINK+4:LINK+7] = [0x0a, 0, 0]

        def enter_destination(large=False):
            if north_switch and large:
                run("clearReservedInteraction0", "clearReservedInteraction1", "clearDynamicInteractions")
            run("applyWarpDest", "loadScreenMusicAndSetRoomPack", "loadTilesetData",
                *(("loadDungeonLayout",) if large else ()), "loadTilesetAndRoomLayout", "loadRoomCollisions",
                "initializeRoomBoundaryAndLoadAnimations", "initializeRoom", "setEnteredWarpPosition")
            write("wWarpTransition2", 0)
            write("wLinkForceState", 0)
            write("wScrollMode", 1)
            write("wPaletteThread_mode", 0)
            begin_link_warp()
            run("linkState0a", "resetCamera")

        begin_link_warp()
        run("linkState0a")
        if not read("wWarpTransition2"):
            raise RuntimeError("Original stair exit did not hand off in one update.")
        rewards.extend(reward_sample(0))
        enter_destination()
        if (read("wActiveGroup"), read("wActiveRoom"), position()) != (6, 5, bytes.fromhex("00080028")):
            raise RuntimeError("The native connected reward landing differs.")
        rewards.extend(reward_sample(0))

        def defer_text_thread(_):
            registers = emulator.register_file
            sp = registers.SP
            registers.PC = memory[sp] | (memory[sp+1] << 8)
            registers.SP = sp+2

        emulator.hook_register(*labels["threadRestart"], defer_text_thread, None)
        write("wDisabledObjects", 0)
        write("wDisableLinkCollisionsAndMenu", 0)
        for tick, key in enumerate([0x80]*113 + [0x10]*64 + [0x40]*48 + [0x10]*20, 1):
            step(key, tick)
            rewards.extend(reward_sample(key))
            if bool(read("wTextIsActive")) != (tick == 245):
                raise RuntimeError(f"Connected native Rupee collection differs at update {tick}.")
        if (read("wNumRupees"), memory[chamber_flags], read("wTextIndexH"), read("wTextIndexL")) != (0x30, 0x20, 4, 5):
            raise RuntimeError("The side-room original did not award thirty Rupees.")

        write("wTextIsActive", 0)
        write("wTextboxFlags", 0)
        write("wScreenTransitionState", 2)
        for tick, key in enumerate([0x20]*20 + [0x80]*48 + [0x20]*64 + [0x40]*116, 1):
            step(key, tick)
            run("func_60e9")
            rewards.extend(reward_sample(key))
            if bool(read("wScrollMode")) == (tick == 248):
                raise RuntimeError(f"Connected north ladder exit differs at update {tick}.")
        if (read("wWarpDestGroup"), read("wWarpDestRoom"), read("wWarpTransition")) != (4, 8, 0x33):
            raise RuntimeError("The native north exit did not select the original puzzle room.")
        begin_link_warp()
        for tick in range(1,18):
            run("linkState0a")
            rewards.extend(reward_sample(0))
            if bool(read("wWarpTransition2")) != (tick == 17):
                raise RuntimeError("The original reward room exit walk differs.")
        enter_destination(large=True)
        if (read("wActiveGroup"), read("wActiveRoom"), position()) != (4, 9, bytes.fromhex("001800a8")) or \
                tuple(memory[layout+i] for i in (0x1a,0x2a,0x2b)) != (0x45,0x19,0xa2):
            raise RuntimeError("The original puzzle return did not reset the block and retain the stairs.")
        rewards.extend(reward_sample(0))
        step(0, 1)
        run("func_60e9")
        if not read("wScrollMode") or position() != bytes.fromhex("001800a8"):
            raise RuntimeError("The original return landing retriggered the stairs.")
        rewards.extend(reward_sample(0))
        print("Native connected reward SHA-256:", sha256(rewards).hexdigest())
        target = pressure_proof.with_name("ages-connected-rupees.orrr")
        temporary = target.with_suffix(".tmp")
        temporary.write_bytes(b"ORRR\x01" + rewards)
        temporary.replace(target)
        if not north_switch:
            return

        # The full warp loader clears transient interaction and control state.
        # The isolated descent capture stops before any further pushes.
        write("wDisabledObjects", 0)
        write("wDisableLinkCollisionsAndMenu", 0)
        write("wMenuDisabled", 0)
        write("wActiveTriggers", 0)
        north_inputs = ((0x10,65),(0x80,91),(0x10,65),(0x80,32),(0x20,84),(0x40,50),
                        (0x20,65),(0x10,4),(0x40,65),(0x80,6),(0x20,65),(0x10,4),
                        (0x40,18),(0x80,18),(0x10,45),(0x40,35))
        north_walk = bytearray()
        switch_pixels = None
        for tick, key in enumerate((key for key, count in north_inputs for _ in range(count)), 1):
            step(key, tick+1)
            if switch_pixels is None and memory[layout+0x14] == 0x0d:
                switch_pixels = patch(0x14)
                switch_tick = tick
            mover = next((address for address in range(0xd040,0xe000,0x40)
                         if memory[1,address] and memory[1,address+1] == 0x14), None)
            block = bytes(memory[1,mover+10:mover+14]) if mover is not None else bytes(4)
            watched = (7,0x14,0x5e,0x1b,0x1c,0x4b,0x5b,0x36,0x35,0x26,0x16,0x24,0x23)
            north_walk.extend(bytes((key,)) + position() + camera() + block +
                bytes(memory[layout+i] for i in watched) + bytes(memory[collision+i] for i in watched) +
                bytes((read("wActiveTriggers"),read("wLinkHealth"),read("wNumRupees"))))
            if read("wScrollMode") & 4:
                break
        if switch_pixels is None or position() != bytes.fromhex("00060078") or not (read("wScrollMode") & 4):
            raise RuntimeError("The original floor switch did not open the north route.")
        print(f"Native north puzzle: {tick} updates, button at {switch_tick}, SHA={sha256(north_walk).hexdigest()}")

        run("getNextActiveRoom", "loadScreenMusic", "loadTilesetData")
        if read("wActiveRoom") != 6:
            raise RuntimeError("The original north opening did not select the Stalfos chamber.")
        write("wActiveTriggers", 0)
        write("wLoadingRoom", 6)
        write("wScrollMode", 8)
        run("loadTilesetAndRoomLayout", "loadRoomCollisions", "generateVramTilesWithRoomChanges")
        north_scroll = bytearray()
        for tick in range(1,45):
            unpause_presentation()
            run(f"screenTransitionState{read('wScreenTransitionState')}")
            after = read("wScreenTransitionState")
            north_scroll.extend(position() + camera() +
                bytes((read("wGfxRegs2.SCY"), after, read("wScrollMode"))))
            if (after == 2) != (tick == 44):
                raise RuntimeError("The original Stalfos room entrance scroll duration differed.")
        admit_room()
        enemies = [(memory[1,i+1],memory[1,i+2],memory[1,i+11],memory[1,i+13])
                   for i in range(0xd080,0xe000,0x100) if memory[1,i]]
        gates = tuple((memory[layout+i],memory[collision+i]) for i in (0xa7,0x8e))
        if enemies != [(0x31,0,0x68,0x68),(0x31,0,0x68,0x98)] or position() != bytes.fromhex("00a60078"):
            raise RuntimeError(f"Original Stalfos placement or room handoff differs: {enemies}.")
        print(f"Native north arrival: {gates=}, {enemies=}, SHA={sha256(north_scroll).hexdigest()}")
        target = pressure_proof.with_name("ages-north-switch.orns")
        temporary = target.with_suffix(".tmp")
        temporary.write_bytes(b"ORNS\x01" + switch_pixels + north_walk + north_scroll +
                              bytes(n for pair in gates for n in pair))
        temporary.replace(target)
        if not stalfos:
            return

        slots = [slot for slot in range(0xd080,0xe000,0x100) if memory[1,slot] and memory[1,slot+1] == 0x31]
        start = state_snapshot()
        poses = {}
        traces = bytearray()
        native_seed = int.from_bytes(bytes(memory[0xff94:0xff96]), "little")
        # Compare the source arrival stream and the connected build's
        # recorded stream. Setting it here does not affect the game runtime.
        for seed in (native_seed, 0x99b3):
            restore(start)
            memory[0xff94:0xff96] = list(seed.to_bytes(2, "little"))
            trace = bytearray()
            for tick in range(1,257):
                unpause_presentation()
                write("wKeysPressed", 0)
                write("wFrameCounter", tick & 255)
                run("updateSpecialObjects", "setEnemyTargetToLinkPosition", "updateEnemies",
                    "updateInteractions", "updateParts", "loadLinkAndCompanionAnimationFrame")
                trace.extend(memory[0xff94:0xff96])
                for actor in slots:
                    raw = bytes(memory[1,actor:actor+0x40])
                    pose = raw[0x1e]
                    if pose not in poses:
                        poses[pose] = sprite_pixels(actor)
                    trace.extend(raw[4:5] + raw[6:7] + raw[9:10] + raw[10:14] + bytes((list(poses).index(pose),raw[0x20])))
            print(f"Native Stalfos movement seed ${seed:04x}: {sha256(trace).hexdigest()}")
            traces.extend(seed.to_bytes(2, "little") + trace)
        if len(poses) != 2 or native_seed != 0xc27e:
            raise RuntimeError(f"Original Stalfos pose or initial RNG changed: {len(poses)} poses, ${native_seed:04x}.")
        artwork = b"".join(poses.values())
        print("Native Stalfos OBJ SHA-256:", sha256(artwork).hexdigest())
        contacts = bytearray()
        for x in (0x72, 0x74):
            restore(start)
            run("updateEnemies")
            memory[1, LINK+10:LINK+14] = [0, 0x68, 0, x]
            memory[1, LINK+8] = 3
            memory[1, LINK+0x24] = 0x80
            write("wLinkHealth", 12)
            hit = bytearray()
            for tick in range(18):
                unpause_presentation()
                write("wKeysPressed", 0)
                write("wFrameCounter", tick)
                run("updateSpecialObjects", "setEnemyTargetToLinkPosition", "updateEnemies",
                    "updateInteractions", "updateParts", "loadLinkAndCompanionAnimationFrame",
                    "checkEnemyAndPartCollisionsIfTextInactive")
                link = bytes(memory[1, LINK:LINK+0x40])
                hit.extend(link[10:14] + bytes((read("wLinkHealth"), link[0x25])) + link[0x2b:0x2e])
            print(f"Native Stalfos body contact at x=${x:02x}: {sha256(hit).hexdigest()}, first {hit[:9].hex()}")
            contacts.extend(hit)
        restore(start)
        run("updateEnemies")
        radii_and_damage = bytes(memory[1, slots[0]+0x26:slots[0]+0x29])
        if radii_and_damage != bytes((6,6,0xfc)) or contacts[5] != 0xfc or contacts[18*9+5] != 0:
            raise RuntimeError("The original Stalfos contact profile changed.")
        target = pressure_proof.with_name("ages-stalfos.orst")
        temporary = target.with_suffix(".tmp")
        temporary.write_bytes(b"ORST\x02" + artwork + traces + radii_and_damage + contacts)
        temporary.replace(target)

        if stalfos_sword:
            restore(start)
            stalfos_combat(slots, layout, collision, pressure_proof, capture_sprite=sprite_pixels)
            if heart_piece:
                restore(start)
                stalfos_combat(slots, layout, collision, pressure_proof, collect_heart=True)

    def stalfos_combat(slots, layout, collision, pressure_proof, collect_heart=False, capture_sprite=None):
        # The previous parts trace the real arrival. Here we explicitly equip
        # L1 and use the measured connected engine's arrival stream.
        if position() != bytes.fromhex("00a60078") or memory[1, LINK+8] != 0:
            raise RuntimeError(f"Unexpected Stalfos room arrival: {position().hex()}.")
        memory[1, LINK+0x24] = 0x80
        write("wSwordLevel", 1)
        write("wInventoryA", 5)
        memory[0xff94:0xff96] = [0xb3, 0x99]
        sequence = ((0x40,35),(1,1),(0,35),(0x10,52),(0x40,34),(1,1),
                    (0,30),(0x80,10),(0x20,65),(0x80,16),(0x10,71))
        keys = [key for key, count in sequence for _ in range(count)]
        if collect_heart:
            keys = keys[:188] + [key for key, count in ((0x20,117),(0x40,90),(0x80,24),(0x10,31),
                 (0x40,27),(0x20,50),(0x40,45),(0x20,3)) for _ in range(count)]
        heart_frames = bytearray()
        flags = labels["wGroup4RoomFlags"][1] + 6
        records = bytearray()
        killed = labels["wEnemiesKilledList"][1]
        remembered = next(killed + i + 1 for i in range(0, 16, 2) if memory[killed+i] == 6)
        for tick, key in enumerate(keys, 1):
            memory[0xffa3] = 0
            if read("wPaletteThread_mode") > 0x0e:
                write("wPaletteThread_mode", 0)
            write("wKeysPressed", key)
            write("wFrameCounter", tick & 255)
            run("updateSpecialObjects", "updateItems", "setEnemyTargetToLinkPosition", "updateEnemies",
                "updateInteractions", "updateParts", "loadLinkAndCompanionAnimationFrame", "updateChangedTileQueue",
                "updateItemsPost", "checkEnemyAndPartCollisionsIfTextInactive", "screenTransitionState2", "updateCamera")
            smoke = next((part for part in range(0xd0c0,0xe000,0x100)
                          if memory[1,part] and memory[1,part+1] == 2), 0)
            records.extend(bytes((key,)) + position() + camera() +
                           bytes((read("wLinkHealth"), read("wNumEnemies"), memory[layout+0x7a],
                                  memory[layout+0x8e], memory[collision+0x8e], int(bool(smoke)), memory[remembered])))
            for slot in slots:
                raw = bytes(memory[1,slot:slot+0x40])
                records.extend(bytes((int(bool(raw[0])), raw[0x29], raw[0x2d], raw[0x2b], raw[0x2c])) + raw[10:14])
            if collect_heart:
                active = read("wTextIsActive") != 0
                heart = next((i for i in range(0xd240,0xe000,0x100)
                              if memory[1,i] and memory[1,i+1] == 0x60), 0)
                if tick > 188:
                    heart_frames.extend(bytes((key,)) + position() + camera() +
                                        bytes((read("wNumHeartPieces"), memory[flags] & 0x20, int(active),
                                               memory[1,heart+4] if heart else 0)))
                if active != (tick == len(keys)):
                    raise RuntimeError(f"Native heart pickup timing changed at update {tick}.")
                continue
            if bool(read("wScrollMode") & 4) != (tick == len(keys)):
                raise RuntimeError(f"Unexpected east passage at update {tick}.")
        if collect_heart:
            if len(keys) != 575 or read("wNumHeartPieces") != 1 or memory[flags] & 0x20 == 0 or (
                    read("wTextIndexH"), read("wTextIndexL")) != (4, 0x17):
                raise RuntimeError("The fixed heart pickup did not publish its native award.")
            digest = sha256(heart_frames).hexdigest()
            if digest != "b32500f2c4debdb4ec8bcc59cfe8bcc213897d2d51930ce35d34482de1a95e53":
                raise RuntimeError(f"Unexpected native fixed treasure route: {digest}.")
            print("Native ground heart pickup:", len(heart_frames) // 11, digest)
            target = pressure_proof.with_name("ages-heart-route.orhr")
            temporary = target.with_suffix(".tmp")
            temporary.write_bytes(b"ORHR\x01" + heart_frames)
            temporary.replace(target)
            return
        combat_digest = sha256(records).hexdigest()
        if combat_digest != "59f5f1b0b730861de3c5d1f40dc972aefec5b61185223194c8863e6c55b06945":
            raise RuntimeError(f"Unexpected native Stalfos combat trace: {combat_digest}.")
        print("Native Stalfos combat and block:", len(keys), combat_digest)
        run("getNextActiveRoom", "loadScreenMusic", "loadTilesetData")
        if read("wActiveRoom") != 7:
            raise RuntimeError("The Stalfos east exit did not select room $0407.")
        write("wActiveTriggers", 0)
        write("wLoadingRoom", read("wActiveRoom"))
        write("wScrollMode", 8)
        run("loadTilesetAndRoomLayout", "loadRoomCollisions", "generateVramTilesWithRoomChanges")
        east = bytearray()
        for tick in range(1, 57):
            memory[0xffa3] = 0
            # The isolated runner does not dispatch VBlank uploads. Drain
            # the prior frame's queue so it cannot overwrite scroll registers.
            write("hVBlankFunctionQueueTail", 0)
            run(f"screenTransitionState{read('wScreenTransitionState')}")
            east.extend(position() + camera() + bytes((read("wGfxRegs2.SCY"), read("wScreenTransitionState"), read("wScrollMode"))))
            if (read("wScreenTransitionState") == 2) != (tick == 56):
                raise RuntimeError(f"Unexpected Stalfos east scroll handoff at update {tick}.")
        scroll_digest = sha256(east).hexdigest()
        if scroll_digest != "d18ae4f4d06b873a9de0daeb028e00e9038c546a4a9f7a3575a0cfa1f89b737c":
            raise RuntimeError(f"Unexpected native Stalfos east scroll: {scroll_digest}.")
        print("Native Stalfos east:", scroll_digest)
        target = pressure_proof.with_name("ages-stalfos-east.orse")
        temporary = target.with_suffix(".tmp")
        temporary.write_bytes(b"ORSE\x01" + records + east)
        temporary.replace(target)
        if past_tree:
            past_tree_route(pressure_proof, capture_sprite)

    def past_tree_route(pressure_proof, capture_sprite):
        write("wcc05", 3)
        write("wScrollMode", 8)
        run("setObjectsEnabledTo2", "clearObjectsWithEnabled2", "initializeRoom")
        write("wPaletteThread_mode", 0)
        write("wScrollMode", 1)
        records = bytearray()

        def sample(key, phase):
            records.extend(bytes((key, read("wActiveGroup"), read("wActiveRoom"))) + position() + camera() +
                           bytes((memory[1, LINK+8], read("wEnteredWarpPosition"), phase)))

        def walk(buttons, trigger_at_end):
            for tick, key in enumerate(buttons, 1):
                memory[0xffa3] = 0
                write("hVBlankFunctionQueueTail", 0)
                write("wKeysPressed", key)
                write("wFrameCounter", tick & 255)
                run("updateSpecialObjects", "updateItems", "setEnemyTargetToLinkPosition", "updateEnemies",
                    "updateInteractions", "updateParts", "loadLinkAndCompanionAnimationFrame", "updateChangedTileQueue",
                    "updateItemsPost", "checkEnemyAndPartCollisionsIfTextInactive", "screenTransitionState2", "updateCamera",
                    "func_60e9")
                triggered = not read("wScrollMode")
                sample(key, 1 if triggered else 0)
                if triggered != (trigger_at_end and tick == len(buttons)):
                    raise RuntimeError(f"Native Tree stair trigger changed at update {tick}.")

        def handoff(source, selector, group, room, source_mode, handoff_mode, facing, tile, arrival, large):
            if (read("wWarpDestGroup"), read("wWarpDestRoom"), read("wWarpTransition")) != (group, selector, source_mode):
                raise RuntimeError("Unexpected original north route destination selector.")
            memory[1, LINK+4:LINK+7] = [0x0a,0,0]
            write("hActiveObjectType", 0)  # Link normally runs through the special-object dispatcher.
            run("linkState0a")
            if read("wWarpTransition2") != handoff_mode or read("wActiveRoom") != source:
                raise RuntimeError("The tile warp did not hand off in one native update.")
            sample(0, 2)
            routines = list(LOAD_ROOM)
            if large:
                routines.insert(3, "loadDungeonLayout")
            run("applyWarpDest", *routines, "setEnteredWarpPosition")
            if (read("wActiveGroup"), read("wActiveRoom"), read("wWarpTransition")) != (group, room, 0x81):
                raise RuntimeError("Original stair transition loaded the wrong room.")
            write("wWarpTransition2", 0)
            write("wLinkForceState", 0)
            write("wScreenTransitionState", 2)
            write("wScrollMode", 1)
            write("wDisableLinkCollisionsAndMenu", 0)
            write("wMenuDisabled", 0)
            write("wDisabledObjects", 0)
            memory[1, LINK+4:LINK+7] = [0x0a,0,0]
            write("hActiveObjectType", 0)
            run("linkState0a", "resetCamera")
            if position() != bytes.fromhex(arrival) or (memory[1, LINK+8], read("wEnteredWarpPosition")) != (facing, tile):
                raise RuntimeError(f"Unexpected original stair arrival: {position().hex()}, facing {memory[1, LINK+8]}, tile {read('wEnteredWarpPosition')}, group {read('wActiveGroup')}, tileset {read('wTilesetLayout')}, tile data {memory[labels['wRoomLayout'][1]+tile]}.")
            sample(0, 0)

        walk([0x10]*111 + [0x40]*126, True)
        handoff(7, 0x1d, 1, 0x38, 4, 1, 2, 0x52, "be583e28", False)
        if masked_moblin:
            snapshot = state_snapshot()
            rescue_opening(pressure_proof, capture_sprite)
            restore(snapshot)
            rescue_opening(pressure_proof, capture_sprite, delayed=True)
            restore(snapshot)
            rescue_opening(pressure_proof, capture_sprite, continuous=True)
            restore(snapshot)
            masked_moblin_route(pressure_proof, capture_sprite)
            restore(snapshot)
        if south_gate:
            snapshot = state_snapshot()
            gate_opening(pressure_proof, capture_sprite)
            restore(snapshot)
        if saved_sprout:
            snapshot = state_snapshot()
            saved_sprout_route(pressure_proof)
            restore(snapshot)
        # Keep the story actors out of this movement-only capture; the tile
        # warp and its suppression use the actual admitted room and collisions.
        walk([0]*3 + [0x40]*16 + [0x80]*8, True)
        handoff(0x38, 9, 4, 7, 2, 3, 3, 0x17, "be183e78", True)
        walk([0], False)
        digest = sha256(records).hexdigest()
        if digest != "9fd874ea719da2f1b12390306524e984139c8c690551a6926012946111d21e47":
            raise RuntimeError(f"Native past Tree round trip changed: {digest}.")
        print("Native past Tree round trip:", len(records) // 12, digest)
        target = pressure_proof.with_name("ages-past-tree-route.orpt")
        temporary = target.with_suffix(".tmp")
        temporary.write_bytes(b"ORPT\x01" + records)
        temporary.replace(target)


    def rescue_opening(pressure_proof, capture_sprite, delayed=False, continuous=False):
        # The connected approach is reused, then the native loader admits
        # the same Sprout object in its unsaved story state.
        write("wMakuTreeState", 1)
        globals_at = labels["wGlobalFlags"][1]
        memory[globals_at + 2] &= ~4
        write("wcc05", 3)
        write("wScrollMode", 1)
        run("setObjectsEnabledTo2", "clearObjectsWithEnabled2", "initializeRoom")
        write("wScrollMode", 1)
        if continuous:
            # Also compare the connected engine's natural pre-encounter
            # random state using the original actors, without resetting
            # RNG after their conversion or during the fight.
            memory[0xff94:0xff96] = [0x3a,0x4f]
        scene = 0xcfc0
        layout = labels["wRoomLayout"][1]
        collision = labels["wRoomCollisions"][1]
        trace = bytearray()
        poses = []
        pose_indices = {}
        events = []
        tile_patch = None
        frames = 437 if delayed else 381
        for tick in range(1, frames + 1):
            if read("wTextIsActive"):
                write("wTextIsActive", 0)
            memory[0xffa3] = 0
            write("hVBlankFunctionQueueTail", 0)
            key = 0x40 if memory[scene] == 5 and (not delayed or tick >= 300) else 0
            write("wKeysPressed", key)
            write("wFrameCounter", tick & 255)
            # Each caller shares the actual object state. Run the calls
            # separately to keep the harness out of the enlarged scene stack.
            for routine in ("updateSpecialObjects", "updateItems", "setEnemyTargetToLinkPosition", "updateEnemies",
                            "updateInteractions", "updateParts", "loadLinkAndCompanionAnimationFrame", "updateChangedTileQueue",
                            "updateItemsPost", "checkEnemyAndPartCollisionsIfTextInactive", "updateCamera"):
                run(routine)
            if read("hVBlankFunctionQueueTail"):
                run("runVBlankFunctions")
            if tick == 66:
                snapshot = state_snapshot()
                palette = labels["w2TilesetBgPalettes"][1]
                memory[0xff68] = 0x80
                for value in memory[2, palette:palette+64]:
                    memory[0xff69] = value
                memory[0xff42], memory[0xff43], memory[0xff40] = 0, 0, 0x81
                emulator.tick(3, True)
                tile_patch = emulator.screen.ndarray[80:96, 32:48, :3].tobytes()
                restore(snapshot)
            text = (read("wTextIndexH") - 4) * 256 + read("wTextIndexL") if read("wTextIsActive") else 0
            if text:
                events.append((tick, text))
            trace.extend(bytes((key,)) + position() + bytes((memory[1, LINK+8], memory[scene],
                         int(bool(read("wDisabledObjects"))), read("wDisableScreenTransitions"),
                         read("wNumEnemies"), memory[layout+0x52], memory[collision+0x52])) + text.to_bytes(2, "little"))
            for obj, subtype in ((0x88, 1), (0x96, 0), (0x96, 1), (5, 0)):
                slot = next((p for p in range(0xd240,0xe000,0x100) if memory[1,p] and
                             memory[1,p+1] == obj and memory[1,p+2] == subtype), None)
                raw = bytes(memory[1,slot:slot+0x40]) if slot is not None else bytes(0x40)
                pose = 0xff
                if raw[0x1a] & 0x80:
                    marker = (obj, *raw[0x1c:0x20])
                    if marker not in pose_indices:
                        image = capture_sprite(slot)
                        if image not in poses:
                            poses.append(image)
                        pose_indices[marker] = poses.index(image)
                    pose = pose_indices[marker]
                trace.extend(bytes((int(bool(raw[0])), raw[8])) + raw[10:16] + bytes((pose,)))
        if events != [(125, 0x1202), (215, 0x05d0), (393 if delayed else 337, 0x1203)] or (
                read("wNumEnemies") != 2 or read("wDisabledObjects") != 0 or position() != bytes.fromhex("be493e28")):
            raise RuntimeError(f"The original unsaved rescue opening changed: {events}.")
        if continuous:
            continuous_rescue(pressure_proof, capture_sprite)
            return
        if delayed:
            # Keep the canonical pose IDs if the delayed route sees the
            # same sprite frames in a different order.
            canonical = pressure_proof.with_name("ages-rescue-opening.orri").read_bytes()
            canonical_poses = [canonical[776+i*2304:776+(i+1)*2304] for i in range(canonical[5])]
            canonical_poses.extend(pose for pose in poses if pose not in canonical_poses)
            pose_codes = [canonical_poses.index(pose) for pose in poses]
            for row in range(0, len(trace), 50):
                for actor_pose in (22, 31, 40, 49):
                    if trace[row+actor_pose] != 0xff:
                        trace[row+actor_pose] = pose_codes[trace[row+actor_pose]]
            poses = canonical_poses
        artwork = b"".join(poses)
        trace_digest, art_digest = sha256(trace).hexdigest(), sha256(artwork).hexdigest()
        expected_trace, expected_art = (
            ("40bd7b75a25c0beae0cb3783e9ba35ffae9d0aa9d2ae2a5c71102a633565e812",
             "98d5031e85477ac9c49806150a43c7b325fa757f82fc7ee8389cde70b815d44a")
            if delayed else
            ("be01203d40771e92fcf9be88a17dfb84b1dae762948487fa320cac795d5361ae",
             "d23d90f2337370e1bed21999fb46900892d4214ae3a697f9b5ebb41454d4af7c")
        )
        if (trace_digest, art_digest) != (expected_trace, expected_art):
            raise RuntimeError(f"The original rescue opening trace or artwork changed: {trace_digest}, {art_digest}.")
        print(f"Native rescue opening ({frames} updates) SHA-256:", trace_digest)
        print("Native opening artwork:", len(poses), art_digest)
        tile_digest = sha256(tile_patch).hexdigest()
        if tile_digest != "7f21b78432f7a0745d7adeaa3e2641af54f6ce36ad2dd811ae3ed05893a4f1b8":
            raise RuntimeError(f"The original rescue opening tile patch changed: {tile_digest}.")
        print("Native opening tile patch:", tile_digest)
        target = pressure_proof.with_name("ages-rescue-opening-delayed.orri" if delayed else "ages-rescue-opening.orri")
        temporary = target.with_suffix(".tmp")
        temporary.write_bytes(b"ORRI\x03" + bytes((len(poses),)) + frames.to_bytes(2, "little") + tile_patch + artwork + trace)
        temporary.replace(target)
        if not delayed:
            # Release the canonical presentation separately from test inputs.
            room = (1, 0x38)
            output = target.with_name(f"ages-encounter-opening-{room[0]:02x}{room[1]:02x}.oroa")
            temporary = output.with_suffix(".tmp")
            temporary.write_bytes(b"OROA\x01" + bytes((*room, len(poses))) + tile_patch + artwork)
            temporary.replace(output)

    def continuous_rescue(pressure_proof, capture_sprite):
        fight = (
            (0x40,7), (0x10,2), (0x40,1), (0x10,3), (0x40,1), (0x10,3), (0x40,1), (0x10,3),
            (0x40,1), (0x10,2), (0x40,1), (0x10,3), (0x40,1), (0x10,3), (0x40,1), (0x10,23),
            (0x40,1), (0x10,1), (0x40,1), (0x10,1), (0x40,1), (0x10,1), (0x40,1), (0x10,1),
            (0x40,1), (0x10,1), (0x40,3), (0x10,1), (0x40,3), (0x10,1), (0x40,30), (0x10,1),
            (0x40,2), (0x41,1), (0x10,23), (0x80,2), (0x10,1), (0x80,3), (0x10,1), (0x80,3),
            (0x10,1), (0x80,3), (0x10,1), (0x80,3), (0x10,1), (0x80,3), (0x10,1), (0x80,3),
            (0x10,1), (0x80,3), (0x10,1), (0x80,1), (0x10,1), (0x80,1), (0x10,1), (0x80,1),
            (0x10,1), (0x80,1), (0x10,1), (0x80,31), (0x10,1), (0x81,1), (0x80,6), (0,51),
        )
        keys = [key for key, count in fight for _ in range(count)]
        if len(keys) != 260:
            raise RuntimeError("The continuous rescue fixture has an incorrect fight length.")
        trace = bytearray()
        events = []
        globals_at = labels["wGlobalFlags"][1]

        sprout_trace = bytearray()
        sprout_poses = []
        sprout_art_codes = {}
        last_sprout = None

        def sample_sprout(tick):
            nonlocal last_sprout
            inside_tree = (read("wActiveGroup"), read("wActiveRoom")) == (1, 0x38)
            slot = next((p for p in range(0xd240,0xe000,0x100) if memory[1,p] and memory[1,p+1] == 0x88), None) if inside_tree else None
            raw = bytes(memory[1,slot:slot+0x40]) if slot is not None else bytes(0x40)
            pose = 0xff
            if raw[0x1a] & 0x80:
                marker = raw[0x1c:0x20]
                if marker not in sprout_art_codes:
                    pixels = capture_sprite(slot)
                    if pixels not in sprout_poses:
                        sprout_poses.append(pixels)
                    sprout_art_codes[marker] = sprout_poses.index(pixels)
                pose = sprout_art_codes[marker]
            sprout_trace.extend(bytes((int(bool(raw[0])), pose, raw[0x26], raw[0x27])) +
                                raw[8:9] + raw[10:16])
            state = (int(bool(raw[0])), pose, raw[0x26], raw[0x27], raw[0x18:0x1a].hex())
            if last_sprout is None or state[0] != last_sprout[0] or state[-1] != last_sprout[-1]:
                print("Rescue Sprout state", tick, state, flush=True)
            last_sprout = state

        def sample(key, phase, tick):
            link = bytes(memory[1, LINK:LINK+64])
            group, room = read("wActiveGroup"), read("wActiveRoom")
            room_flag = memory[labels["wGroup1RoomFlags"][1] + room]
            text = (read("wTextIndexH") - 4) * 256 + read("wTextIndexL") if read("wTextIsActive") else 0
            if text:
                events.append((tick, text))
            story_flags = int(bool(memory[globals_at+2] & 4)) | (int(bool(memory[globals_at+7] & 0x80)) << 1)
            trace.extend(bytes((key, group, room, phase)) + position() + camera() +
                         bytes((link[8], read("wLinkHealth"), link[0x25], link[0x2b], link[0x2c],
                                link[0x2d], read("wNumEnemies"), int(bool(read("wDisabledObjects"))),
                                read("wDisableScreenTransitions"), room_flag, read("wMakuTreeState"),
                                read("wMakuMapTextPast"), story_flags)) + text.to_bytes(2, "little") +
                         bytes(memory[0xff94:0xff96]))
            sample_sprout(tick)
            for slot in (0xd080, 0xd180):
                raw = bytes(memory[1,slot:slot+0x40])
                trace.extend(bytes((int(bool(raw[0])), raw[0x29], raw[0x2d], raw[0x2b], raw[0x2c])) + raw[10:14])

        keys += [0]*372 + [0x80]*66
        for tick, key in enumerate(keys, 382):
            if read("wTextIsActive"):
                write("wTextIsActive", 0)
            memory[0xffa3] = 0
            write("hVBlankFunctionQueueTail", 0)
            write("wKeysPressed", key)
            write("wFrameCounter", tick & 255)
            for routine in ("updateSpecialObjects", "updateItems", "setEnemyTargetToLinkPosition", "updateEnemies",
                            "updateInteractions", "updateParts", "loadLinkAndCompanionAnimationFrame", "updateChangedTileQueue",
                            "updateItemsPost", "checkEnemyAndPartCollisionsIfTextInactive", "screenTransitionState2", "updateCamera", "func_60e9"):
                run(routine)
            if read("hVBlankFunctionQueueTail"):
                run("runVBlankFunctions")
            triggered = not read("wScrollMode")
            sample(key, int(triggered), tick)
            if triggered != (tick == 1079):
                raise RuntimeError(f"The continuous departure changed at update {tick}.")
        if (events != [(540,0x05d1),(641,0x05d2),(849,0x05d3),(1011,0x05d6),(1076,0x05d4)] or
                (read("wWarpTransition"), read("wWarpDestGroup"), read("wWarpDestRoom")) != (0x53,1,3)):
            raise RuntimeError(f"The continuous rescue script selected unexpected events: {events}.")
        memory[1, LINK+4:LINK+7] = [0x0a,0,0]
        for offset in range(1,18):
            write("hActiveObjectType", 0)
            run("linkState0a", "updateCamera")
            ready = bool(read("wWarpTransition2"))
            sample(0, 2 if ready else 1, 1079 + offset)
        run("applyWarpDest", *LOAD_ROOM, "setEnteredWarpPosition", "resetCamera")
        write("wWarpTransition2", 0)
        write("wLinkForceState", 0)
        write("wScreenTransitionState", 2)
        write("wScrollMode", 1)
        memory[1, LINK+4:LINK+7] = [0x0a,0,0]
        for offset in range(1,30):
            write("hActiveObjectType", 0)
            run("linkState0a", "updateCamera")
            ready = memory[1, LINK+4] != 0x0a
            sample(0, 0 if ready else 2, 1096 + offset)
        if position() != bytes.fromhex("660b2550") or read("wLinkHealth") != 2 or read("wActiveRoom") != 0x48:
            raise RuntimeError(f"The continuous rescue arrived at an unexpected state: {position().hex()}.")
        digest = sha256(trace).hexdigest()
        if digest != "83e9c68b022b74b1d5613e08da7d4d256f483374a4f7213ecba41f8cb64a1e4c":
            raise RuntimeError(f"The original continuous rescue trace changed: {digest}.")
        print("Native continuous rescue SHA-256:", digest, len(trace)//45)
        sprout_art = b"".join(sprout_poses)
        sprout_art_digest = sha256(sprout_art).hexdigest()
        sprout_trace_digest = sha256(sprout_trace).hexdigest()
        if (sprout_art_digest, sprout_trace_digest) != (
                "70c5dd43696476e7f8ed4ae818fe31c26a4381a9a9347c01bb26bf6c2881db23",
                "c738b606966222e7d10dca14a597eb6243a30ac6ed0f26b1b7e663f928cb9d5a"):
            raise RuntimeError(f"The original Sprout reaction changed: {sprout_art_digest}, {sprout_trace_digest}.")
        print("Native rescue Sprout:", len(sprout_poses), sprout_art_digest, "trace", sprout_trace_digest)
        target = pressure_proof.with_name("ages-rescue-sprout.orsp")
        temporary = target.with_suffix(".tmp")
        temporary.write_bytes(b"ORSP\x01" + bytes((len(sprout_poses),)) + sprout_art + sprout_trace)
        temporary.replace(target)
        room = (1, 0x38)
        target = pressure_proof.with_name(f"ages-encounter-observer-{room[0]:02x}{room[1]:02x}.orvo")
        temporary = target.with_suffix(".tmp")
        temporary.write_bytes(b"ORVO\x01" + bytes((*room, len(sprout_poses))) + sprout_art)
        temporary.replace(target)
        target = pressure_proof.with_name("ages-rescue-continuous.orrc")
        temporary = target.with_suffix(".tmp")
        temporary.write_bytes(b"ORRC\x01" + trace)
        temporary.replace(target)
        rescue_revisit(pressure_proof)

    def rescue_revisit(pressure_proof):
        rows = bytearray()

        def sample(key, phase):
            room = read("wActiveRoom")
            flag = memory[labels["wGroup1RoomFlags"][1] + room]
            text = (read("wTextIndexH") - 4) * 256 + read("wTextIndexL") if read("wTextIsActive") else 0
            rows.extend(bytes((key, read("wActiveGroup"), room, phase)) + position() + camera() +
                        bytes((memory[1, LINK+8], flag, read("wNumEnemies"))) + text.to_bytes(2, "little"))
            return text

        for tick in range(1, 25):
            walking_and_warp(0x40)
            triggered = not read("wScrollMode")
            sample(0x40, int(triggered))
            if triggered:
                break
        else:
            raise RuntimeError(f"No native northern edge warp at {position().hex()}.")
        if (read("wWarpTransition"), read("wWarpDestGroup"), read("wWarpDestRoom")) != (0x13,1,4):
            raise RuntimeError("The northern warp selected another room.")
        memory[1, LINK+4:LINK+7] = [0x0a,0,0]
        for offset in range(1,18):
            write("hActiveObjectType", 0)
            run("linkState0a", "updateCamera")
            ready = bool(read("wWarpTransition2"))
            sample(0, 2 if ready else 1)
        run("applyWarpDest", *LOAD_ROOM, "setEnteredWarpPosition", "resetCamera")
        layout, collision = labels["wRoomLayout"][1], labels["wRoomCollisions"][1]
        if (read("wActiveGroup"), read("wActiveRoom"), read("wWarpTransition")) != (1, 0x38, 0x93):
            raise RuntimeError("The original return did not load the past Tree.")
        if bytes(memory[layout+0x73:layout+0x77]) != bytes((0xf9,))*4 or any(memory[collision+0x73:collision+0x77]):
            raise RuntimeError("The original return did not restore the four open gate tiles.")
        write("wcc05", 3)
        run("setObjectsEnabledTo2", "clearObjectsWithEnabled2", "initializeRoom")
        write("wWarpTransition2", 0)
        write("wLinkForceState", 0)
        write("wScreenTransitionState", 2)
        write("wScrollMode", 1)
        memory[1, LINK+4:LINK+7] = [0x0a,0,0]
        for offset in range(1,30):
            write("hActiveObjectType", 0)
            run("linkState0a", "updateCamera")
            ready = memory[1, LINK+4] != 0x0a
            sample(0, 0 if ready else 2)
        if position() != bytes.fromhex("66652550") or read("wNumEnemies"):
            raise RuntimeError("The original return walk-in or saved NPC admission changed.")
        inputs = [0]*2 + [0x40]*60 + [1]
        for tick, key in enumerate(inputs, 1):
            memory[0xffa3] = 0
            write("hVBlankFunctionQueueTail", 0)
            write("wKeysPressed", key)
            write("wFrameCounter", tick)
            run("updateSpecialObjects", "updateInteractions", "loadLinkAndCompanionAnimationFrame", "updateCamera", "func_60e9")
            text = sample(key, 0)
            if text != (0x05d5 if tick == len(inputs) else 0):
                raise RuntimeError(f"Native saved conversation differs at revisit input {tick}: {text:04x}.")
        digest = sha256(rows).hexdigest()
        if digest != "043940364f14290c928ad725016511e70450b00e72273473e330db5c1dfd3454":
            raise RuntimeError(f"Native revisit trace changed: {digest}.")
        print("Native rescue revisit SHA-256:", digest, len(rows)//15)
        target = pressure_proof.with_name("ages-rescue-revisit.orrv")
        temporary = target.with_suffix(".tmp")
        temporary.write_bytes(b"ORRV\x01" + rows)
        temporary.replace(target)


    def masked_moblin_route(pressure_proof, capture_sprite):
        # The real script converts the two placed cutscene objects at
        # shared state $09. Call that original conversion in isolation.
        run("clearDynamicInteractions", "clearReservedInteraction0", "clearReservedInteraction1")
        write("hActiveObjectType", 0x40)
        memory[1, 0xd24a:0xd24e] = [0,0x30,0,0x68]
        memory[1, 0xd34a:0xd34e] = [0,0x30,0,0x38]
        run(("moblin_spawnEnemyHere", None, 0xd2), ("moblin_spawnEnemyHere", None, 0xd3))
        slots = [slot for slot in range(0xd080,0xe000,0x100) if memory[1,slot] and memory[1,slot+1] == 0x20]
        if len(slots) != 2 or read("wNumEnemies") != 2:
            raise RuntimeError("The original scene did not convert its two Masked Moblins.")
        seed = int.from_bytes(bytes(memory[0xff94:0xff96]), "little")
        start = state_snapshot()
        art = {}
        traces = bytearray()

        def advance(key, tick, contact=False):
            memory[0xffa3] = 0
            write("wFrameCounter", tick & 255)
            write("wKeysPressed", key)
            run("updateSpecialObjects", "setEnemyTargetToLinkPosition", "updateEnemies",
                "updateParts", "loadLinkAndCompanionAnimationFrame")
            if contact:
                run("checkEnemyAndPartCollisionsIfTextInactive")

        # Also compare the connected rewrite's naturally observed encounter
        # stream. Only this ROM fixture is seeded; runtime never resets it.
        for selected in (seed, 0x4f3a):
            restore(start)
            memory[0xff94:0xff96] = list(selected.to_bytes(2, "little"))
            trace = bytearray()
            for tick in range(1, 321):
                advance(0, tick)
                trace.extend(memory[0xff94:0xff96])
                for slot in slots:
                    raw = bytes(memory[1, slot:slot+0x40])
                    pose = raw[0x21] & 1
                    index = raw[8]*2 + pose
                    if index not in art:
                        art[index] = capture_sprite(slot)
                    trace.extend(raw[10:14] + bytes((raw[4], raw[6], raw[9], pose, raw[0x20], raw[0x30])))
            print(f"Native Masked Moblin movement seed ${selected:04x}:", sha256(trace).hexdigest())
            traces.extend(selected.to_bytes(2, "little") + trace)
        if set(art) != set(range(8)):
            raise RuntimeError("Native Masked Moblin proof did not see both poses in all four directions.")
        poses = b"".join(art[index] for index in range(8))
        restore(start)
        advance(0, 1)
        contact = bytes(memory[1,slots[0]+0x26:slots[0]+0x29])
        if contact != bytes((6,6,0xfc)):
            raise RuntimeError("The native Masked Moblin body profile changed.")
        contacts = bytearray()
        for x in (0x73, 0x74):
            restore(start)
            memory[1, LINK+10:LINK+14] = [0,0x30,0,x]
            memory[1, LINK+8] = 3
            memory[1, LINK+0x24] = 0x80
            memory[1, LINK+0x25] = 0
            memory[1, LINK+0x2b:LINK+0x2e] = [0,0,0]
            write("wDisableLinkCollisionsAndMenu", 0)
            write("wLinkHealth", 12)
            hit = bytearray()
            for tick in range(18):
                advance(0, tick, contact=True)
                link = bytes(memory[1, LINK:LINK+0x40])
                hit.extend(link[10:14] + bytes((read("wLinkHealth"), link[0x25])) + link[0x2b:0x2e])
            print(f"Native Masked Moblin contact x=${x:02x}:", sha256(hit).hexdigest(), hit[:9].hex())
            contacts.extend(hit)
        # Begin the original script at its battle loop. The opening
        # choreography is intentionally outside this fixture.
        controller = 0xd440
        # Far scripts execute from the native script buffer, with their ROM
        # address retained so in-script jumps resolve back into the buffer.
        bank, script = labels["interaction6b_subid04Script"]
        buffer = labels["wBigBuffer"][1]
        battle_ptr = buffer + labels["interaction6b_subid04Script@twoEnemies"][1] - script

        def install_battle_controller():
            memory[buffer:buffer+256] = list(memory[bank, script:script+256])
            write("hScriptAddressL", script & 255)
            write("hScriptAddressH", script >> 8)
            memory[1, controller:controller+5] = [1, 0x6b, 4, 0, 1]
            memory[1, controller+0x18:controller+0x1a] = list(battle_ptr.to_bytes(2, "little"))

        def battle_text():
            if not read("wTextIsActive"):
                return 0
            low = read("wTextIndexL")
            if read("wTextIndexH") != 9 or low not in (0xd1, 0xd2):
                raise RuntimeError(f"The original battle script selected unexpected text {read('wTextIndexH'):02x}{low:02x}.")
            return low

        controller_trace = bytearray()
        for first_count_at, zero_at in ((5, 65), (None, 5), (5, 12)):
            restore(start)
            install_battle_controller()
            held = 0
            for tick in range(1, 101):
                # Isolate count and text-close inputs; script timing is native.
                remaining = 0 if tick >= zero_at else 1 if first_count_at and tick >= first_count_at else 2
                write("wNumEnemies", remaining)
                closed = held == 4
                if closed:
                    write("wTextIsActive", 0)
                write("hActiveObjectType", 0x40)
                write("hActiveObject", controller >> 8)
                run(("interaction6b_subid04", None, controller >> 8))
                text = battle_text()
                controller_trace.extend((remaining, int(closed), text))
                held = 0 if not text else held + 1

        restore(start)
        memory[0xff94:0xff96] = [0x3a,0x4f]
        write("wInventoryA", 5)
        write("wSwordLevel", 1)
        install_battle_controller()
        sword_trace = bytearray()
        connected_battle = bytearray()
        followup = (
            (0x10, 58), (0x80, 1), (0x10, 1), (0x80, 3), (0x10, 1), (0x80, 3),
            (0x10, 1), (0x80, 3), (0x10, 2), (0x80, 1), (0x10, 1), (0x80, 23),
            (0x10, 1), (0x80, 3), (0x10, 1), (0x81, 1), (0x80, 6), (0, 51),
        )
        keys = [0x40]*27 + [1] + [0]*54
        keys.extend(key for key, length in followup for _ in range(length))
        dialogue_events = []
        for tick, key in enumerate(keys, 1):
            if tick == 83:
                # Model the opening and dismissal as a paused gameplay
                # interval; the captured textbox has its own update proof.
                write("wTextIsActive", 0)
            memory[0xffa3] = 0
            write("wKeysPressed", key)
            write("wFrameCounter", tick & 255)
            run("updateSpecialObjects", "updateItems", "setEnemyTargetToLinkPosition", "updateEnemies",
                "updateInteractions", "updateParts", "loadLinkAndCompanionAnimationFrame", "updateItemsPost",
                "checkEnemyAndPartCollisionsIfTextInactive", "updateCamera")
            text = battle_text()
            if text:
                dialogue_events.append((tick, text))
            smoke = any(memory[1,i] and memory[1,i+1] == 2 for i in range(0xd0c0,0xe000,0x100))
            actors = bytearray()
            for slot in slots:
                raw = bytes(memory[1, slot:slot+0x40])
                actors.extend(bytes((int(bool(raw[0])), raw[0x29], raw[0x2d], raw[0x2b], raw[0x2c])) + raw[10:14])
            link = bytes(memory[1, LINK:LINK+0x40])
            connected_battle.extend(bytes((key,)) + position() + camera() +
                                    bytes((read("wLinkHealth"), read("wNumEnemies"), text, int(smoke),
                                           link[0x25], link[0x2b], link[0x2c], link[0x2d])) + actors)
            if tick <= 64:
                sword_trace.extend(bytes((key,)) + position() + camera() +
                                   bytes((read("wLinkHealth"), read("wNumEnemies"), int(smoke))) + actors)
        if read("wNumEnemies") != 0 or read("wLinkHealth") != 6 or any(memory[1, slot] for slot in slots):
            raise RuntimeError("The original Masked Moblin fight did not finish both defeats.")
        sword_digest = sha256(sword_trace).hexdigest()
        art_digest = sha256(poses).hexdigest()
        if sword_digest != "340140e5b17385c7e9f4664d35f2f4273f0b2ed6291615d20904265431babb18" or (
                art_digest != "870df42506aecfb5ba9bd0b0df370b73a16e39db62b016c6b394eaad966fee47"):
            raise RuntimeError(f"Native Masked Moblin combat or art changed: {sword_digest}, {art_digest}.")
        print("Native Masked Moblin sword and defeat:", sword_digest)
        print("Native Masked Moblin poses:", art_digest)
        if dialogue_events != [(82, 0xd1), (243, 0xd2)]:
            raise RuntimeError(f"The original battle showed different dialogue: {dialogue_events}.")
        controller_digest = sha256(controller_trace).hexdigest()
        connected_digest = sha256(connected_battle).hexdigest()
        if (controller_digest != "b137ec7a371dd86bf448eafbf76a4640513b05b8efbb2745a5bc41f493915d05" or
                connected_digest != "d0d9d8351418faaf829c9133a395cf221e9a72c8b0776461ac4d3de663ed69a7"):
            raise RuntimeError(f"Native rescue dialogue changed: {controller_digest}, {connected_digest}.")
        print("Native encounter dialogue inputs:", controller_digest)
        print("Native encounter dialogue from stair arrival:", connected_digest)
        target = pressure_proof.with_name("ages-rescue-battle.orbd")
        temporary = target.with_suffix(".tmp")
        temporary.write_bytes(b"ORBD\x02" + controller_trace + connected_battle)
        temporary.replace(target)
        target = pressure_proof.with_name("ages-masked-moblin.ormb")
        temporary = target.with_suffix(".tmp")
        temporary.write_bytes(b"ORMB\x03" + poses + contact + bytes((2,)) + traces + contacts + sword_trace)
        temporary.replace(target)

        # Continue from the second actual defeat, pausing gameplay while
        # each independently captured native textbox is visible.
        room_flags = labels["wGroup1RoomFlags"][1] + 0x38
        end_trace = bytearray()
        end_events = []
        for tick in range(244, 568):
            if read("wTextIsActive"):
                write("wTextIsActive", 0)
            memory[0xffa3] = 0
            write("wKeysPressed", 0)
            write("wFrameCounter", tick & 255)
            run("updateSpecialObjects", "updateItems", "setEnemyTargetToLinkPosition", "updateEnemies",
                "updateInteractions", "updateParts", "loadLinkAndCompanionAnimationFrame", "updateItemsPost",
                "checkEnemyAndPartCollisionsIfTextInactive", "updateCamera")
            gate = next((slot for slot in range(0xd240,0xe000,0x100)
                         if memory[1,slot] and memory[1,slot+1] == 0x76), None)
            text = read("wTextIndexL") if read("wTextIsActive") else 0
            if text:
                end_events.append((tick, text))
            end_trace.extend(position() + bytes((memory[1,LINK+1], memory[1,LINK+8],
                             int(bool(read("wDisabledObjects"))), int(gate is not None),
                             memory[room_flags], text, read("wMakuTreeState"),
                             read("wMakuMapTextPast"))))
        if end_events != [(403, 0xd3), (565, 0xd6)] or end_trace[-6:] != bytes((0, 0, 0x80, 0, 1, 0xd6)):
            raise RuntimeError(f"The original victory-to-gate sequence changed: {end_events}, {end_trace[-12:].hex()}.")
        digest = sha256(end_trace).hexdigest()
        if digest != "3de1fef2d16c4bab55267911ab72d53c3409313ed16630031bd552c137ce94f4":
            raise RuntimeError(f"The original victory-to-gate trace changed: {digest}.")
        print("Native victory-to-gate SHA-256:", digest)
        target = pressure_proof.with_name("ages-rescue-gate.orrg")
        temporary = target.with_suffix(".tmp")
        temporary.write_bytes(b"ORRG\x01" + end_trace)
        temporary.replace(target)

        # Retain the rescue script's transition lock until its final line.
        write("wDisableScreenTransitions", 1)
        write("wScreenTransitionState", 2)
        write("wScrollMode", 1)
        departure = bytearray()

        def sample_departure(key, phase):
            text = read("wTextIndexL") if read("wTextIsActive") else 0
            departure.extend(bytes((key, read("wActiveGroup"), read("wActiveRoom"))) + position() + camera() +
                             bytes((memory[1, LINK+8], phase, read("wDisableScreenTransitions"), text)))

        for tick in range(568, 634):
            if read("wTextIsActive"):
                write("wTextIsActive", 0)
            memory[0xffa3] = 0
            write("wKeysPressed", 0x80)
            write("wFrameCounter", tick & 255)
            run("updateSpecialObjects", "updateInteractions", "screenTransitionState2", "updateCamera", "func_60e9")
            triggered = not read("wScrollMode")
            sample_departure(0x80, int(triggered))
            if (triggered != (tick == 633) or bool(read("wTextIsActive")) != (tick == 630) or
                    read("wDisableScreenTransitions") != int(tick <= 630)):
                raise RuntimeError(f"The original departure changed at update {tick}.")
        if (read("wWarpTransition"), read("wWarpDestGroup"), read("wWarpDestRoom")) != (0x53, 1, 3):
            raise RuntimeError("The completed rescue selected a different south exit.")
        memory[1, LINK+4:LINK+7] = [0x0a,0,0]
        for tick in range(1,18):
            write("hActiveObjectType", 0)
            run("linkState0a", "updateCamera")
            ready = bool(read("wWarpTransition2"))
            sample_departure(0, 2 if ready else 1)
            if ready != (tick == 17):
                raise RuntimeError("The original rescue departure walk-off changed length.")
        run("applyWarpDest", *LOAD_ROOM, "setEnteredWarpPosition", "resetCamera")
        if (read("wActiveGroup"), read("wActiveRoom"), read("wWarpTransition")) != (1, 0x48, 0xf3):
            raise RuntimeError("The rescue exit did not admit past Lynna Village.")
        write("wWarpTransition2", 0)
        write("wLinkForceState", 0)
        write("wScreenTransitionState", 2)
        write("wScrollMode", 1)
        memory[1, LINK+4:LINK+7] = [0x0a,0,0]
        for tick in range(1,30):
            write("hActiveObjectType", 0)
            run("linkState0a", "updateCamera")
            ready = memory[1, LINK+4] != 0x0a
            sample_departure(0, 0 if ready else 2)
            if ready != (tick == 29):
                raise RuntimeError("The original Lynna arrival changed length.")
        if position() != bytes.fromhex("370bda50"):
            raise RuntimeError(f"The original rescue arrived in Lynna at {position().hex()}.")
        digest = sha256(departure).hexdigest()
        if digest != "731bb9257c773e0fbc7239d3c74be60043335005e52eebb2ccfb39b0f3e4d49d":
            raise RuntimeError(f"The original rescue departure trace changed: {digest}.")
        print("Native rescue departure SHA-256:", digest)
        target = pressure_proof.with_name("ages-rescue-exit.orre")
        temporary = target.with_suffix(".tmp")
        temporary.write_bytes(b"ORRE\x01" + departure)
        temporary.replace(target)

        arrow_digests = (
            "682e75e02cd052e19268fed8e6cbf6502c0963acec6cbb20187219f0d9cd16f2",
            "156d8a56652e2e9e3f442d72ac77c93ce9b93dcd20ab985a93800865aab55366",
            "1484f5ac427314a70c51e1c4fabb2ee3e23f1fa24484d38f3648a50f5b799551",
        )
        arrows = {}
        traces = bytearray()
        for scenario, keys in enumerate(([0x10]*82 + [0]*18, [0]*100, [0x40] + [0]*49 + [1] + [0]*49)):
            restore(start)
            memory[0xff94:0xff96] = [0x3a,0x4f]
            if scenario != 0:
                memory[1, LINK+10:LINK+14] = [0,0x58,0,0x7a]
            write("wInventoryA", 5)
            write("wSwordLevel", 1)
            trace = bytearray()
            for tick, key in enumerate(keys, 1):
                memory[0xffa3] = 0
                write("wKeysPressed", key)
                write("wFrameCounter", tick & 255)
                run("updateSpecialObjects", "updateItems", "setEnemyTargetToLinkPosition", "updateEnemies",
                    "updateInteractions", "updateParts", "loadLinkAndCompanionAnimationFrame", "updateItemsPost",
                    "checkEnemyAndPartCollisionsIfTextInactive", "updateCamera")
                parts = [slot for slot in range(0xd0c0,0xe000,0x100)
                         if memory[1,slot] and memory[1,slot+1] == 0x1a]
                if len(parts) > 2:
                    raise RuntimeError("The arrow proof exceeded its two slots.")
                trace.extend(bytes((key,)) + position() + bytes((read("wLinkHealth"), len(parts))))
                for part in parts:
                    raw = bytes(memory[1,part:part+0x40])
                    pose = 4 + (raw[0x22] - 0x81) // 3 if raw[4] == 2 else raw[9] >> 3
                    if pose not in arrows:
                        arrows[pose] = capture_sprite(part)
                    trace.extend(raw[10:16] + bytes((raw[9], raw[6], raw[0x2a] if raw[0x2a] & 0x80 else 0, pose)))
                trace.extend(bytes((2 - len(parts)) * 10))
            digest = sha256(trace).hexdigest()
            if digest != arrow_digests[scenario]:
                raise RuntimeError(f"Native arrow scenario {scenario} changed: {digest}.")
            print(f"Native arrow scenario {scenario}:", digest)
            traces.extend(trace)

        # Initialize otherwise unobserved facings with the original part loader.
        for pose in set(range(4)) - arrows.keys():
            restore(start)
            part = 0xd0c0
            memory[1,part:part+0x40] = [0]*0x40
            memory[1,part:part+3] = [1,0x1a,0]
            memory[1,part+9:part+14] = [pose*8,0,0x50,0,0x70]
            run("updateParts")
            arrows[pose] = capture_sprite(part)
        poses = b"".join(arrows[pose] for pose in range(8))
        digest = sha256(poses).hexdigest()
        if digest != "288323f60d6d582d31766f7998d48e69c9fa9be3ca110a04af0215fe13d23767":
            raise RuntimeError(f"Native enemy arrow poses changed: {digest}.")
        print("Native enemy arrow poses:", digest)
        target = pressure_proof.with_name("ages-enemy-arrows.orar")
        temporary = target.with_suffix(".tmp")
        temporary.write_bytes(b"ORAR\x02" + poses + traces)
        temporary.replace(target)

    def gate_opening(pressure_proof, capture_sprite):
        # The rescue script allocates this shared gate interaction after the
        # battle. This proof deliberately isolates that one post-battle action.
        run("clearDynamicInteractions", "clearReservedInteraction0", "clearReservedInteraction1",
            ("loadPaletteHeader", 0x0f), "loadCommonGraphics")
        # The full standard room loader clears the circular tilemap origin
        # and drains prior publications before the new room's first update.
        for name in ("wScreenOffsetX", "wScreenOffsetY", "wChangedTileQueueHead", "wChangedTileQueueTail"):
            write(name, 0)
        memory[1, 0xd240:0xd243] = [1, 0x76, 1]
        tiles = (0x73, 0x74, 0x75, 0x76)
        layout = labels["wRoomLayout"][1]
        collision = labels["wRoomCollisions"][1]
        flag = labels["wGroup1RoomFlags"][1]+0x38
        palette = labels["w2TilesetBgPalettes"][1]
        for bank, name in ((0, "w3VramTiles"), (1, "w3VramAttributes")):
            address = labels[name][1]
            memory[bank, 0x9800:0x9a00] = list(memory[3, address:address+512])

        def picture():
            snapshot = state_snapshot()
            memory[0xff68] = 0x80
            for value in memory[2, palette:palette+64]:
                memory[0xff69] = value
            memory[0xff42], memory[0xff43], memory[0xff40] = 0, 0, 0x81
            emulator.tick(3, True)
            pixels = emulator.screen.ndarray
            result = b"".join(pixels[112:128, (tile & 15)*16:(tile & 15)*16+16, :3].tobytes() for tile in tiles)
            restore(snapshot)
            return result

        tile_frames = [picture()]
        puff_frames = []
        records = bytearray()
        for tick in range(1, 111):
            memory[0xffa3] = 0
            write("hVBlankFunctionQueueTail", 0)
            write("wFrameCounter", tick & 255)
            run("updateInteractions", "updateChangedTileQueue")
            if read("hVBlankFunctionQueueTail"):
                run("runVBlankFunctions")
            if tick in (1, 31, 61, 91):
                tile_frames.append(picture())
            puffs = [slot for slot in range(0xd240,0xe000,0x100) if memory[1,slot] and memory[1,slot+1] == 5]
            if tick <= 19 and puffs:
                puff_frames.append(capture_sprite(puffs[0]))
            records.extend(bytes(memory[layout+tile] for tile in tiles) + bytes(memory[collision+tile] for tile in tiles) +
                           bytes((memory[flag] & 0x80, len(puffs))) +
                           b"".join(bytes((memory[1,slot+11], memory[1,slot+13])) for slot in puffs) +
                           bytes(8 - len(puffs)*2))
        patches = b"".join(tile_frames[1:])
        if len(set(tile_frames)) != 5 or memory[flag] & 0x80 == 0:
            raise RuntimeError(f"The original gate did not publish four visual stages and its flag: {[sha256(f).hexdigest()[:10] for f in tile_frames]}, {memory[flag]:x}.")
        hashes = (sha256(records).hexdigest(), sha256(patches).hexdigest(), sha256(b"".join(puff_frames)).hexdigest())
        if hashes != ("cef06f45573375ed2f56736426c4c2e8246e13ddf5f1778180df09f28b924aa3",
                      "3e5ba008657bb5bcb0b20b28efad6b7a01a2d1f5af2a7107c7e22e5dfa1a0839",
                      "520e4d56180c2d3c903e5ee4849e66f1da3122bcb869876d00d9806bc87f4f40"):
            raise RuntimeError(f"Native gate proof changed: {hashes}.")
        print("Native southern gate:", hashes[0], "PPU stages:", hashes[1], "puffs:", len(puff_frames), hashes[2])
        walk = gate_exit_route()
        target = pressure_proof.with_name("ages-south-gate.orgt")
        temporary = target.with_suffix(".tmp")
        temporary.write_bytes(b"ORGT\x02" + patches + bytes((len(puff_frames),)) + b"".join(puff_frames) + records + walk)
        temporary.replace(target)

    def gate_exit_route():
        # This is the completed-gate state, not the rescue script or its
        # final dialogue. The original source re-enables transitions after it.
        write("wDisableScreenTransitions", 0)
        write("wDisabledObjects", 0)
        write("wDisableLinkCollisionsAndMenu", 0)
        write("wMenuDisabled", 0)
        trace = bytearray()

        def sample(key, phase):
            trace.extend(bytes((key, read("wActiveGroup"), read("wActiveRoom"))) + position() + camera() +
                         bytes((memory[1, LINK+8], phase)))

        for tick, key in enumerate([0x10]*40 + [0x80]*34, 1):
            write("wKeysPressed", key)
            run("updateSpecialObjects", "screenTransitionState2", "updateCamera", "func_60e9")
            triggered = not read("wScrollMode")
            sample(key, int(triggered))
            if triggered != (tick == 74):
                raise RuntimeError(f"Native gate exit trigger changed at update {tick}.")
        if (read("wWarpTransition"), read("wWarpDestGroup"), read("wWarpDestRoom")) != (0x53, 1, 3):
            raise RuntimeError("The completed gate selected a different south exit.")
        memory[1, LINK+4:LINK+7] = [0x0a,0,0]
        for tick in range(1,18):
            write("hActiveObjectType", 0)
            run("linkState0a", "updateCamera")
            ready = bool(read("wWarpTransition2"))
            sample(0, 2 if ready else 1)
            if ready != (tick == 17):
                raise RuntimeError("Native southern edge walk-off changed length.")
        run("applyWarpDest", *LOAD_ROOM, "setEnteredWarpPosition", "resetCamera")
        if (read("wActiveGroup"), read("wActiveRoom"), read("wWarpTransition")) != (1, 0x48, 0xf3):
            raise RuntimeError("The native exit did not admit past Lynna Village.")
        write("wWarpTransition2", 0)
        write("wLinkForceState", 0)
        write("wScreenTransitionState", 2)
        write("wScrollMode", 1)
        memory[1, LINK+4:LINK+7] = [0x0a,0,0]
        for tick in range(1,30):
            write("hActiveObjectType", 0)
            run("linkState0a", "updateCamera")
            ready = memory[1, LINK+4] != 0x0a
            sample(0, 0 if ready else 2)
            if ready != (tick == 29):
                raise RuntimeError("Native past Lynna walk-in changed length.")
        if position() != bytes.fromhex("be0b3e50"):
            raise RuntimeError("Unexpected native past Lynna arrival.")
        digest = sha256(trace).hexdigest()
        if digest != "23955e9e296c8cdcda34353032e27bd3d5c2fc648d1625f6759bbf615edfbe72":
            raise RuntimeError(f"Native past Lynna exit changed: {digest}.")
        print("Native south exit:", len(trace) // 11, digest)
        return trace

    def saved_sprout_route(pressure_proof):
        # The connected walking fixture already has the rescue flag set.
        # Select the actual post-rescue state explicitly, not the rescue event.
        write("wMakuTreeState", 1)
        # An empty A slot isolates NPC admission from missed-press sword swings.
        write("wInventoryA", 0)
        write("wInventoryB", 0)
        write("wcc05", 3)
        run("setObjectsEnabledTo2", "clearObjectsWithEnabled2", "initializeRoom")
        write("wScrollMode", 1)

        records = bytearray()
        # First A is out of range; the second is in range but facing away.
        # Only the final A may open the actual NPC script's textbox.
        inputs = [0]*2 + [1] + [0x10]*40 + [0x40]*39 + [0x80] + [1] + [0x40] + [1]
        for tick, key in enumerate(inputs, 1):
            memory[0xffa3] = 0
            write("hVBlankFunctionQueueTail", 0)
            write("wKeysPressed", key)
            write("wFrameCounter", tick & 255)
            run("updateSpecialObjects", "updateInteractions", "loadLinkAndCompanionAnimationFrame", "updateCamera", "func_60e9")
            opened = bool(read("wTextIsActive"))
            records.extend(bytes((key,)) + position() + camera() + bytes((memory[1, LINK+8], int(opened))))
            if opened != (tick == len(inputs)):
                raise RuntimeError(f"Native saved Sprout opens unexpectedly at update {tick}: {position().hex()}.")
        if (read("wTextIndexH"), read("wTextIndexL")) != (9, 0xd5):
            raise RuntimeError("The original saved Sprout selected the wrong conversation.")
        # ORDG separately proves the original textbox close. Resume the
        # producer with the text thread released and repeat the same A press.
        write("wTextIsActive", 0)
        for key in (0, 1):
            write("wKeysPressed", key)
            run("updateSpecialObjects", "updateInteractions")
            opened = bool(read("wTextIsActive"))
            records.extend(bytes((key,)) + position() + camera() + bytes((memory[1, LINK+8], int(opened))))
            if opened != (key == 1) or (opened and read("wTextIndexL") != 0xd5):
                raise RuntimeError("The original saved Sprout did not rearm the same conversation.")
        digest = sha256(records).hexdigest()
        if digest != "dbd3bf533e6ee1d7687d394575390b08b9e64ed8377f81fe6e720fc626a6faa0":
            raise RuntimeError(f"Native saved Sprout approach changed: {digest}.")
        print("Native saved Sprout approach and repeat:", len(records) // 9, digest)
        target = pressure_proof.with_name("ages-saved-sprout-route.ornt")
        temporary = target.with_suffix(".tmp")
        temporary.write_bytes(b"ORNT\x01" + records)
        temporary.replace(target)

    def east_route():
        def walk_leg(steps, arrival, collision_type, object_table_size):
            memory[1, LINK+0x26:LINK+0x28] = [6, 6]
            memory[1, LINK+0x24] = collision_type
            write("wcc05", object_table_size)
            arm_room()
            write("wScrollMode", 1)
            run("initializeRoom")
            for frame, key in enumerate(steps):
                write("wKeysPressed", key)
                write("wFrameCounter", frame & 255)
                run("updateSpecialObjects", "updateEnemies", "updateInteractions", "updateParts",
                    "loadLinkAndCompanionAnimationFrame", "updateChangedTileQueue", "screenTransitionState2", "updateCamera")
                if arrival == 0x0b:
                    run("checkEnemyAndPartCollisionsIfTextInactive")
                if bool(read("wScrollMode") & 4) != (frame == len(steps) - 1):
                    raise RuntimeError(f"Native route to {arrival:02x} differs at frame {frame + 1}.")
            run("getNextActiveRoom", "loadScreenMusic", "loadTilesetData")
            if read("wActiveRoom") != arrival:
                raise RuntimeError(f"Native route selected {read('wActiveRoom'):02x} instead of {arrival:02x}.")
            write("wLoadingRoom", arrival)
            write("wScrollMode", 8)
            run("loadTilesetAndRoomLayout", "loadRoomCollisions", "generateVramTilesWithRoomChanges")
            trace = bytearray()
            for tick in range(1, 110):
                transition = read("wScreenTransitionState")
                memory[0xffa3] = 0  # isolated calls omit native queue interrupts
                run(f"screenTransitionState{transition}")
                after = read("wScreenTransitionState")
                trace.extend(position() + camera() + bytes((after, read("wScrollMode"))))
                if after == 2:
                    return tick, sha256(trace).hexdigest()
            raise RuntimeError("Large scroll did not settle.")

        north = [0x40]*155 + [0x20]*17 + [0x40]*36 + [0x10]*17 + [0x40]*25
        memory[1, LINK+0x1a] = 0xc1
        walk_leg(north, 0x0a, 0, 1)
        if position() != bytes.fromhex("00a60078"):
            raise RuntimeError("Wrong original Keese-room arrival.")
        memory[0xff94], memory[0xff95] = 0x5a, 0x71
        east = [0x40]*38 + [0x20]*16 + [0x40]*8 + [0x10]*60 + [0x20]*8 + [0x40]*40 + [0x10]*119
        ticks, digest = walk_leg(east, 0x0b, 0x80, 3)
        layout, collision = labels["wRoomLayout"][1], labels["wRoomCollisions"][1]
        if (ticks != 56 or digest != "5d9e00187eb29dee638bd12fe91865d319b144b7958a37e9fe7b5ca3fe408094" or
                read("wLinkHealth") != 12 or (memory[layout+0x50], memory[collision+0x50], memory[layout+7]) != (0xa0, 0, 0x78)):
            raise RuntimeError(f"Native east handoff differs: {ticks} updates, {digest}.")
        print(f"Native east scroll: {ticks} ticks, Link={position().hex()}, camera={camera().hex()}, SHA={digest}")
        if past_gel_sword or past_gel_clear:
            write("wcc05", 3)
            run("clearEnemies")  # outgoing actors are removed by the scroll handoff
            write("wScrollMode", 8)
            run("initializeRoom")
            write("wScrollMode", 1)
            write("wInventoryA", 5)
            write("wSwordLevel", 1)
            if gel_loot:
                write("wc608", 1)  # Normal player file has flag set for basic drops.
            route_trace = bytearray()
            drop_trace = bytearray()
            last = 282 if past_gel_clear else 72
            for tick in range(1, last + 1):
                memory[0xffa3] = 0  # isolated calls omit native queue interrupts
                # Palette rendering is outside the post-arrival gameplay trace.
                if read("wPaletteThread_mode") > 0x0e:
                    write("wPaletteThread_mode", 0)
                if tick <= 44 or past_gel_clear and (73 <= tick <= 102 or 135 <= tick <= 154 or 189 <= tick <= 205):
                    key = 0x10
                elif past_gel_clear and tick >= 206:
                    key = 0x40
                else:
                    key = int(tick == 45 or past_gel_clear and tick in (103, 155))
                write("wKeysPressed", key)
                write("wFrameCounter", tick & 255)
                run("updateSpecialObjects", "updateItems", "setEnemyTargetToLinkPosition", "updateEnemies",
                    "updateInteractions", "updateParts", "loadLinkAndCompanionAnimationFrame", "updateChangedTileQueue",
                    "updateItemsPost", "checkEnemyAndPartCollisionsIfTextInactive", "screenTransitionState2", "updateCamera")
                count = read("wNumEnemies")
                if gel_loot:
                    drops = []
                    for index in range(16):
                        part = 0xd0c0 + index * 0x100
                        if memory[1, part] and memory[1, part + 1] == 1:
                            drops.append((index, *[memory[1, part + offset] for offset in (2, 4, 10, 11, 12, 13, 14, 15, 0x1a)]))
                    rupee_lo = read("wNumRupees")
                    rupee_hi = memory[labels["wNumRupees"][1] + 1]
                    rupees = (rupee_lo & 15) + 10 * (rupee_lo >> 4) + 100 * (rupee_hi & 15)
                    drop_trace.extend(rupees.to_bytes(2, "little"))
                    drop_trace.append(len(drops))
                    for drop in drops:
                        drop_trace.extend(drop)
                    print("GEL_LOOT", tick, rupees, drops)
                requested = bool(read("wScrollMode") & 4)
                route_trace.extend(position() + bytes((count, memory[layout+0x50], memory[collision+0x50],
                    memory[layout+7], memory[collision+7], read("wLinkLocalRespawnX"), read("wLinkLocalRespawnY"),
                    int(requested), read("wLinkHealth"))))
                if read("wLinkHealth") != 12 or requested != (past_gel_clear and tick == last):
                    raise RuntimeError(f"Native Gel defeat route diverged on update {tick}.")
                if tick == 72 and (count != 2 or position() != bytes.fromhex("00520035")):
                    raise RuntimeError("The sword stopped Link at a different native position.")
            if not past_gel_clear:
                print("Native Gel defeat: 44 updates walking, sword tap, enemy count reaches two at update 72.")
                return

            if gel_loot:
                print(f"Native Gel item and wallet trace ({last} updates): {sha256(drop_trace).hexdigest()}")
            route_digest = sha256(route_trace).hexdigest()
            if route_digest != "a9da3cb42cf658125f511628b18ec34832c89d51f720e78a4599cef014899ce0":
                raise RuntimeError(f"Native Gel gate trace differs: {route_digest}.")
            print(f"Native all-clear route: {last} updates, SHA={route_digest}")
            run("getNextActiveRoom", "loadScreenMusic", "loadTilesetData")
            if read("wActiveRoom") != 8 or position() != bytes.fromhex("00060078"):
                raise RuntimeError("Native clear route did not select the original north room.")
            write("wLoadingRoom", 8)
            write("wScrollMode", 8)
            run("loadTilesetAndRoomLayout", "loadRoomCollisions", "generateVramTilesWithRoomChanges")
            north_trace = bytearray()
            for tick in range(1, 45):
                memory[0xffa3] = 0
                if read("wPaletteThread_mode") > 0x0e:
                    write("wPaletteThread_mode", 0)
                run(f"screenTransitionState{read('wScreenTransitionState')}")
                state = read("wScreenTransitionState")
                north_trace.extend(position() + camera() +
                    bytes((read("wGfxRegs2.SCY"), state, read("wScrollMode"))))
                if (state == 2) != (tick == 44):
                    raise RuntimeError("Native north scroll duration changed.")
            native = sha256(north_trace).hexdigest()
            if native != "57d3e95b0feabf5fd25bde370f3c8db9db1ed0e22b4adf7eb2a513dcb6f5c5cf":
                raise RuntimeError(f"Native north scroll differs: {native}.")
            print(f"Native north scroll: 44 updates, Link={position().hex()}, camera={camera().hex()}, SHA={native}")
            if chest_return is not None:
                chest_return_route(chest_return)

    def northern_door():
        arm_room()
        grid = doorway_grid(range(108, 132), range(6, 22), 0x07)
        print(f"Native north door grid: {len(grid)} positions SHA-256={sha256(grid).hexdigest()}")
        snapshot = state_snapshot()
        stair = bytearray()
        for key in [0x40] * 100 + [0x80] * 100:
            stair.extend(walking_and_warp(key))
        print(f"Native north stairs double: {len(stair) // 8} ticks, Link={position().hex()}, SHA-256={sha256(stair).hexdigest()}")
        restore(snapshot)

        approach = bytearray()
        for tick in range(1, 200):
            approach.extend(walking_and_warp(0x40))
            if not read("wScrollMode"):
                break
        if (read("wWarpDestGroup"), read("wWarpDestRoom"), read("wWarpTransition")) != (0, 0x26, 4):
            raise RuntimeError("The northern stairs did not reach the native Maku Tree warp.")
        print(f"Native north door approach: {tick} ticks, Link={position().hex()}, SHA-256={sha256(approach).hexdigest()}")
        print("Native Tree door arrival:", doorway_handoff(0x38).hex())
        grid = doorway_grid(range(30, 50), range(72, 101), 0x52)
        print(f"Native Tree door grid: {len(grid)} positions SHA-256={sha256(grid).hexdigest()}")

        reenter = bytearray()
        for key in [0] * 4 + [0x10] * 13 + [0x20] * 13:
            reenter.extend(walking_and_warp(key))
            if not read("wScrollMode"):
                break
        if (read("wWarpDestGroup"), read("wWarpDestRoom"), read("wWarpTransition")) != (4, 0x0a, 4):
            raise RuntimeError("The Maku Tree re-entry did not reopen the north door.")
        print(f"Native Tree re-entry: {len(reenter) // 8} ticks, Link={position().hex()}, SHA-256={sha256(reenter).hexdigest()}")
        print("Native Path north arrival:", doorway_handoff(1).hex())
        for _ in range(4):
            walking_and_warp(0)
            if not read("wScrollMode"):
                raise RuntimeError("The north door re-triggered on arrival.")

    try:
        emulator.set_emulation_speed(0)
        run(*LOAD_ROOM, "specialObjectSetOamVariables", boot=True)
        memory[1, LINK] = 1
        memory[1, LINK + 4] = 1
        memory[1, LINK + 10:LINK + 14] = [0, 0x36, 0, 0x18]
        write("wScreenTransitionState", 2)
        write("wScrollMode", 1)
        if door_grid:
            probes = bytearray()
            for entered in (0xff, 0x21):
                for y in range(26, 47):
                    for x in range(14, 34):
                        write("wEnteredWarpPosition", entered)
                        write("wScrollMode", 1)
                        write("wMenuDisabled", 0)
                        write("wLinkForceState", 0)
                        memory[1, LINK + 11] = y
                        memory[1, LINK + 13] = x
                        run("func_60e9")
                        probes.append(not read("wScrollMode"))
            print(f"Native doorway grid: {len(probes)} cases SHA-256={sha256(probes).hexdigest()}")
            return

        if past:
            memory[1, LINK + 10:LINK + 14] = [0, 0x30, 0, 0x18]
        approach = bytearray()
        if connected:
            # From the genuine southbound arrival from the Maku Tree, take
            # the town stairs, then loop around to the left-hand doorway.
            memory[1, LINK + 10:LINK + 14] = [0, 0x0b, 0, 0x50]
            write("wLinkHealth", 12)
            write("wLinkMaxHealth", 12)
            write("wActiveRing", 0xff)
            for button, count in ((0x80, 90), (0x20, 56), (0x40, 42)):
                for _ in range(count):
                    write("wKeysPressed", button)
                    run("updateSpecialObjects", "screenTransitionState2", "func_60e9")
                    approach.extend(position() + bytes((read("wScrollMode"),)))
        else:
            for tick in range(1, 25):
                walking(0x40)
                run("func_60e9")
                approach.extend(position() + bytes((read("wScrollMode"),)))
                if not read("wScrollMode"):
                    break
            else:
                raise RuntimeError("The native left door in Lynna City did not trigger.")
        print(f"Lynna doorway: {len(approach) // 5} ticks, Link={position().hex()}, SHA-256={sha256(approach).hexdigest()}")
        if (read("wWarpDestGroup"), read("wWarpDestRoom"), read("wWarpTransition")) != (4, 1 if past else 0, 4):
            raise RuntimeError("The original door selected an unexpected warp.")
        print(f"Door request: group=4 index={1 if past else 0} source transition=4")

        memory[1, LINK + 4] = 0x0a
        run("linkState0a")
        if read("wWarpTransition2") != 1:
            raise RuntimeError("The door did not hand off to the native room loader.")
        run("applyWarpDest", "loadTilesetData", "loadTilesetGraphics", "loadDungeonLayout",
            "loadTilesetAndRoomLayout", "loadRoomCollisions", "generateVramTilesWithRoomChanges",
            "initializeRoomBoundaryAndLoadAnimations")
        selected = (read("wActiveGroup"), read("wActiveRoom"), read("wWarpTransition"))
        if selected != (4, 0x0d if past else 4, 0x93):
            raise RuntimeError(f"The native doorway selected an invalid destination: {selected}.")
        collisions = labels["wRoomCollisions"][1]
        print("Collision SHA-256:", sha256(bytes(memory[collisions:collisions + 192])).hexdigest())
        write("wWarpTransition2", 0)
        write("wLinkForceState", 0)
        write("wScreenTransitionState", 2)
        write("wScrollMode", 1)
        memory[1, LINK + 4] = 0x0a
        memory[1, LINK + 5:LINK + 7] = [0, 0]
        memory[1, LINK + 10] = memory[1, LINK + 12] = 0
        entering = bytearray()
        entry_camera = bytearray()
        for tick in range(1, 40):
            run("linkState0a")
            entering.extend(position())
            if tick == 1:
                # The native preparation pass centers on the already
                # initialized entry position. Isolate that from the fade.
                run("resetCamera")
            else:
                run("updateCamera")
            entry_camera.extend(position() + camera())
            if memory[1, LINK + 4] != 0x0a:
                break
        else:
            raise RuntimeError("The original large-room entry never returned control.")
        print(f"Maku Path arrival: {tick} ticks, Link={position().hex()}, SHA-256={sha256(entering).hexdigest()}")
        run("resetCamera")
        print("Settled-camera origin:", camera().hex())

        if past_doorway:
            arm_room()
            source_walk = bytearray()
            for updates in range(1, 80):
                source_walk.extend(walking_and_warp(0x80))
                if not read("wScrollMode"):
                    break
            if (read("wWarpDestGroup"), read("wWarpDestRoom"), read("wWarpTransition")) != (1, 0, 0x53):
                raise RuntimeError("The past entrance did not select the original Lynna Village return.")
            print(f"Native return approach: {updates} ticks, Link={position().hex()}, SHA-256={sha256(source_walk).hexdigest()}")
            memory[1, LINK + 4] = 0x0a
            memory[1, LINK + 5:LINK + 7] = [0, 0]
            write("wWarpTransition2", 0)
            leaving = bytearray()
            for updates in range(1, 80):
                run("linkState0a")
                leaving.extend(position())
                if read("wWarpTransition2"):
                    break
            print(f"Native return walk-off: {updates} ticks, Link={position().hex()}, SHA-256={sha256(leaving).hexdigest()}")
            run("applyWarpDest", *LOAD_ROOM, "setEnteredWarpPosition")
            if (read("wActiveGroup"), read("wActiveRoom"), read("wWarpTransition"),
                    read("wEnteredWarpPosition")) != (1, 0x48, 0x81, 0x21):
                raise RuntimeError("The original past doorway did not load Lynna Village and suppress its door.")
            memory[1, LINK + 4] = 0x0a
            memory[1, LINK + 5:LINK + 7] = [0, 0]
            write("wScrollMode", 1)
            run("linkState0a")
            if (position() != bytes.fromhex("00280018") or memory[1, LINK + 8] != 2 or memory[1, LINK + 4] != 1):
                raise RuntimeError("The past return coordinate, facing or final Link state changed.")
            print("Native Lynna Village arrival: $18,$28 facing down")
            return

        if scroll or road or road_exit or past_interior or past_east:
            run("findActiveRoomInDungeonLayout")
            if read("wDungeonMapPosition") != 0x23:
                raise RuntimeError("The ROM did not locate the dungeon entrance.")
            # Detour around the solid stone in $0403 in both directions. Link
            # is unarmed, and each leg begins at the previous native arrival.
            north_detour = ((0x40, 89), (0x20, 16), (0x40, 43), (0x10, 16))
            south_detour = ((0x80, 25), (0x20, 16), (0x80, 43), (0x10, 16))
            legs = ((4, 3, (), 0x40), (3, 4, (), 0x80))
            if past_east:
                legs = ((0x0d, 0x0c, (), 0x40),)
            elif past_interior:
                legs = ((0x0d, 0x0c, (), 0x40), (0x0c, 0x0d, (), 0x80))
            elif road or road_exit:
                legs = (
                    (4, 3, (), 0x40), (3, 2, north_detour, 0x40), (2, 1, (), 0x40),
                    (1, 2, (), 0x80), (2, 3, (), 0x80), (3, 4, south_detour, 0x80),
                )

            for source, destination, setup, buttons in legs:
                approach = bytearray()

                def advance(key):
                    walking(key)
                    crossing = read("wScrollMode") & 4
                    if not crossing:
                        run("updateCamera")
                    approach.extend(position() + camera())
                    return crossing

                for key, count in setup:
                    for _ in range(count):
                        if advance(key):
                            raise RuntimeError(f"Native room {source:02x} exited before the detour.")
                    if road:
                        print(f"Detour {source:02x} input={key:02x} ticks={count} Link={position().hex()}")
                for _ in range(200):
                    if advance(buttons):
                        break
                else:
                    raise RuntimeError(f"No native large exit from {source:02x} {position().hex()}")
                print(f"Approach {source:02x}: {len(approach) // 6} ticks pos={position().hex()} cam={camera().hex()} SHA={sha256(approach).hexdigest()}")
                run("getNextActiveRoom", "loadScreenMusic", "loadTilesetData")
                if read("wActiveRoom") != destination:
                    raise RuntimeError(f"Native next room {read('wActiveRoom'):02x} is unexpected")
                write("wLoadingRoom", read("wActiveRoom"))
                write("wScrollMode", 8)
                run("loadTilesetAndRoomLayout", "loadRoomCollisions", "generateVramTilesWithRoomChanges")
                collision = labels["wRoomCollisions"][1]
                print("Collision digest", sha256(bytes(memory[collision:collision+192])).hexdigest())
                scroll = bytearray()
                for tick in range(1,110):
                    transition = read("wScreenTransitionState")
                    memory[0xffa3] = 0  # isolated calls omit native queue interrupts
                    run(f"screenTransitionState{transition}")
                    after = read("wScreenTransitionState")
                    row = position()+camera()+bytes((read("wGfxRegs2.SCY"),read("wGfxRegs2.SCX"),after,read("wScrollMode")))
                    scroll.extend(row)
                    if after == 2:
                        break
                else:
                    raise RuntimeError("Large scroll did not settle.")
                print(f"Scroll {source:02x}→{destination:02x}: {tick} ticks final={row.hex()} SHA={sha256(scroll).hexdigest()}")
                if past_east:
                    east_route()
                    return
                if road_exit and destination == 1:
                    northern_door()
                    return
            return

        if connected:
            print("Walk-in position and camera SHA-256:", sha256(entry_camera).hexdigest())
            approach = bytearray()
            for tick in range(1, 38):
                walking(0x80)
                run("func_60e9", "updateCameraPosition")
                approach.extend(position() + camera() + bytes((read("wScrollMode"),)))
                if not (read("wScrollMode") & 0x7f):
                    break
            else:
                raise RuntimeError("The native Path exit did not trigger.")
            if (read("wWarpDestGroup"), read("wWarpDestRoom"), read("wWarpTransition")) != (0, 0, 0x53):
                raise RuntimeError("The Path exit selected a different native warp.")
            print(f"Path exit approach: {tick} ticks, SHA-256={sha256(approach).hexdigest()}")
            memory[1, LINK + 4] = 0x0a
            memory[1, LINK + 5:LINK + 7] = [0, 0]
            exiting = bytearray()
            for tick in range(1, 30):
                run("linkState0a", "updateCameraPosition")
                exiting.extend(position() + camera())
                if read("wWarpTransition2"):
                    break
            else:
                raise RuntimeError("The Path exit did not hand off.")
            print(f"Path walk-off: {tick} ticks, SHA-256={sha256(exiting).hexdigest()}")
            run("applyWarpDest", *LOAD_ROOM, "setEnteredWarpPosition")
            if (read("wActiveGroup"), read("wActiveRoom"), read("wWarpTransition")) != (0, 0x48, 0x81):
                raise RuntimeError("The native Path exit did not return to Lynna City.")
            write("wWarpTransition2", 0)
            write("wLinkForceState", 0)
            write("wScreenTransitionState", 2)
            write("wScrollMode", 1)
            memory[1, LINK + 4] = 0x0a
            memory[1, LINK + 5:LINK + 7] = [0, 0]
            run("linkState0a", "resetCamera")
            print("Lynna return", position().hex(), memory[1, LINK + 8], camera().hex())
            if read("wEnteredWarpPosition") != 0x21:
                raise RuntimeError("The native exit did not suppress the doorway on arrival.")
            run("func_60e9")
            if not read("wScrollMode"):
                raise RuntimeError("The native doorway retriggered too early.")
            return

        # Independent native motion and camera trace from the original entrance.
        route = bytearray()
        for buttons, duration in ((0x40, 54), (0x20, 32), (0x10, 23), (0x40, 42)):
            for _ in range(duration):
                walking(buttons)
                run("updateCameraPosition")
                route.extend(position() + camera())
            print(f"Walk {buttons:02x} for {duration}: Link={position().hex()}, camera={camera().hex()}")
        print(f"Native large-room walk: {len(route) // 6} ticks SHA-256={sha256(route).hexdigest()}")

        # Change the subject's target abruptly, to catch one-pixel easing and
        # edge clipping rather than just a matching steady-state formula.
        write("hCameraX", 0)
        write("hCameraY", 0)
        timing = bytearray()
        for x, y, duration in ((235, 169, 90), (6, 6, 82), (124, 101, 48)):
            memory[1, LINK + 11] = y
            memory[1, LINK + 13] = x
            for _ in range(duration):
                run("updateCameraPosition")
                timing.extend(camera())
        print(f"Native camera easing: {len(timing) // 2} ticks SHA-256={sha256(timing).hexdigest()}")
    finally:
        emulator.stop(save=False)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ages", type=Path)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--connected", action="store_true", help="trace the complete route from the town stairs and back")
    mode.add_argument("--door-grid", action="store_true", help="verify the native door aperture and suppression")
    mode.add_argument("--scroll", action="store_true", help="trace the large-room north/south scrolls")
    mode.add_argument("--road", action="store_true", help="trace the complete northern Maku Road round trip")
    mode.add_argument("--road-exit", action="store_true", help="trace Maku Road stairs and the northern door loop")
    mode.add_argument("--past-doorway", action="store_true", help="trace the original Lynna Village doorway round trip")
    mode.add_argument("--past-interior", action="store_true", help="trace the first two past Maku Road scrolls")
    mode.add_argument("--past-east", action="store_true", help="trace the original connected east scroll")
    mode.add_argument("--past-gel-sword", action="store_true", help="trace the connected native Gel sword route")
    mode.add_argument("--past-gel-clear", action="store_true", help="trace all enemy shutters and the original north scroll")
    mode.add_argument("--past-gel-loot", action="store_true", help="trace parts in the connected Gel room with normal drop eligibility")
    mode.add_argument("--past-chest-return", type=Path, metavar="PRESSURE_PACK", help="generate the native chest return trace beside its pressure proof")
    parser.add_argument("--key-door", action="store_true", help="also verify west small-key door after the return route")
    parser.add_argument("--west-stairs", action="store_true", help="also trace the staircase puzzle reached from the key door")
    parser.add_argument("--connected-reward", action="store_true", help="also trace the side-room pickup and return")
    parser.add_argument("--north-switch", action="store_true", help="also trace the north chamber entrance after the reward return")
    parser.add_argument("--stalfos", action="store_true", help="also trace ordinary Stalfos movement and sprite frames")
    parser.add_argument("--stalfos-sword", action="store_true", help="also trace connected Stalfos sword combat and the east exit")
    parser.add_argument("--heart-piece", action="store_true", help="trace the connected fixed treasure pickup after the Stalfos")
    parser.add_argument("--past-tree", action="store_true", help="trace the connected stair warp to the past Tree and back")
    parser.add_argument("--saved-sprout", action="store_true", help="trace A-button approach to the already rescued Sprout")
    parser.add_argument("--south-gate", action="store_true", help="trace the native post-battle gate interaction at the past Tree")
    parser.add_argument("--masked-moblin", action="store_true", help="trace the ordinary converted Masked Moblin actors")
    args = parser.parse_args()
    if args.masked_moblin:
        args.past_tree = True
    if args.south_gate:
        args.past_tree = True
    if args.saved_sprout:
        args.past_tree = True
    if args.past_gel_loot:
        args.past_gel_clear = True
    if args.past_tree:
        args.stalfos_sword = True
    if args.heart_piece:
        args.stalfos_sword = True
    if args.stalfos_sword:
        args.stalfos = True
    if args.stalfos:
        args.north_switch = True
    if args.north_switch:
        args.connected_reward = True
    if args.connected_reward:
        args.west_stairs = True
    if args.west_stairs:
        args.key_door = True
    if args.key_door and args.past_chest_return is None:
        parser.error("--key-door needs --past-chest-return")
    if version("pyboy") != "2.9.0":
        raise RuntimeError("Install the pinned PyBoy 2.9.0 dependency.")
    source = args.ages.read_bytes()
    if len(source) != 0x100000 or md5(source, usedforsecurity=False).hexdigest() != PINS["ages"]:
        raise ValueError("Ages ROM does not match the pinned build.")
    symbols = args.ages.with_suffix(".sym").read_text(encoding="utf-8")
    with tempfile.TemporaryDirectory() as work:
        rom = Path(work) / "ages.gbc"
        rom.write_bytes(source)
        trace(rom, symbols, args.connected, args.door_grid, args.scroll, args.road, args.road_exit, args.past_doorway, args.past_interior, args.past_east, args.past_gel_sword, args.past_gel_clear, args.past_chest_return, args.key_door, args.west_stairs, args.connected_reward, args.north_switch, args.stalfos, args.stalfos_sword, args.heart_piece, args.past_tree, args.saved_sprout, args.south_gate, args.masked_moblin, args.past_gel_loot)


if __name__ == "__main__":
    main()
