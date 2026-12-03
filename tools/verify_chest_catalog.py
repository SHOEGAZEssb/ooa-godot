"""Run native chest lookup for every logical room, plus its treasure descriptor."""
import argparse
from hashlib import sha256
from importlib.metadata import version
from pathlib import Path

from native_lookup import NativeLookup, PINS


RESULT = 0xc2b0
ACTOR = 0xd240

def verify(name, source):
    with NativeLookup(name, source, PINS[name]) as native:
        memory = native.memory

        def store_output(register_to_a, offset):
            return (register_to_a, 0xea, (RESULT + offset) & 255, (RESULT + offset) >> 8)

        # Save the function's E tile and BC treasure/subtype before this harness changes banks.
        lookup = (*store_output(0x7b, 0), *store_output(0x78, 1), *store_output(0x79, 2))
        trace = bytearray()
        native.run("getChestData", lookup)
        for group in range(8):
            for room in range(256):
                native.write("wActiveGroup", group)
                native.write("wActiveRoom", room)
                native.run("getChestData", lookup)
                tile, treasure, subtype = memory[RESULT:RESULT + 3]
                if tile == 0xff:
                    if (treasure, subtype) != (0x28, 0):
                        raise RuntimeError("Unexpected native missing-chest fallback.")
                    continue
                memory[1, ACTOR + 2] = treasure
                memory[1, ACTOR + 3] = subtype
                native.run("interactionLoadTreasureData", object_page=ACTOR >> 8)
                spawn, collect, flags, parameter, text = memory[1, ACTOR + 0x31:ACTOR + 0x36]
                graphics = memory[1, ACTOR + 2]
                trace.extend((room, group, tile, treasure, subtype, spawn << 4 | flags | collect,
                              parameter, text, graphics))
    print(f"{name}: 2048 native lookups, {len(trace) // 9} chests, SHA-256 {sha256(trace).hexdigest()}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ages", type=Path)
    parser.add_argument("seasons", type=Path)
    args = parser.parse_args()
    if version("pyboy") != "2.9.0":
        raise RuntimeError("Install the pinned PyBoy 2.9.0 dependency.")
    for name in PINS:
        verify(name, getattr(args, name))
