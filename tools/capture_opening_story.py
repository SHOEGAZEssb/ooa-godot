"""Generate opening-story scene assets from the pinned original ROMs."""
import argparse
from functools import partial
from pathlib import Path
import struct

from capture_treasure_presentation import capture_textbox, mark_player_placed
from capture_room_load_patch import overworld_load, native_room_background, native_room_palette_indices, read_collision, pack_difference, isolated_actor_sprite
from native_lookup import NativeLookup, PINS


def store(output, name, data):
    path = output / name
    temp = path.with_suffix(path.suffix + ".tmp")
    temp.write_bytes(data)
    temp.replace(path)


def update_cast(native):
    """Run the room's interaction update and complete any queued graphics load."""
    native.run("updateInteractions")
    native.run("refreshLoadedTreeGfx")


def capture_dialogue(native, text, player_y, speed=2, *, timed_input=False, scene_audio=()):
    native.run("getChestData")
    native.run("loadPaletteHeader", argument=0x0f)
    native.write("wTextSpeed", speed)
    native.write("wTextboxPosition", 0)
    native.write("wTextboxFlags", 0)
    native.memory[1, 0xd00b] = player_y
    # A cold fixture has no file name. The original name insertion expects a
    # populated, terminated save field, even when building a plain fallback.
    name = native.labels["wLinkName"][1]
    native.memory[name:name + 6] = list(b"Link\x00\x00")
    native.emulator.register_file.B = text >> 8
    native.emulator.register_file.C = text & 255
    native.run("showText")
    if not native.read("wTextIsActive"):
        raise ValueError(f"Native dialogue {text:04x} failed to open.")
    return capture_textbox(native, text, timed_input=timed_input, scene_audio=scene_audio)


def store_dialogue(game, rom, assets, key, text, player_y, *, follows_player=False, timed_input=False, scene_audio=()):
    """Keep the original publication clock for each saved message speed."""
    for speed in range(5):
        suffix = "" if speed == 2 else f"-speed-{speed}"
        with NativeLookup(game, rom, PINS[game]) as speech:
            data = capture_dialogue(speech, text, player_y, speed, timed_input=timed_input, scene_audio=scene_audio)
            if follows_player:
                data = mark_player_placed(data)
            store(assets, key + suffix + ".ordg", data)


# These ordinary conversations use the original timed A/B while text prints.
_store_opening_dialogue = partial(store_dialogue, timed_input=True)


