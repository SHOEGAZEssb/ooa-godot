"""Generate companion presets, native ride traces and mounted Dimitri artwork."""

import argparse
from io import BytesIO
from pathlib import Path
import struct

from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprites
from verify_dungeon_treasure import load_room
from verify_flipper_acquisition import place_link

SIZE = 40


def write(target, data):
    temporary = target.with_suffix(".tmp")
    temporary.write_bytes(data)
    temporary.replace(target)


def mounted_art(native, companion, link):
    snapshot = BytesIO()
    native.emulator.save_state(snapshot)
    sequences, frames = [], []
    memory = native.memory
    state_fields = [native.labels[f"w1Companion.{name}"][1] for name in
                    ("animCounter", "animPointer", "var31")]
    direction_addr = native.labels["w1Companion.direction"][1]
    for profile in range(8):
        snapshot.seek(0)
        native.emulator.load_state(snapshot)
        direction = profile & 3
        memory[1, direction_addr] = direction
        native.run("specialObjectSetAnimation", object_page=0xd1, argument=profile)
        state_index, textures = {}, {}
        order = []
        for _ in range(160):
            counter, pointer, frame = state_fields
            key = (memory[1, counter], bytes(memory[1, pointer:pointer+2]), memory[1, frame])
            if key in state_index:
                loop_start = state_index[key]
                sequences.append(bytes((len(order), loop_start, *order)))
                break
            state_index[key] = len(order)
            if key[2] not in textures:
                native.run("func_410d")
                native.run("loadLinkAndCompanionAnimationFrame")
                art = capture_sprites(native, (companion, link), size=SIZE, preserve_elevation=True)
                if art not in frames:
                    frames.append(art)
                textures[key[2]] = frames.index(art)
            order.append(textures[key[2]])
            native.run("specialObjectAnimate", object_page=0xd1)
        else:
            raise ValueError(f"{native.name}: unrecognized companion animation for profile {profile}")
    snapshot.seek(0)
    native.emulator.load_state(snapshot)
    return sequences, frames


def directions_art(native, slot, set_direction):
    snapshot = BytesIO()
    native.emulator.save_state(snapshot)
    images = []
    for direction in range(4):
        snapshot.seek(0)
        native.emulator.load_state(snapshot)
        set_direction(direction)
        native.run("loadLinkAndCompanionAnimationFrame")
        images.append(capture_sprites(native, (slot,), size=SIZE))
    snapshot.seek(0)
    native.emulator.load_state(snapshot)
    return images


