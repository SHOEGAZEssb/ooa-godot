"""Verify when original dungeon scripts reveal a chest after the last torch."""

import argparse
from pathlib import Path

from native_lookup import NativeLookup, PINS
from verify_dungeon_treasure import load_room

# Room, chest tile, required torch count, puff/chest/flag ticks for a first visit.
CASES = {
    "ages": (0x0455, 0x4c, 2, 14, 30, None),
    "seasons": (0x0464, 0x95, 3, 23, 39, 13),
}


def verify(game, rom, preset, finish):
    room, tile, count, puff_at, chest_at, flag_at = CASES[game]
    if preset == 0xa0:
        puff_at = chest_at = flag_at = None
    elif preset == 0x80 and game == "seasons":
        puff_at, chest_at, flag_at = 2, 18, None
    elif not finish:
        puff_at = chest_at = flag_at = None
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        labels, memory = native.labels, native.memory
        layout = labels["wRoomLayout"][1] + tile
        collision = labels["wRoomCollisions"][1] + tile
        flags = labels["wGroup4RoomFlags"][1] + (room & 255)
        memory[flags] = preset
        # Isolate the consumer of wNumTorchesLit from seed flight and equipment.
        native.write("wNumTorchesLit", count - 1)
        for tick in range(1, 51):
            if tick == 12 and finish:
                native.write("wNumTorchesLit", count)
            native.write("wFrameCounter", tick - 1)
            native.run("updateInteractions")
            native.run("updateParts")
            puff = any(memory[1, slot] and memory[1, slot + 1] == 5
                       for slot in range(0xd040, 0xe000, 0x100))
            chest = chest_at is not None and tick >= chest_at
            flagged = flag_at is not None and tick >= flag_at
            expected = (0xf1 if chest else 0xa3, 15 if chest else 0,
                        preset | (0x80 if flagged else 0),
                        puff_at is not None and puff_at <= tick < puff_at + 19)
            actual = (memory[layout], memory[collision], memory[flags], puff)
            assert actual == expected, (game, room, preset, tick, actual, expected)
    print(f"{game} ${room:04x} flags=${preset:02x} final_torch={finish}: "
          f"puff={puff_at}, chest={chest_at}, flag={flag_at}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    args = parser.parse_args()
    for initial in (0, 0x80, 0xa0):
        verify(args.game, args.rom, initial, True)
    verify(args.game, args.rom, 0, False)
