"""Import the native floating image part's room-space motion and music-note artwork."""

import argparse
from pathlib import Path

from capture_room_load_patch import isolated_actor_sprite, overworld_load
from native_lookup import NativeLookup, PINS


def capture(game, rom, directory):
    with NativeLookup(game, rom, PINS[game]) as native:
        overworld_load(native, 0, 0x39 if game == "ages" else 0x98, 0, 0)
        native.run("loadPaletteHeader", argument=0x0f)
        native.run("loadCommonGraphics")
        bank, address = native.labels["interactionCodea0@xOffsets"]
        start = (bank - 1) * 0x4000 + address
        weave = native.rom[start:start + 8]
        slot, x, y = 0xd240, 80, 64
        memory = native.memory
        travel, poses = [], []
        for right in (0, 1):
            memory[1, slot:slot + 0x40] = [0] * 0x40
            memory[1, slot:slot + 4] = [1, 0xa0, 1, right]
            memory[1, slot + 0x0b], memory[1, slot + 0x0d] = y, x
            native.run("updateInteractions")
            native.run("refreshLoadedTreeGfx")
            travel.append(tuple(memory[1, slot + field] for field in (6, 9, 0x10)))
            poses.append(isolated_actor_sprite(native, slot, x, y))
        (duration, left, speed), (other_duration, right, other_speed) = travel
        if duration != other_duration or speed != other_speed or poses[0] != poses[1]:
            raise ValueError("The original floating image directions do not share one effect.")

    directory.mkdir(parents=True, exist_ok=True)
    target = directory / f"{game}-music-note.orfi"
    temp = target.with_suffix(".tmp")
    temp.write_bytes(b"ORFI\x01" + bytes((1 if game == "ages" else 2, duration, left, right, speed)) + weave + poses[0])
    temp.replace(target)
    print(f"{game}: native music note, {duration} updates and two angles")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("directory", type=Path)
    args = parser.parse_args()
    capture(args.game, args.rom, args.directory)
