"""Compare the bulk-imported enemy spawn rules with both original lookup routines."""
import argparse
from pathlib import Path

from native_lookup import NativeLookup, PINS

def verify(game, rom, directory):
    packed = (directory / (game + ".orsp")).read_bytes()
    if packed[:6] != b"ORSP" + bytes((1, 1 if game == "ages" else 2)) or len(packed) != 6 + 6 * 256:
        raise ValueError(f"{game}: invalid packed enemy spawn surfaces")
    with NativeLookup(game, rom, PINS[game]) as native:
        # The native routine takes the short tile in C and returns carry on rejection.
        tile, result = 0x55, 0xc2bf
        suffix = (0x3e, 0, 0xce, 0, 0xea, result & 255, result >> 8)
        at_layout = native.labels["wRoomLayout"][1] + tile
        at_collisions = native.labels["wRoomCollisions"][1] + tile
        # Boot before setting the register supplied to the lookup.
        native.run("getChestData")
        for profile in range(6):
            native.write("wActiveCollisions", profile)
            for metatile in range(256):
                native.memory[at_layout] = metatile
                for collision in (0, 1):
                    native.memory[at_collisions] = collision
                    native.emulator.register_file.C = tile
                    native.run("checkTileValidForEnemySpawn", suffix=suffix)
                    expected = bool(collision or packed[6 + profile * 256 + metatile])
                    if bool(native.memory[result]) != expected:
                        raise AssertionError(f"{game}: mismatch for profile {profile}, tile ${metatile:02x}, collision ${collision:02x}")
    print(f"{game}: 3,072 native enemy-spawn surface lookups match the imported table")

if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ages", type=Path)
    parser.add_argument("seasons", type=Path)
    parser.add_argument("packs", type=Path)
    args = parser.parse_args()
    for game in PINS:
        verify(game, getattr(args, game), args.packs)
