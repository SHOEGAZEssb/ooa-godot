"""Measure and capture the held level-one sword and grounded spin in both original games."""

import argparse
from hashlib import sha256
from pathlib import Path
import struct
import zlib

from capture_link_swing import ROM_MD5, capture


def generate(game, rom, output):
    symbols = rom.with_suffix(".sym").read_text()
    frames = []
    directory = bytearray()

    def frame_index(pose):
        pixels = pose(size=64, anchor=32)
        if pixels not in frames:
            frames.append(pixels)
        return frames.index(pixels)

    for facing in range(4):
        trace = bytearray()
        spin_steps = bytearray()
        poses = []
        phases = []
        offsets = []

        def observe(tick, parent, link, blade, locked, pose):
            state = parent[4] if parent[0] else 0
            phase = parent[0x21] if parent[0] else 0
            trace.extend(bytes((state, phase, link[8], locked)) + link[10:14] + blade[0x24:0x29])
            expected = 1 if tick < 17 else 2 if tick < 58 else 3 if tick < 75 else 4 if tick < 98 else 0
            assert state == expected and link[8] == facing and bool(locked) == (expected in (1, 4))
            if tick == 17 or 58 <= tick < 66:
                poses.append(frame_index(pose))
            if state == 4:
                rotation = phase & 7
                dy, dx = blade[11] - link[11], blade[13] - link[13]
                assert blade[0x24] == 0x88 and tuple(blade[0x26:0x29]) == (9, 9, 0xfc)
                spin_steps.extend(struct.pack("<BbbBBBH", rotation, dy, dx, *blade[0x26:0x29], frame_index(pose)))
                phases.append(rotation)
                offsets.append((dy, dx))

        capture(rom, symbols, facing, [1]*75 + [0]*28, game=game, observe=observe)
        assert len(poses) == 9 and len(spin_steps) == 23*8 and len(set(offsets)) == 8
        assert phases == [(facing * 2 + i) % 8 for i, duration in enumerate((3, 2, 3, 2, 3, 2, 3, 2, 3))
                          for _ in range(duration)]
        directory.extend(struct.pack("<9H", *poses))
        directory.extend(spin_steps)
        print(f"{game} direction {facing}: charge 17, ready 58, spin duration 23; trace {sha256(trace).hexdigest()}")

    def short_release(tick, parent, link, blade, locked, pose):
        state = parent[4] if parent[0] else 0
        assert state != 4 and (tick < 50 or state == 0), (tick, state)

    capture(rom, symbols, 1, [1]*50 + [0]*12, game=game, observe=short_release)
    if output:
        output.mkdir(parents=True, exist_ok=True)
        path = output / f"{game}-sword-spin.orqv"
        temp = path.with_suffix(".tmp")
        temp.write_bytes(b"ORQV\x01" + struct.pack("<BBBBH", 1 if game == "ages" else 2, 41, 8, 23, len(frames))
                         + directory + zlib.compress(b"".join(frames), 9))
        temp.replace(path)
        print(f"{path}: {len(frames)} original PPU poses")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(ROM_MD5))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    opts = parser.parse_args()
    from hashlib import md5
    assert md5(opts.rom.read_bytes()).hexdigest() == ROM_MD5[opts.game], "unpinned original ROM"
    generate(opts.game, opts.rom, opts.art_directory)