def capture_edges(native, rom, assets):
    # interaction6b_subid00 and its native approach predicate, then
    # the scripted movement entry. Compile exact operands, not a room replay.
    body = native.rom[0x28e3b:0x28e7c]
    bounds = native.rom[0x29265:0x2927c]
    if (body[:20] != bytes.fromhex("cd6552c83e01ea02ccea8acc1e463e1e12010001") or
            body[47:49] != bytes.fromhex("cbf6") or body[-5:] != bytes.fromhex("080040ffff") or
            bounds != bytes.fromhex("fa00cdfe012008210bd07efe073802afc9fa81c4e640c9")):
        raise ValueError("Unexpected native edge cue code.")
    text, wait, movement = int.from_bytes(body[18:20], "little"), body[15], body[-5]
    flag = 1 << ((body[48] - 0xc6) // 8)
    room = struct.pack("<BBBBBHBB", 0, 0x7a, 0, bounds[12], flag, text, wait, movement)
    store(assets, "ages.orac", b"ORAC\x01\x01\x01" + room)
    _store_opening_dialogue("ages", rom, assets, f"ages-text-{text:04x}", text, bounds[12] - 1)
    print(f"ages: native Help! cue waits {wait} updates, walks up {movement}, sets {flag:02x}")



def capture_camp(native, rom, assets):
    # Seasons uses the original room's bit $40 to switch off the camp overlay.
    room, variant, flag = 0x98, 0, 0x40
    with NativeLookup(native.name, rom, PINS[native.name]) as present:
        overworld_load(present, 0, room, variant, 0)
        background = native_room_background(present)
        indices = native_room_palette_indices(present)
        bank, at = present.labels["w2TilesetBgPalettes"]
        rgb = []
        for value in struct.unpack("<32H", bytes(present.memory[bank, at:at + 64])):
            rgb.append(bytes(((value & 31) << 3, (value >> 5 & 31) << 3, (value >> 10 & 31) << 3)))
        assert b"".join(rgb[index] for index in indices) == background, "Indexed camp source does not match the PPU."
        collision = read_collision(present)
        capture_cast(present, rom, assets, room, flag)
    overworld_load(native, 0, room, variant, flag)
    baseline = native_room_background(native)
    baseline_indices = native_room_palette_indices(native)
    after = read_collision(native)
    assert collision != after and background != baseline, "The original room flag did not switch out the camp."
    pack = pack_difference(2, room, variant, flag, background, baseline, collision, after, indices, baseline_indices)
    store(assets, f"seasons-room-vram-00{room:02x}-{variant}.orvp", pack)
    print("seasons: native camp artwork and collision edits before room completion")


def camp_dialogue_sources(rom):
    # The original six talk scripts load a text ID and OR a bit into the
    # room-visit scratch byte. Din's actor swaps scripts on the exact mask.
    scripts = (0x2e0c7, 0x2e0d4, 0x2e0e8, 0x2e0f5, 0x2e102, 0x2e11b, 0x2e12d, 0x2e142)
    responses = []
    for left, right in zip(scripts, scripts[1:]):
        script = rom[left:right]
        lines = [0xc00 + script[j + 3] for j in range(len(script) - 3)
                 if script[j:j + 3] == b"\xe1\xe2\x5a"]
        bits = [script[j + 3] for j in range(len(script) - 3)
                if script[j:j + 3] == b"\x92\xd3\xcf"]
        if len(bits) != 1 or len(lines) not in (1, 2):
            raise ValueError("Unexpected native camp dialogue effects.")
        responses.append((lines[0], bits[0], lines[1] if len(lines) == 2 else 0))
    predicate = rom[0x2363e:0x2364f]
    if (predicate[:4] != bytes.fromhex("fa d3 cf fe") or
            predicate[5:] != bytes.fromhex("c2 b5 75 cd a0 23 21 2d 61 cd fe 24") or
            predicate[4] != sum(cue for _, cue, _ in responses[:-1])):
        raise ValueError("Unexpected Din conversation predicate.")
    return responses[:-2] + [(0, 0, 0), responses[-2]], (predicate[4], responses[-1][1], responses[-1][0])


def capture_cast(native, rom, assets, room, hidden_flag):
    # objectData7e4e creates the seven actors. Only subtype 5 is silent;
    # named text for Impa and Din comes from the shared named-dialogue importer.
    objects = native.rom[0x47e4e:0x47e6c]
    if objects[0] != 0xf2 or objects[-1] != 0xff or any(
            objects[1 + i * 4:3 + i * 4] != bytes((0x4e, i)) for i in range(7)):
        raise ValueError("Unexpected native camp object group.")
    for routine in ("loadCommonGraphics", "initializeRoomBoundaryAndLoadAnimations", "initializeRoom"):
        native.run(routine)
    native.write("wDisabledObjects", 0)
    update_cast(native)
    memory = native.memory
    sprites = [p for p in range(0xd240, 0xdf41, 0x100)
               if memory[1, p] and memory[1, p + 1] == 0x4e]
    if len(sprites) != 7:
        raise ValueError("The native spawner did not admit its full cast.")

    responses, after_all = camp_dialogue_sources(native.rom)
    # The troupe's conversation mask survives the westward detour to the
    # wagon and back, just like the meadow visit cues in Ages.
    records = bytearray((0, room, hidden_flag, 0, len(sprites), 1))
    tracks = []
    for i, slot in enumerate(sprites):
        actor, y, x = objects[2 + i * 4:5 + i * 4]
        ry, rx = memory[1, slot + 0x26:slot + 0x28]
        assert memory[1, slot + 2] == actor and (memory[1, slot + 11], memory[1, slot + 13]) == (y, x)
        text, cue, repeat = responses[i]
        required, completion, alternative = after_all if i == 6 else (0, 0, 0)
        records.extend(struct.pack("<BBBBHBHHHbbBBHB", y, x, ry, rx, text, cue, repeat,
                                   0, 0, 0, 0, required, completion, alternative, 0))
        tracks.append((slot, y, x, ry, rx, text, {}, [], bytearray()))
    loops = {}
    for tick in range(255):
        for i, (slot, y, x, ry, rx, text, states, poses, frames) in enumerate(tracks):
            if i in loops:
                continue
            marker = bytes(memory[1, slot + 0x1c:slot + 0x21])
            if marker in states:
                loops[i] = states[marker]
                continue
            states[marker] = tick
            picture = isolated_actor_sprite(native, slot, x, y)
            if picture not in poses:
                poses.append(picture)
            frames.append(poses.index(picture))
        if len(loops) == len(tracks):
            break
        update_cast(native)
    if len(loops) != len(tracks):
        raise ValueError("The original camp idle animations did not repeat.")
    for i, (_, y, x, ry, rx, text, _, poses, frames) in enumerate(tracks):
        key = f"seasons-npc-00{room:02x}-{text:04x}-{y:02x}{x:02x}"
        # ROM checkAButton uses absolute half-open radii. The actor with no
        # A-button list entry has no accepted points.
        grid = bytes(int(text != 0 and abs(dx) < rx and abs(dy) < ry)
                     for _ in range(4) for dy in range(-9, 10) for dx in range(-9, 10))
        payload = b"ORNA\x01" + bytes((x, y, ry, rx, loops[i], len(frames), len(poses))) + frames + b"".join(poses) + grid
        store(assets, key + ".orna", payload)
        if 0xc00 <= text <= 0xc03:
            _store_opening_dialogue("seasons", rom, assets, key, text, y + 12, follows_player=True)
    _store_opening_dialogue("seasons", rom, assets, "seasons-text-0c05", 0x0c05, 104, follows_player=True)
    line = after_all[2]
    _store_opening_dialogue("seasons", rom, assets, f"seasons-text-{line:04x}", line, 42, follows_player=True)
    with NativeLookup("seasons", rom, PINS["seasons"]) as aftermath:
        records.extend(capture_post_intro_impa(aftermath, rom, assets))
    store(assets, "seasons.orns", b"ORNS\x08\x02\x02" + records)
    print("seasons: original camp cast and Impa's post-intro dialogue placement")



def capture_post_intro_impa(native, rom, assets):
    room, required_flag = 0xb6, 0x40
    overworld_load(native, 0, room, 3, required_flag)
    for routine in ("loadCommonGraphics", "initializeRoomBoundaryAndLoadAnimations", "initializeRoom"):
        native.run(routine)
    native.write("wDisabledObjects", 0)
    for _ in range(3):
        update_cast(native)
    memory = native.memory
    slot, = (p for p in range(0xd240, 0xdf41, 0x100)
             if memory[1, p] and bytes(memory[1, p + 1:p + 3]) == b"\x9d\x01")
    y, x = memory[1, slot + 11], memory[1, slot + 13]
    ry, rx = memory[1, slot + 0x26:slot + 0x28]
    if (x, y) != (24, 40) or not (ry and rx):
        raise ValueError(f"Original landed Impa has unexpected geometry {(x, y, rx, ry)}.")
    text = 0x2503
    key = f"seasons-npc-00{room:02x}-{text:04x}-{y:02x}{x:02x}"
    _store_opening_dialogue("seasons", rom, assets, key, text, y + 12, follows_player=True)
    image = isolated_actor_sprite(native, slot, x, y)
    grid = bytes(int(abs(dx) < rx and abs(dy) < ry)
                 for _ in range(4) for dy in range(-9, 10) for dx in range(-9, 10))
    store(assets, key + ".orna", b"ORNA\x01" + bytes((x, y, ry, rx, 0, 1, 1, 0)) + image + grid)
    return bytes((0, room, 0, required_flag, 1, 0)) + struct.pack(
        "<BBBBHBHHHbbBBHB", y, x, ry, rx, text, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0)

def capture_follower_walk(native, slot, x, y, assets, group, room):
    # The native Impa routine calls interactionAnimate twice; Rosa calls it once.
    # Their vertical branches retain the comparison byte from the actor update.
    rate, vertical = (2, 0xc0) if native.name == "ages" else (1, 0x20)
    payload = bytearray(b"ORFA\x02") + bytes((rate, vertical))
    turn = bytearray()
    animations = bytearray()
    memory = native.memory
    for direction in range(4):
        native.run("interactionSetAnimation", object_page=slot >> 8, argument=direction)
        turn.append(native.emulator.register_file.C)
        poses, previous, frames = [], {}, bytearray()
        for tick in range(255):
            marker = bytes(memory[1, slot + 0x1d:slot + 0x24])
            if marker in previous:
                loop = previous[marker]
                break
            previous[marker] = tick
            picture = isolated_actor_sprite(native, slot, x, y)
            if picture not in poses:
                poses.append(picture)
            frames.append(poses.index(picture))
            native.run("interactionAnimate", object_page=slot >> 8)
        else:
            raise ValueError("The follower animation did not loop.")
        animations.extend(bytes((loop, len(frames), len(poses))) + frames + b"".join(poses))
    store(assets, f"{native.name}-follower-{group:02x}{room:02x}-{y:02x}{x:02x}.orfa", payload + turn + animations)


def capture_arrival(native, assets):
    # Ages specialObject $08/01, the original walking program and Impa script.
    walker = native.rom[0x1b1d3:0x1b1e6]
    north_step = native.rom[0x1b228:0x1b241]
    script = native.rom[0x311bb:0x311cd]
    if (walker[:8] != bytes.fromhex("cd93741e063e7812") or
            north_step[:11] != bytes.fromhex("cdd623c0362ecdef232e09") or
            script != bytes.fromhex("d5d0cf01d7d29f010203f68b14ee20b14000")):
        raise ValueError("Unexpected native approach-to-Impa sequence.")
    room = 0x6a
    # The control handoff is 44 updates after the native room loader
    # starts; measure the remaining wait from first normal-room update.
    arrival = struct.pack("<BBBBBBHHB", 0, room, script[16], 87, 0x48, 0x76 - north_step[5],
                          script[5], int.from_bytes(script[7:9], "big"), 30)
    # SPEED_080 is $0080 fixed point, 0.5 px/update along the source south move.
    assert script[13] == 0xee and script[14] == 32

    base_actor = native.rom[0x49c41:0x49c46]
    actors = native.rom[0x4b7e6:0x4b7fa]
    if base_actor[:3] != bytes.fromhex("f23100") or actors[:2] != bytes.fromhex("f900") or actors[-1] != 255:
        raise ValueError("Unexpected introduction cast.")
    overworld_load(native, 0, room, 0, 0)
    native.write("wcc05", 1)  # standard room entry requests object parsing
    for routine in ("loadCommonGraphics", "initializeRoomBoundaryAndLoadAnimations", "initializeRoom"):
        native.run(routine)
    native.write("wDisabledObjects", 0)
    for _ in range(3):
        update_cast(native)
    memory = native.memory
    slots = [slot for slot in range(0xd240, 0xdf41, 0x100)
             if memory[1, slot] and memory[1, slot + 1] in (0x31, 0x32)]
    if len(slots) != 4:
        raise ValueError("The original scene did not spawn Impa and her three actors.")

    records = bytearray((0, room, script[16], len(slots), 0))
    def rom_bytes(label, count):
        bank, address = native.labels[label]
        offset = (bank - 1) * 0x4000 + address
        return native.rom[offset:offset + count]

    gate = rom_bytes("impaOctorokCode@substate0", 14)
    escape = rom_bytes("impaOctorokCode@countersAndAngles", 6)
    if gate[:5] != bytes.fromhex("fa d0 cf fe 01") or gate[9:12] != bytes.fromhex("2e 46 36"):
        raise ValueError("Unexpected native escape signal.")
    cue, delay = gate[4], gate[12]
    link_cue = rom_bytes("linkCutscene1@substate3", 19)
    run_cue = rom_bytes("impaOctorokCode@substate2", 12)
    if (link_cue[10:15] != bytes((0x21, 0xd0, 0xcf, 0x36, cue))
            or link_cue[15] != 0x3e or link_cue[17:19] != b"\xcd\x98"
            or run_cue[7] != 0x3e or run_cue[9:12] != b"\xcd\x98\x0c"):
        raise ValueError("Unexpected original arrival and movement sound cues.")
    sounds = [(0, link_cue[16]), *sorted((delay + windup, run_cue[8]) for windup in escape[::2])]
    for i, slot in enumerate(slots):
        y, x = memory[1, slot + 11], memory[1, slot + 13]
        expected = tuple(base_actor[-2:]) if i == 0 else tuple(actors[2 + 6 * (i - 1) + 3:2 + 6 * (i - 1) + 5])
        if (y, x) != expected:
            raise ValueError("Native entry placement differs from the original object stream.")
        ry, rx = memory[1, slot + 0x26:slot + 0x28]
        geometry = (x, y, max(1, ry), max(1, rx))
        records.extend(struct.pack("<BBBBHBHHHbb", y, x, geometry[2], geometry[3], 0, 0, 0, 0, 0, 0, 0))
        records.extend(bytes(5))  # No conditional text or scripted movement in this visit.
        key = f"ages-npc-00{room:02x}-0000-{y:02x}{x:02x}.orna"
        if i == 0:
            # The movement opcode consumes one setup update; the actor takes 31 half-pixel steps.
            arrival += struct.pack("<BBBBBhB", 1, x, y, 2, script[14] - 1, 0x80, cue)
            timeline = bytes((len(sounds),)) + b"".join(struct.pack("<HB", *sound) for sound in sounds)
            store(assets, "ages.orar", b"ORAR\x04\x01\x01" + arrival + timeline)
            art = isolated_actor_sprite(native, slot, x, y)
            store(assets, key, b"ORNA\x01" + bytes((*geometry, 0, 1, 1, 0)) + art + bytes(19 * 19 * 4))
            capture_follower_walk(native, slot, x, y, assets, 0, room)
        else:
            role = memory[1, slot + 3]
            windup, angle = escape[2 * role:2 * role + 2]
            dx, dy = {0: (0, -3), 24: (-3, 0)}[angle]
            # Boundary test allows 7 pixels beyond the screen before deletion on the next update.
            hide = delay + windup + ((x if dx else y) + 7) // 3 + 2
            poses = []
            initial = rom_bytes("interactionCode32@animations", 3)[role]
            idle_loop, idle = actor_animation(native, slot, geometry, poses, animation=initial)
            flee_loop, flee = actor_animation(native, slot, geometry, poses, animation=angle >> 3, rate=3)
            # At control handoff, the native idle loop has advanced 32 updates.
            # Include the ordinary room-art two-update initialization offset.
            track = struct.pack("<BBBHHbbBB", 34, cue, delay, delay + windup, hide, dx, dy, flee_loop, len(flee))
            store(assets, key, b"ORNA\x02" + bytes((*geometry, idle_loop, len(idle), len(poses))) +
                  idle + b"".join(poses) + bytes(19 * 19 * 4) + track + flee)
    print("ages: native first Impa entry program and its source actors")
    return bytes(records)


def actor_animation(native, slot, geometry, poses, animation=None, rate=1, animation_cues=None):
    x, y, *_ = geometry
    frames, previous = bytearray(), {}
    if animation is not None:
        native.run("interactionSetAnimation", object_page=slot >> 8, argument=animation)
    memory = native.memory
    for tick in range(255):
        mark = bytes(memory[1, slot + 0x1e:slot + 0x24])
        if mark in previous:
            loop = previous[mark]
            break
        previous[mark] = tick
        if animation_cues is not None:
            cue = memory[1, slot + 0x21]
            if cue not in (0, 1, 2):
                raise ValueError("Unexpected native floating note animation cue.")
            animation_cues.append(cue)
            memory[1, slot + 0x21] = 0
        frame = isolated_actor_sprite(native, slot, x, y)
        if frame not in poses:
            poses.append(frame)
        frames.append(poses.index(frame))
        for _ in range(rate):
            native.run("interactionAnimate", object_page=slot >> 8)
    else:
        raise ValueError("Native scene actor did not loop through its poses.")
    return loop, frames


def actor_artwork(native, slot, geometry, note_offsets=None):
    poses = []
    cues = bytearray() if note_offsets is not None else None
    loop, frames = actor_animation(native, slot, geometry, poses, animation_cues=cues)
    if note_offsets is not None and not any(cues):
        raise ValueError("The native music emitter did not publish any animation cues.")
    emitter = (note_offsets + cues) if note_offsets is not None else b""
    return (b"ORNA" + bytes((3 if emitter else 1, *geometry, loop, len(frames), len(poses))) +
            frames + b"".join(poses) + bytes(19 * 19 * 4) + emitter)


def capture_meadow_cast(native, rom, assets):
    # The source actor scripts OR their masks into cfde. The bear's
    # alternate path moves before the text; the cut itself is a later cue.
    cast = {
        0x4c: (0x3214, 0x01, "birdScript_listeningToNayruGameStart", 56),
        0x3c: (0x2510, 0x04, "boySubid00Script", 72),
        0x39: (0x5704, 0x08, "monkeySubid0Script", 92),
        0x4b: (0x5705, 0x02, "rabbitScript_listeningToNayruGameStart", 92),
        0x5d: (0x5702, 0x10, "bearSubid00Script_part1", 56),
        0x36: (0, 0, None, 0),  # Nayru and Ralph are visible, not solid A-button targets.
        0x37: (0, 0, None, 0),
    }
    room = 0x39
    overworld_load(native, 0, room, 0, 0)
    native.write("wcc05", 1)
    for routine in ("loadCommonGraphics", "initializeRoomBoundaryAndLoadAnimations", "initializeRoom"):
        native.run(routine)
    native.write("wDisabledObjects", 0)
    for _ in range(3):
        update_cast(native)
    memory = native.memory
    slots = {memory[1, p + 1]: p for p in range(0xd240, 0xdf41, 0x100) if memory[1, p] and memory[1, p + 1] in cast}
    if set(slots) != set(cast):
        raise ValueError("Unexpected cast in the original Ages meadow.")

    def asm(label, count):
        bank, address = native.labels[label]
        beginning = (bank - 1) * 0x4000 + address
        return native.rom[beginning:beginning + count]

    bear = asm("bearSubid00Script_part1@moveDown", 20)
    if bear != bytes.fromhex("ba8f01f589008b148c20f58f00f6b180b9985703"):
        raise ValueError("Unexpected movement or response in the native meadow.")
    required = asm("bearSubid00Script_part1@npcLoop", 9)[8]
    emitter = asm("nayruSubid00@createMusicNotes", 20)
    if (emitter[:9] != bytes.fromhex("622e617eb7c836003d") or emitter[9:17:2] != bytes.fromhex("0e280e06") or
            emitter[12] != 2 or emitter[17] != 0xc3 or
            int.from_bytes(emitter[18:20], "little") != native.labels["objectCreateFloatingMusicNote"][1]):
        raise ValueError("Unexpected native offsets for the singer's note cues.")
    note_offsets = bytes((emitter[10], emitter[14], emitter[16]))
    records = bytearray((0, room, 0x40, len(cast), 1))
    for kind, (text, cue, script, player_y) in cast.items():
        slot = slots[kind]
        if script is not None:
            code = asm(script, 16 if kind == 0x5d else 39)
            if bytes((0x92, 0xde, 0xcf, cue)) not in code:
                raise ValueError("Unexpected native conversation cue.")
        y, x = memory[1, slot + 11], memory[1, slot + 13]
        ry, rx = memory[1, slot + 0x26:slot + 0x28]
        records.extend(struct.pack("<BBBBHBHHHbbBBHB", y, x, ry, rx, text, cue, 0, 0, 0, 0, 0,
                                   required & ~cue if kind == 0x5d else 0, cue if kind == 0x5d else 0,
                                   int.from_bytes(bear[-2:], "big") if kind == 0x5d else 0, kind == 0x5d))
        key = f"ages-npc-00{room:02x}-{text:04x}-{y:02x}{x:02x}"
        geometry = (x, y, ry, rx)
        if kind == 0x36:
            # General cast initialization runs several updates to settle the
            # room. Rewind the singer to the first ordinary interaction update;
            # otherwise those setup ticks consume the first note.
            native.run("nayruState0@setSingingAnimation", object_page=slot >> 8)
            native.run("refreshLoadedTreeGfx")
            native.run("interactionAnimate", object_page=slot >> 8)
        store(assets, key + ".orna", actor_artwork(native, slot, geometry, note_offsets=note_offsets if kind == 0x36 else None))
        if text:
            _store_opening_dialogue("ages", rom, assets, key, text, player_y, follows_player=True)
        if kind == 0x5d:
            # A fresh-file native trace starts motion 25 updates after A.
            # applyspeed first consumes its setup update: 31 half-pixel steps,
            # then the text opens exactly 110 updates after the press.
            records.extend(struct.pack("<BBBhhB", 25, bear[9] - 1, 54, 0, -0x80, bear[15]))
            native.run("interactionSetAnimation", object_page=slot >> 8, argument=bear[2])
            store(assets, key + "-cue-walk.orna", actor_artwork(native, slot, geometry))
            for line, py in ((0x5703, 56), (0x5706, 56)):
                _store_opening_dialogue("ages", rom, assets, f"ages-text-{line:04x}", line, py, follows_player=line == 0x5703)
    print("ages: native meadow cast with five conversation cues and the bear's pre-text move")
    return bytes(records)


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("game", choices=tuple(PINS))
    p.add_argument("rom", type=Path)
    p.add_argument("assets", type=Path)
    args = p.parse_args()
    args.assets.mkdir(parents=True, exist_ok=True)
    with NativeLookup(args.game, args.rom, PINS[args.game]) as native:
        if args.game == "ages":
            capture_edges(native, args.rom, args.assets)
            with NativeLookup("ages", args.rom, PINS["ages"]) as arrival:
                arrival_records = capture_arrival(arrival, args.assets)
            with NativeLookup("ages", args.rom, PINS["ages"]) as meadow:
                meadow_records = capture_meadow_cast(meadow, args.rom, args.assets)
            store(args.assets, "ages.orns", b"ORNS\x07\x01\x02" + arrival_records + meadow_records)
        else:
            capture_camp(native, args.rom, args.assets)
