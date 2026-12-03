"""Compare ordinary overworld adjacency with the native next-room selector."""
import argparse
from hashlib import sha256
from importlib.metadata import version
from pathlib import Path

from native_lookup import NativeLookup, PINS

DIRECTIONS = ((0, -1), (1, 0), (0, 1), (-1, 0))


def verify(game, source):
    trace = bytearray()
    grid = 14 if game == "ages" else 16
    with NativeLookup(game, source, PINS[game]) as native:
        native.run("getChestData")
        bank, address = native.labels["mapTransitionGroup0Data"]
        special = set()
        while native.memory[bank, address]:
            special.add(native.memory[bank, address])
            address += 2
        for row in range(grid):
            for column in range(grid):
                room = row * 16 + column
                for direction, (dx, dy) in enumerate(DIRECTIONS):
                    for x in (0x20, 0x78):
                        if (not 0 <= row + dy < grid or not 0 <= column + dx < grid
                                or room in special):
                            trace.extend((0, 0))
                            continue
                        native.write("wActiveGroup", 0)
                        native.write("wActiveRoom", room)
                        native.write("wScreenTransitionDirection", direction)
                        native.write("wScrollMode", 4)
                        native.write("wLinkObjectIndex", 0xd0)
                        native.write("wDungeonIndex", 0xff)
                        native.write("wWarpDestGroup", 0xff)
                        native.memory[1, native.labels["w1Link.xh"][1]] = x
                        native.run("findScreenEdgeWarpSource")
                        if not native.read("wWarpDestGroup") & 0x80:
                            trace.extend((0, 0))
                            continue
                        native.run("getNextActiveRoom")
                        trace.extend((1, native.read("wActiveRoom")))
    print(f"{game}: {len(trace) // 2} ordinary map edge samples, SHA-256 {sha256(trace).hexdigest()}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ages", type=Path)
    parser.add_argument("seasons", type=Path)
    args = parser.parse_args()
    if version("pyboy") != "2.9.0":
        raise RuntimeError("Install the pinned PyBoy 2.9.0 dependency.")
    for name in PINS:
        verify(name, getattr(args, name))
