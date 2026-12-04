"""Measure Link and tile occupancy against the native floor-button actor."""
import argparse
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS

PART = 0xd2c0
TILE = 0x5b
UPDATES = 38


def capture(game, source):
    trace = bytearray()
    with NativeLookup(game, source, PINS[game]) as native:
        native.run("partCode09", object_page=PART >> 8)
        memory = native.memory
        layout = native.labels["wRoomLayout"][1]
        buffer_bank, buffer = native.labels["w3RoomLayoutBuffer"]
        native.write("wccb1", 0)
        memory[1, 0xd026:0xd028] = [6, 6]
        for scenario in range(3):
            memory[1, PART:PART + 0x40] = [0] * 0x40
            memory[1, PART:PART + 4] = [1, 0x09, 0x80, 0]
            memory[1, PART + 0x0b] = 0x58
            memory[1, PART + 0x0d] = 0xb8
            memory[1, PART + 0x26:PART + 0x28] = [2, 2]
            memory[layout + TILE] = 0x0c
            memory[buffer_bank, buffer + TILE] = 0x0c
            native.write("wActiveTriggers", 0)
            for tick in range(UPDATES):
                memory[1, 0xd00b] = 0x58
                memory[1, 0xd00d] = 0xb8 if scenario < 2 and 1 <= tick <= 4 else 0x90
                memory[1, 0xd00f] = int(scenario == 1 and tick < 3)
                if scenario == 2 and tick == 1:
                    memory[layout + TILE] = 0x1d
                if scenario == 2 and tick == 5:
                    memory[layout + TILE] = memory[buffer_bank, buffer + TILE]
                native.write("hActiveObject", PART >> 8)
                native.write("hActiveObjectType", 0xc0)
                native.run("partCode09", object_page=PART >> 8)
                trace.extend((memory[layout + TILE], native.read("wActiveTriggers")))
    return trace


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=PINS)
    parser.add_argument("rom", type=Path)
    parser.add_argument("output", type=Path, nargs="?")
    args = parser.parse_args()
    result = capture(args.game, args.rom)
    if args.output is not None:
        args.output.write_bytes(result)
    print(f"{args.game}: {len(result) // 2} native button updates, SHA-256 {sha256(result).hexdigest()}")
