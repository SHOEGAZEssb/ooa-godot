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
    # objectData7e4e creates seven actors. The first four conversations
    # contain no name substitution. Impa and Din's conversation chains and
    # the nearby silent actor are presently composed with sprite-only data.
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
        text = 0xc00 + i if i < 4 else 0
        cue = 1 << i if i < 4 else 0
        records.extend(struct.pack("<BBBBHB", y, x, ry, rx, text, cue))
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
        if text != 0:
            with NativeLookup("seasons", rom, PINS["seasons"]) as speech:
                store(assets, key + ".ordg", capture_dialogue(speech, text, player_y=y + 12))
    store(assets, "seasons.orns", b"ORNS\x01\x02\x01" + records)
    print("seasons: seven native actors, four first conversations and their script cues")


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
        else:
            capture_camp(native, args.rom, args.assets)
