"""Verify the original directed terrain probes and representative spin cuts."""

import argparse
from contextlib import redirect_stdout
from hashlib import md5
from io import StringIO
from pathlib import Path

from capture_link_swing import ROM_MD5, capture

OFFSETS = ((0, -14), (13, -14), (13, 0), (13, 13), (0, 13), (-14, 13), (-14, 0), (-14, -14), (0, 0))
AGES = (1, 0x37, 0xc8, 90)
SEASONS = (3, 0x57, 0xe5, 85)


def verify(game, rom):
    symbols = rom.with_suffix(".sym").read_text()
    hold = [1] * 75 + [0] * 30
    for facing in range(4):
        probes = []
        capture(rom, symbols, facing, hold, game=game,
                observe_probe=lambda frame, x, y, tile, original: probes.append((frame, x, y)))
        directions = ((facing * 2 + i) % 8 for i in range(1, 9))
        expected = [(6, *OFFSETS[facing * 2])] + [
            (age, *OFFSETS[direction]) for age, direction in zip((78, 80, 83, 85, 88, 90, 93, 95), directions)
        ] + [(98, *OFFSETS[8])]
        assert probes == expected, (game, facing, probes, expected)

    facing, target, original, damage_tick = AGES if game == "ages" else SEASONS
    probes = []
    output = StringIO()
    with redirect_stdout(output):
        capture(rom, symbols, facing, hold, game=game, tile_break=True,
                observe_probe=lambda frame, x, y, tile, kind: probes.append((frame, tile, kind)))
    assert (damage_tick, target, original) in probes and all(
        tile != target or frame >= damage_tick for frame, tile, _ in probes)
    tiles = {int(step) - 1: (int(metatile, 16), int(collision, 16)) for step, _, metatile, collision in
             (line.split() for line in output.getvalue().splitlines()[1:])}
    assert tiles[damage_tick - 1][0] == original and tiles[damage_tick][0] != original
    assert tiles[damage_tick][1] == 0
    print(f"{game}: all directions and final center match; tile ${target:02x} changes on {damage_tick} "
          f"to ${tiles[damage_tick][0]:02x}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(ROM_MD5))
    parser.add_argument("rom", type=Path)
    args = parser.parse_args()
    assert md5(args.rom.read_bytes()).hexdigest() == ROM_MD5[args.game], "unpinned original ROM"
    verify(args.game, args.rom)
