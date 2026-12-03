"""Compare the imported metatile warp gate to both original lookup routines."""
import argparse
from pathlib import Path

from native_lookup import NativeLookup, PINS

def verify(game, rom, directory):
    packed = (directory / (game + ".orws")).read_bytes()
    if packed[:6] != b"ORWS" + bytes((2, 1 if game == "ages" else 2)) or len(packed) != 6 + 2 * 6 * 256:
        raise ValueError(f"{game}: invalid packed warp surfaces")
    with NativeLookup(game, rom, PINS[game]) as native:
        # Store payload A and carry separately before the harness resumes.
        result = 0xc2bd
        suffix = (0xea, result & 255, result >> 8, 0x3e, 0, 0xce, 0, 0xea, (result + 1) & 255, result >> 8)
        native.run("getChestData")
        cell = 0x55
        memory = native.memory
        memory[1, 0xd000+10:0xd000+14] = [0,0x58,0,0x58]
        native.write("wLinkObjectIndex", 0xd0)
        at_layout = native.labels["wRoomLayout"][1] + cell
        for profile in range(6):
            native.write("wActiveCollisions", profile)
            for metatile in range(256):
                native.run("checkTileIsWarpTile", argument=metatile, suffix=suffix)
                actual = native.memory[result] + 1 if native.memory[result + 1] else 0
                expected = packed[6 + profile * 256 + metatile]
                if actual != expected:
                    raise AssertionError(f"{game}: warp surface differs for profile {profile}, metatile ${metatile:02x}: {actual} vs {expected}")
                memory[at_layout] = metatile
                native.run("warpTransition_setLinkFacingDir")
                actual_facing = memory[1, 0xd000+8]
                entry = packed[6 + 6*256 + profile*256 + metatile]
                expected_facing = entry - 1 if entry else 2
                if actual_facing != expected_facing:
                    raise AssertionError(f"{game}: landing facing differs for profile {profile}, metatile ${metatile:02x}: {actual_facing} vs {expected_facing}")
    print(f"{game}: 1,536 native warp metatile lookups and 1,536 arrival facings match the imported tables")

if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ages", type=Path)
    parser.add_argument("seasons", type=Path)
    parser.add_argument("packs", type=Path)
    args = parser.parse_args()
    for game in PINS:
        verify(game, getattr(args, game), args.packs)
