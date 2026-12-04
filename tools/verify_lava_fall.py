"""Verify ordinary lava sinking and local recovery in two native Oracle rooms."""

import argparse
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprites
from verify_dungeon_treasure import load_room

CASES = {"ages": (0x046A, 0x64), "seasons": (0x0106, 0x43)}


def verify(game, rom, art_directory):
    room, start = CASES[game]
    x, y = (start & 15) * 16 + 8, (start & 240) + 8
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        read, write, memory = native.read, native.write, native.memory
        for offset, value in ((0, 1), (4, 1), (8, 0), (11, y), (13, x), (0x1a, 0xc1),
                              (0x24, 0xc0), (0x26, 6), (0x27, 6), (0x29, 1)):
            memory[1, 0xD000 + offset] = value
        for label, value in (("wLinkLocalRespawnX", x), ("wLinkLocalRespawnY", y), ("wEnteredWarpPosition", 0xff)):
            write(label, value)
        for label in ("animateLinkStanding", "resetCamera"):
            native.run(label, argument=0)
        trace = bytearray()
        sequence = bytearray()
        poses = {}
        phase_starts = {}
        protection = None
        for tick in range(1, 111):
            write("wFrameCounter", tick - 1)
            write("wKeysPressed", 0x40 if tick <= 30 or 100 <= tick <= 104 else 0)
            for label in ("updateSpecialObjects", "updateInteractions", "updateParts", "loadLinkAndCompanionAnimationFrame"):
                native.run(label, argument=0)
            phase = (3 if memory[1, 0xD005] == 3 else 2 if memory[1, 0xD005] == 2
                     else 1 if read("wLinkSwimmingState") == 0x42 else 0)
            assert phase == (0 if tick < 15 or tick >= 58 else 1 if tick < 40 else 2 if tick < 42 else 3), (game, tick, phase)
            assert read("wLinkHealth") == (12 if tick < 42 else 10)
            if phase != 0:
                phase_starts.setdefault(phase, tick)
            elif phase_starts and 0 not in phase_starts:
                phase_starts[0] = tick
            if phase == 1 and protection is None:
                protection = memory[1, 0xD02B]
            trace.extend((phase, read("wLinkHealth"), memory[1, 0xD02B]))
            trace.extend(bytes(memory[1, 0xD00A:0xD00E]))
            if art_directory is not None and phase == 1:
                splash = [slot for slot in range(0xd040, 0xe000, 0x100) if memory[1, slot]
                          and memory[1, slot + 1] == 4 and memory[1, slot + 0x1a] & 0x80]
                actors = ([0xd000] if memory[1, 0xd01a] & 0x80 else []) + splash
                pose = capture_sprites(native, tuple(actors), size=32) if actors else bytes(32 * 32 * 4)
                sequence.append(poses.setdefault(pose, len(poses)))
        print(f"{game} ${room:04x}: 110 updates SHA256={sha256(trace).hexdigest()}")
        if art_directory is not None:
            art_directory.mkdir(parents=True, exist_ok=True)
            game_id = 1 if game == "ages" else 2
            timing = bytes((game_id, phase_starts[2] - phase_starts[1], phase_starts[3] - phase_starts[2],
                            phase_starts[0] - phase_starts[3], protection))
            frames = bytes((game_id, len(sequence), len(poses))) + sequence + b"".join(poses)
            for extension, data in (("orla", b"ORLA\x01" + timing), ("orlv", b"ORLV\x02" + frames)):
                out = art_directory / f"{game}-lava-fall.{extension}"
                temporary = out.with_suffix(".tmp")
                temporary.write_bytes(data)
                temporary.replace(out)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, args.art_directory)
