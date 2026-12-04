"""Measure ordinary surface dives, splash artwork and collision timing from both ROMs."""

import argparse
from io import BytesIO
from pathlib import Path
import struct

from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprites
from verify_dungeon_treasure import load_room
from verify_flippers import CASES


def setup(native, game):
    room, start = CASES[game]
    load_room(native, game, room)
    for field, value in (("enabled", 1), ("state", 1), ("direction", 1), ("yh", (start & 0xf0) + 8),
                         ("xh", (start & 15) * 16 + 8), ("collisionType", 0xc1), ("visible", 0x80),
                         ("collisionRadiusY", 6), ("collisionRadiusX", 6), ("health", 1)):
        native.memory[1, native.labels[f"w1Link.{field}"][1]] = value
    native.memory[native.labels["wObtainedTreasureFlags"][1] + 0x2e // 8] |= 1 << (0x2e & 7)
    native.run("animateLinkStanding")


def step(native, tick, keys, previous):
    pressed = keys & ~previous
    for name, value in (("wFrameCounter", (tick - 1) & 255), ("wKeysPressed", keys),
                        ("wKeysJustPressed", pressed), ("wGameKeysJustPressed", pressed)):
        native.write(name, value)
    for procedure in ("updateSpecialObjects", "updateInteractions", "loadLinkAndCompanionAnimationFrame"):
        native.run(procedure)
    return native.read("wLinkSwimmingState")


def verify(game, rom):
    cases = (
        (0xff, {8, 24, 44, 208}, True, [(24, True), (44, False), (208, True), (227, False)]),
        (0xff, {24}, False, [(24, True), (144, False)]),
        (0x3c, {24, 180}, False, [(24, True), (180, False)]),
        (0xff, set(range(18, 23)) | {28, 29, 30, 60}, False, [(28, True), (60, False)]),
    )
    records = bytearray()
    for ring, dive_keys, leave, want in cases:
        with NativeLookup(game, rom, PINS[game]) as native:
            setup(native, game)
            native.write("wActiveRing", ring)
            changes = []
            previous = 0
            was_under = False
            records.extend(struct.pack("<BH", ring, 250))
            for tick in range(1, 251):
                keys = (0x10 if tick <= 32 or leave and 185 <= tick <= 250 else 0) | (2 if tick in dive_keys else 0)
                state = step(native, tick, keys, previous)
                previous = keys
                under = bool(state & 0x80)
                if under != was_under:
                    changes.append((tick, under))
                was_under = under
                collision = bool(native.memory[1, native.labels["w1Link.collisionType"][1]] & 0x80)
                assert collision != under and not native.read("wLinkForceState"), (game, tick, state)
                if under:
                    assert native.memory[1, native.labels["w1Link.visible"][1]] == 0xc3
                records.extend(bytes((keys, state & 0x83, collision)) + bytes(native.memory[1, 0xd00a:0xd00e]))
            assert changes == want, (game, changes, want)
            print(f"{game} ${CASES[game][0]:04x}: ring=${ring:02x}, dive and surface updates {changes}")
    return b"ORDF\x01" + bytes((1 if game == "ages" else 2, len(cases))) + records


def capture(game, rom):
    with NativeLookup(game, rom, PINS[game]) as native:
        setup(native, game)
        previous = 0
        for tick in range(1, 55):
            keys = 0x10 if tick <= 32 else 0
            assert step(native, tick, keys, previous) & 0x80 == 0
            previous = keys
        snapshot = BytesIO()
        native.emulator.save_state(snapshot)
        frames = {bytes(24 * 24 * 4): 0}
        dive_sequences, resume_sequences, splash = [], [], []
        for facing in range(4):
            snapshot.seek(0)
            native.emulator.load_state(snapshot)
            native.memory[1, native.labels["w1Link.direction"][1]] = facing
            local = []
            for age in range(64):
                button = 2 if age == 0 else 0
                state = step(native, 55 + age, button, 2 if age == 1 else 0)
                assert state == 0x83
                pose = capture_sprites(native, (0xd000,), size=24)
                local.append(frames.setdefault(pose, len(frames)))
                if facing == 1:
                    actors = [at for at in range(0xd040, 0xe000, 0x100) if native.memory[1, at]
                              and native.memory[1, at + 1] == 3]
                    if actors:
                        assert len(actors) == 1
                        image = capture_sprites(native, tuple(actors), size=24)
                        splash.append(frames.setdefault(image, len(frames)))
            dive_sequences.append(bytes(local))
            resumptions = []
            for age in range(48):
                state = step(native, 119 + age, 2 if age == 0 else 0, 2 if age == 1 else 0)
                assert state == 3
                pose = capture_sprites(native, (0xd000,), size=24)
                resumptions.append(frames.setdefault(pose, len(frames)))
            resume_sequences.append(bytes(resumptions))
        assert 0 < len(splash) <= 64 and len(frames) < 256 and len(splash) not in (0, 64)
        print(f"{game}: {len(frames)} native poses across four directions and {len(splash)} splash updates")
        return (b"ORDA\x01" + bytes((1 if game == "ages" else 2, len(frames), len(splash))) +
                b"".join(dive_sequences + resume_sequences) + bytes(splash) + b"".join(frames))


def save(path, data):
    temporary = path.with_suffix(".tmp")
    temporary.write_bytes(data)
    temporary.replace(path)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    traces = verify(args.game, args.rom)
    if args.art_directory is not None:
        args.art_directory.mkdir(parents=True, exist_ok=True)
        save(args.art_directory / f"{args.game}-flipper-diving.ordf", traces)
        art = capture(args.game, args.rom)
        save(args.art_directory / f"{args.game}-flipper-diving.orda", art)
