"""Measure Ages' ordinary deep-water overworld descent, surfacing and underwater motion."""

import argparse
from pathlib import Path
import struct
from io import BytesIO

from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprites
from verify_dungeon_treasure import load_room
from verify_flipper_diving import step, save

WARP_FIELDS = ("wWarpDestGroup", "wWarpDestRoom", "wWarpDestPos", "wWarpTransition", "wWarpTransition2")
FADE_OFFSET = 0xc2ff  # wPaletteThread_fadeOffset, alias in the native thread state buffer.


def place(native, room, tile, suit=True):
    load_room(native, "ages", room)
    for item in (0x2e, 0x4a) if suit else (0x2e,):
        native.memory[native.labels["wObtainedTreasureFlags"][1] + item // 8] |= 1 << (item & 7)
    for field, value in (("enabled", 1), ("state", 1), ("direction", 2),
                         ("yh", (tile & 0xf0) + 8), ("xh", (tile & 15) * 16 + 8), ("collisionType", 0xc1),
                         ("visible", 0x80), ("collisionRadiusY", 6), ("collisionRadiusX", 6), ("health", 1)):
        native.memory[1, native.labels[f"w1Link.{field}"][1]] = value
    native.run("animateLinkStanding")


def fade(native, expected, direction):
    samples = []
    for _ in range(70):
        native.run("paletteFadeHandler", ram_bank=2)
        samples.append(native.memory[FADE_OFFSET])
        if native.read("wPaletteThread_mode") == 0:
            break
    assert len(samples) == expected
    assert samples == ([*range(1, 32), 0] if direction == "out" else [*range(31, -1, -1), 0])
    return len(samples)


def verify(rom):
    records = bytearray(b"ORPD\x01" + bytes((4,)))
    cases = ((0x0096, 0x34, 0x54, True), (0x0095, 0x68, 0x68, False),
             (0x01a4, 0x43, 0x43, False), (0x00b3, 0x46, 0x46, False))
    for room, spawn, tile, route in cases:
        with NativeLookup("ages", rom, PINS["ages"]) as native:
            place(native, room, spawn)
            previous = 0
            surface = []
            for tick in range(1, 55):
                keys = (0x80 if route and tick <= 35 else 0) | (2 if tick == (42 if route else 20) else 0)
                state = step(native, tick, keys, previous)
                previous = keys
                surface.append(bytes((keys, state)) + bytes(native.memory[1, 0xd00a:0xd00e]))
                if native.read("wWarpTransition2"):
                    break
            destination = room + 0x200
            warp = tuple(native.read(name) for name in WARP_FIELDS)
            assert warp == (0x80 | (destination >> 8), room & 255, tile, 0, 3), (room, tick, warp)
            native.run("applyWarpTransition2")
            out = fade(native, 32, "out")
            native.run("cutscene03")
            assert (native.read("wActiveGroup") << 8 | native.read("wActiveRoom")) == destination
            landed = bytes(native.memory[1, 0xd00a:0xd00e])
            inward = fade(native, 33, "in")
            native.write("wKeysPressed", 0)
            native.run("updateSpecialObjects")
            facing = native.memory[1, native.labels["w1Link.direction"][1]]
            under = []
            previous = 0
            for update in range(1, 45):
                # Study Mermaid inertia in the open floor of the on-foot fixture.
                keys = (0x10 if route and 3 <= update <= 10 else 0) | (2 if update == 30 else 0)
                state = step(native, update, keys, previous)
                previous = keys
                under.append(bytes((keys, state)) + bytes(native.memory[1, 0xd00a:0xd00e]))
                if native.read("wWarpTransition2"):
                    break
            up = tuple(native.read(name) for name in WARP_FIELDS)
            assert up[0] == 0x80 | (room >> 8) and up[1] == (room & 255) and up[3:] == (0, 3), (room, up)
            native.run("applyWarpTransition2")
            assert fade(native, 32, "out") == out
            native.run("cutscene03")
            assert (native.read("wActiveGroup") << 8 | native.read("wActiveRoom")) == room
            returned = bytes(native.memory[1, 0xd00a:0xd00e])
            assert fade(native, 33, "in") == inward
            records.extend(struct.pack("<HBBBB", room, spawn, tile, len(surface), facing))
            records.extend(b"".join(surface) + bytes((out, inward)) + landed +
                           bytes((len(under),)) + b"".join(under) + bytes((up[2],)) + returned)
            print(f"Ages ${room:04x}:${tile:02x} <-> ${destination:04x} (surface tile ${up[2]:02x}); fade {out}+{inward}")
    return records


def verify_surface_masks(rom):
    rooms = (0x0295, 0x02ac, 0x02da, 0x02a2, 0x03a2)
    result = bytearray(b"ORPB\x01" + bytes((len(rooms),)))
    for room in rooms:
        with NativeLookup("ages", rom, PINS["ages"]) as native:
            load_room(native, "ages", room)
            result += struct.pack("<H", room)
            for clean in (False, True):
                native.run("setGlobalFlag" if clean else "unsetGlobalFlag", argument=0x30)
                for y in range(8):
                    for x in range(10):
                        native.write("wActiveTilePos", y * 16 + x)
                        # RLA preserves the routine's carry in A, then save it for the harness.
                        native.run("checkLinkCanSurface", suffix=(0x3e, 0, 0x17, 0xea, 0x80, 0xc2))
                        result.append(native.memory[0xc280])
    print("Ages: 800 native surfacing mask probes, including clean-water alternatives")
    return result


def capture_mermaid(rom):
    with NativeLookup("ages", rom, PINS["ages"]) as native:
        place(native, 0x0296, 0x54)
        for tick in range(1, 4):
            step(native, tick, 0, 0)
        checkpoint = BytesIO()
        native.emulator.save_state(checkpoint)
        frames = {}
        sequences = []
        for facing, direction in enumerate((0x40, 0x10, 0x80, 0x20)):
            checkpoint.seek(0)
            native.emulator.load_state(checkpoint)
            native.memory[1, native.labels["w1Link.direction"][1]] = facing
            step(native, 5, 0, 0)
            idle = capture_sprites(native, (0xd000,), size=24)
            sequences.append(frames.setdefault(idle, len(frames)))
            for age in range(24):
                previous = direction if age else 0
                step(native, age + 6, direction, previous)
                art = capture_sprites(native, (0xd000,), size=24)
                sequences.append(frames.setdefault(art, len(frames)))
        print(f"Ages: {len(frames)} original Mermaid movement poses")
        return b"ORMA\x01" + bytes((len(frames),)) + bytes(sequences) + b"".join(frames)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    traces = verify(args.rom)
    if args.art_directory is not None:
        save(args.art_directory / "ages-water-depth.orpd", traces)
        save(args.art_directory / "ages-water-depth.orpb", verify_surface_masks(args.rom))
        save(args.art_directory / "ages-mermaid.orma", capture_mermaid(args.rom))