def verify(game, rom, directory, art=True):
    ages = game == "ages"
    game_id = 1 if ages else 2
    interaction, subtype = (0x67, 3) if ages else (0x5f, 4)
    room, start_tile, facing = (0xaa, 0x41, 1) if ages else (0x6d, 0x27, 3)
    pads = [0] * 3 + [0x10 if ages else 0x20] * 20
    pads += [0] * (22 if ages else 26)
    pads += [0x40] * 38 if ages else [0x10] * 71 + [0x80] * 21
    pads += [2] + [0x80 if ages else 0x20] * (37 if ages else 38) + [0] * 3 + [2] + [0] * 44
    pads += [0x20 if ages else 0x10] * 14 + [0x10 if ages else 0x20] * 10 + [0] * 35
    air_start = 0xe4 if ages else 0xd8
    jump_poses = range(air_start, air_start + 12, 4)
    with NativeLookup(game, rom, PINS[game]) as native:
        bank, ptr = native.labels[f"interactionCode{interaction:02x}@presetCompanionData"]
        address = bank * 0x4000 + ptr - 0x4000
        presets = native.rom[address:address+24]
        kind, y, x, _ = presets[subtype*4:subtype*4+4]
        assert kind == 12
        load_room(native, game, room)
        # Revisit after the rescue, before this visiting Dimitri leaves the room.
        for label, value in (("wScreenTransitionState", 2), ("wDimitriState", 0xa3 if ages else 0xa4),
                             ("wEssencesObtained", 7), ("wCompanionTutorialTextShown", 0xff)):
            native.write(label, value)
        place_link(native, (start_tile & 15) * 16 + 8, (start_tile & 0xf0) + 8, direction=facing)
        link, companion, comp_state, direction, water = (native.labels[label][1] for label in
            ("w1Link", "w1Companion", "w1Companion.state", "w1Companion.direction", "w1Companion.var38"))
        memory = native.memory
        rows = bytearray()
        previous = 0
        seen = set()
        air_sequences = {1: [], 3: []}
        air_art = {}
        link_direction = native.labels["w1Link.direction"][1]
        link_frame = native.labels["w1Link.var32"][1]
        for frame, pad in enumerate(pads, 1):
            native.write("wFrameCounter", frame & 255)
            native.write("wKeysPressed", pad)
            native.write("wKeysJustPressed", pad & ~previous)
            previous = pad
            for label in ("updateSpecialObjects", "updateItems", "updateParts", "updateInteractions"):
                native.run(label)
            riding = native.read("wLinkObjectIndex") == 0xd1
            if riding:
                native.run("func_410d")
            for label in ("loadLinkAndCompanionAnimationFrame", "updateItemsPost", "updateChangedTileQueue"):
                native.run(label)
            native.write("hVBlankFunctionQueueTail", 0)
            assert not native.read("wTextIsActive"), (game, frame, "unexpected story text")
            assert frame != 1 or (memory[1, companion + 11], memory[1, companion + 13]) == (y, x)
            state = memory[1, comp_state]
            phase = 2 if riding else (1 if state == 3 else 3 if memory[1, comp_state+1] == 1 else 4) if state in (3, 6) else 0
            active = companion if riding else link
            swimming = bool(memory[1, water])
            seen.add((phase, swimming))
            rows.extend(bytes((pad, phase, swimming, memory[1, direction])) +
                        bytes(memory[1, active+10:active+16]) + bytes(memory[1, companion+10:companion+14]))
            if art and (phase == 1 and frame < 47 or phase == 3):
                base = memory[1, link_frame] & 0xfc
                if base in jump_poses:
                    if base not in air_art:
                        air_art[base] = directions_art(native, link,
                            lambda direction: memory.__setitem__((1, link_direction), direction))
                    air_sequences[phase].append((base - air_start) // 4)
                else:
                    air_sequences[phase].append(0xff)
            if art and frame == 3:
                idle = directions_art(native, companion, lambda direction: native.run(
                    "specialObjectSetAnimation", object_page=0xd1, argument=0x1c + direction))
            if art and frame == 47:
                assert riding
                sequences, frames = mounted_art(native, companion, link)
        assert seen == {(0, False), (1, False), (2, False), (2, True), (3, False), (4, False)}
        write(directory / f"{game}-companion-presets.orcj", b"ORCJ\x01" + bytes((game_id, interaction)) + presets)
        write(directory / f"{game}-companion-ride.orcv", b"ORCV\x01" +
              struct.pack("<BHBBBH", game_id, room, start_tile, facing, subtype, len(pads)) + rows)
        if art:
            write(directory / f"{game}-dimitri.orcm", b"ORCM\x02" +
                  bytes((game_id, len(frames))) + b"".join(sequences) +
                  b"".join(bytes((len(sequence), *sequence)) for sequence in air_sequences.values()) +
                  b"".join(idle) + b"".join(image for base in jump_poses for image in air_art[base]) +
                  b"".join(frames))
        print(f"{game}: {len(pads)} native ride updates, original companion preset and dry/water motion" +
              (f", {len(frames)} unique mounted poses" if art else ""))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--skip-art", action="store_true")
    args = parser.parse_args()
    args.directory.mkdir(parents=True, exist_ok=True)
    verify(args.game, args.rom, args.directory, art=not args.skip_art)
