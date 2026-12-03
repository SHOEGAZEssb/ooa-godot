"""Compare native explicit tile and vertical edge selection across both room directories."""
import argparse
from hashlib import sha256
from importlib.metadata import version
from pathlib import Path

from native_lookup import NativeLookup, PINS

TILES = (0x21, 0x54, 0xad)
DIRECTIONS = (0, 2)
POSITIONS = (0, 255)


def verify(game, source):
    trace = bytearray()
    no_warp = bytes((0xff, 0xff, 0xff))
    with NativeLookup(game, source, PINS[game]) as native:
        native.run("findWarpSourceAndDest")
        native.write("wLinkObjectIndex", 0xd0)
        if game == "ages":
            native.write("wDisableWarps", 0)
            native.write("wTilesetFlags", 0)

        def request(routine):
            native.write("wWarpDestGroup", 0xff)
            native.run(routine)
            group = native.read("wWarpDestGroup")
            return no_warp if group & 0x80 else bytes((group, native.read("wWarpDestRoom"), native.read("wWarpTransition")))

        for group in range(8):
            native.write("wActiveGroup", group)
            for room in range(256):
                native.write("wActiveRoom", room)
                for tile in TILES:
                    native.write("hFF8D", tile)
                    trace.extend(request("findWarpSourceAndDest"))
                for direction in DIRECTIONS:
                    native.write("wScreenTransitionDirection", direction)
                    for x in POSITIONS:
                        native.write("wScrollMode", 4)
                        native.memory[1, native.labels["w1Link.xh"][1]] = x
                        trace.extend(request("findScreenEdgeWarpSource"))
        arrivals = bytearray()
        starts = [native.labels[f"group{group}WarpDestTable"][1] for group in range(8)]
        ends = starts[1:] + [native.labels["warpSourcesTable"][1]]
        for group, (start, end) in enumerate(zip(starts, ends)):
            for index in range((end - start) // 3):
                native.write("wWarpDestGroup", group)
                native.write("wWarpDestRoom", index)
                native.write("wWarpTransition", 4)
                native.write("wActiveGroup", 4)
                native.write("wDungeonIndex", 0xff)
                if game == "seasons":
                    native.write("wc6e5", 0)
                native.run("applyWarpDest")
                arrivals.extend((native.read("wWarpDestRoom"), native.read("wWarpDestPos"),
                                 native.read("wWarpTransition") & 0x7f))
    print(f"{game}: {len(trace) // 3} native warp lookups, SHA-256 {sha256(trace).hexdigest()}")
    print(f"{game}: {len(arrivals) // 3} native warp arrivals, SHA-256 {sha256(arrivals).hexdigest()}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ages", type=Path)
    parser.add_argument("seasons", type=Path)
    args = parser.parse_args()
    if version("pyboy") != "2.9.0":
        raise RuntimeError("Install the pinned PyBoy 2.9.0 dependency.")
    for name in PINS:
        verify(name, getattr(args, name))
