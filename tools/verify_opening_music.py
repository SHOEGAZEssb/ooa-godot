"""Verify the world music on both original fresh-file approaches to the opening scenes."""
import argparse
from pathlib import Path

from native_lookup import NativeLookup, PINS
from native_startup import NativeStartup
from trace_camp_conversations import enter as walk_to_camp
from trace_meadow_conversations import walk_to_meadow


def verify(game, rom, core):
    ages = game == "ages"
    order = (0x8a, 0x7a, 0x6a, 0x5a, 0x59, 0x49, 0x39) if ages else (0xa7, 0x97, 0x98)
    probe = NativeLookup(game, rom, PINS[game])
    labels = probe.labels
    fields = ("wActiveGroup", "wActiveRoom", "wActiveMusic", "wMusicVolume", "wChannelsEnabled")
    offsets = tuple(labels[field][1] & 0x1fff for field in fields)
    flag = (labels["wGlobalFlags"][1] & 0x1fff) + 1
    x_position = labels["w1Link.xh"][1] & 0x1fff

    with NativeStartup(core, rom) as native:
        tick = native.tick
        rows = []

        def observe(*keys):
            tick(*keys)
            ram = native.memory()
            group, room, command, volume, melodic_channel = (ram[index] for index in offsets)
            if group == 0 and room in order and ram[0xc03] != 2 and ram[0x2ef] in (0, 1):
                assert not ram[flag] & 4, "Fixture must precede INTRO_DONE."
                # Seasons' emitter queues the score directly and does not change wActiveMusic.
                playing = (command if ages else 8) if melodic_channel else 0
                state = room, playing, volume if playing else 0
                if not rows or rows[-1][:3] != state:
                    rows.append((*state, ram[x_position]))

        native.tick = observe
        (walk_to_meadow if ages else walk_to_camp)(native)
    trace = [row[:3] for row in rows]
    if ages:
        expected = [(0x8a, 0, 0), (0x7a, 0, 0), (0x6a, 0, 0), (0x6a, 0x0f, 3),
                    (0x5a, 0x0f, 3), (0x59, 0x0f, 3), (0x49, 0x0f, 3), (0x49, 8, 2),
                    (0x39, 8, 2), (0x39, 8, 3)]
    else:
        expected = [(0xa7, 0, 0), (0x97, 0, 0), (0x97, 8, 1), (0x97, 8, 2), (0x98, 8, 2), (0x98, 8, 3)]
        assert rows[2][3] < 0x70 <= rows[3][3], rows
    assert trace == expected, (game, rows)
    print(f"{game}: fresh-file music approach and volume transitions {rows}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("core", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, args.core)
