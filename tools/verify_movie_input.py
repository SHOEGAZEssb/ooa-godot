"""Measure Start during the original boot logo and the opening movie load."""
import argparse
from hashlib import md5
from pathlib import Path

from native_lookup import PINS
from native_startup import NativeStartup


def verify(game, rom, core):
    if md5(rom.read_bytes(), usedforsecurity=False).hexdigest() != PINS[game]:
        raise ValueError("The ROM does not match the pinned build.")
    for first_press, hold, expected_title in [
        (252, 30, None), (256, 1, 256), (260, 1, None),
        (272, 1, None), (260, 30, 273), (273, 1, 273),
    ]:
        with NativeStartup(core, rom) as native:
            for update in range(1, 282):
                native.tick(*(("start",) if first_press <= update < first_press + hold else ()))
                if native.read(0xc2e6) == 3:
                    break
            else:
                update = None
        assert update == expected_title, (game, first_press, hold, update, expected_title)
    print(f"{game}: native Start polls at movie entry and after the LCD-off graphics load")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("core", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, args.core)
