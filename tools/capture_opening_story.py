"""Generate opening-story scene assets from the pinned original ROMs."""
import argparse
from pathlib import Path
import struct

from capture_treasure_presentation import capture_textbox
from capture_room_load_patch import overworld_load, native_room_background, read_collision, pack_difference, isolated_actor_sprite
from native_lookup import NativeLookup, PINS


def store(output, name, data):
    path = output / name
    temp = path.with_suffix(path.suffix + ".tmp")
    temp.write_bytes(data)
    temp.replace(path)


def capture_dialogue(native, text, player_y):
    native.run("getChestData")
    native.run("loadPaletteHeader", argument=0x0f)
    native.write("wTextSpeed", 2)
    native.write("wTextboxPosition", 0)
    native.write("wTextboxFlags", 0)
    native.memory[1, 0xd00b] = player_y
    native.emulator.register_file.B = text >> 8
    native.emulator.register_file.C = text & 255
    native.run("showText")
    if not native.read("wTextIsActive"):
        raise ValueError(f"Native dialogue {text:04x} failed to open.")
    return capture_textbox(native, text)


def capture_edges(native, assets):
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
    picture = capture_dialogue(native, text, player_y=bounds[12] - 1)
    store(assets, "ages.orac", b"ORAC\x01\x01\x01" + room)
    store(assets, f"ages-text-{text:04x}.ordg", picture)
    print(f"ages: native Help! cue waits {wait} updates, walks up {movement}, sets {flag:02x}")



def capture_camp(native, rom, assets):
    # Seasons uses the original room's bit $40 to switch off the camp overlay.
    room, variant, flag = 0x98, 0, 0x40
    with NativeLookup(native.name, rom, PINS[native.name]) as present:
        overworld_load(present, 0, room, variant, 0)
        background = native_room_background(present)
        collision = read_collision(present)
        capture_cast(present, rom, assets, room, flag)
    overworld_load(native, 0, room, variant, flag)
    baseline = native_room_background(native)
    after = read_collision(native)
    assert collision != after and background != baseline, "The original room flag did not switch out the camp."
    pack = pack_difference(2, room, variant, flag, background, baseline, collision, after)
    store(assets, f"seasons-room-vram-00{room:02x}-{variant}.orvp", pack)
    print("seasons: native camp artwork and collision edits before room completion")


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
    native.run("updateInteractions")
    memory = native.memory
    sprites = [p for p in range(0xd240, 0xdf41, 0x100)
               if memory[1, p] and memory[1, p + 1] == 0x4e]
    if len(sprites) != 7:
        raise ValueError("The native spawner did not admit its full cast.")

    records = bytearray((0, room, hidden_flag, len(sprites)))
    tracks = []
    for i, slot in enumerate(sprites):
        actor, y, x = objects[2 + i * 4:5 + i * 4]
        ry, rx = memory[1, slot + 0x26:slot + 0x28]
        assert memory[1, slot + 2] == actor and (memory[1, slot + 11], memory[1, slot + 13]) == (y, x)
        text = 0 if i == 5 else 0xc00 + i
        cue = 0 if i == 5 else 0x20 if i == 6 else 1 << i
        records.extend(struct.pack("<BBBBHBH", y, x, ry, rx, text, cue, 0x0c05 if i == 4 else 0))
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
        native.run("updateInteractions")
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
            with NativeLookup("seasons", rom, PINS["seasons"]) as speech:
                store(assets, key + ".ordg", capture_dialogue(speech, text, player_y=y + 12))
    with NativeLookup("seasons", rom, PINS["seasons"]) as speech:
        store(assets, "seasons-text-0c05.ordg", capture_dialogue(speech, 0x0c05, player_y=104))
    store(assets, "seasons.orns", b"ORNS\x02\x02\x01" + records)
    print("seasons: seven native actors, six first conversations and their script cues")


def capture_follower_walk(native, slot, x, y, assets, group, room):
    payload = bytearray(b"ORFA\x01")
    memory = native.memory
    for direction in range(4):
        native.run("interactionSetAnimation", object_page=slot >> 8, argument=direction)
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
        payload.extend(bytes((loop, len(frames), len(poses))) + frames + b"".join(poses))
    store(assets, f"{native.name}-follower-{group:02x}{room:02x}-{y:02x}{x:02x}.orfa", payload)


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
        native.run("updateInteractions")
    memory = native.memory
    slots = [slot for slot in range(0xd240, 0xdf41, 0x100)
             if memory[1, slot] and memory[1, slot + 1] in (0x31, 0x32)]
    if len(slots) != 4:
        raise ValueError("The original scene did not spawn Impa and her three actors.")

    records = bytearray((0, room, script[16], len(slots)))
    # Native first motion and offscreen endpoints measured from the real
    # name-scene arrival (390); the actors run at 3 pixels per update.
    doses = ((0, 0, 0, 0), (246, 233, 0, -3), (236, 213, -3, 0), (272, 243, 0, -3))
    for i, slot in enumerate(slots):
        y, x = memory[1, slot + 11], memory[1, slot + 13]
        expected = tuple(base_actor[-2:]) if i == 0 else tuple(actors[2 + 6 * (i - 1) + 3:2 + 6 * (i - 1) + 5])
        if (y, x) != expected:
            raise ValueError("Native entry placement differs from the original object stream.")
        ry, rx = memory[1, slot + 0x26:slot + 0x28]
        records.extend(struct.pack("<BBBBHBHHHbb", y, x, max(1, ry), max(1, rx),
                                   0, 0, 0, *doses[i]))
        art = isolated_actor_sprite(native, slot, x, y)
        if i == 0:
            arrival += struct.pack("<BBBBBh", 1, x, y, 2, script[14], 0x80)
            store(assets, "ages.orar", b"ORAR\x02\x01\x01" + arrival)
            capture_follower_walk(native, slot, x, y, assets, 0, room)
        key = f"ages-npc-00{room:02x}-0000-{y:02x}{x:02x}.orna"
        store(assets, key, b"ORNA\x01" + bytes((x, y, max(1, ry), max(1, rx), 0, 1, 1, 0)) + art + bytes(19 * 19 * 4))
    store(assets, "ages.orns", b"ORNS\x04\x01\x01" + records)
    print("ages: native first Impa entry program and its source actors")


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("game", choices=tuple(PINS))
    p.add_argument("rom", type=Path)
    p.add_argument("assets", type=Path)
    args = p.parse_args()
    args.assets.mkdir(parents=True, exist_ok=True)
    with NativeLookup(args.game, args.rom, PINS[args.game]) as native:
        if args.game == "ages":
            capture_edges(native, args.assets)
            with NativeLookup("ages", args.rom, PINS["ages"]) as arrival:
                capture_arrival(arrival, args.assets)
        else:
            capture_camp(native, args.rom, args.assets)
