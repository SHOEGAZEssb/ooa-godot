"""Compare the imported metatile warp gate to both original lookup routines."""
import argparse
from pathlib import Path

from native_lookup import NativeLookup, PINS

def verify(game, rom, directory):
    packed = (directory / (game + ".orws")).read_bytes()
    if packed[:6] != b"ORWS" + bytes((1, 1 if game == "ages" else 2)) or len(packed) != 6 + 6 * 256:
        raise ValueError(f"{game}: invalid packed warp surfaces")
    with NativeLookup(game, rom, PINS[game]) as native:
        # Store payload A and carry separately before the harness resumes.
        result = 0xc2bd
        suffix = (0xea, result & 255, result >> 8, 0x3e, 0, 0xce, 0, 0xea, (result + 1) & 255, result >> 8)
        native.run("getChestData")
        for profile in range(6):
            native.write("wActiveCollisions", profile)
            for metatile in range(256):
                native.run("checkTileIsWarpTile", argument=metatile, suffix=suffix)
                actual = native.memory[result] + 1 if native.memory[result + 1] else 0
                expected = packed[6 + profile * 256 + metatile]
                if actual != expected:
                    raise AssertionError(f"{game}: warp surface differs for profile {profile}, metatile ${metatile:02x}: {actual} vs {expected}")
    print(f"{game}: 1,536 native warp metatile lookups match the imported table")

if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ages", type=Path)
    parser.add_argument("seasons", type=Path)
    parser.add_argument("packs", type=Path)
    args = parser.parse_args()
    for game in PINS:
        verify(game, getattr(args, game), args.packs)
