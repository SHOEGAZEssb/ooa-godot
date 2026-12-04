"""Decode the selector title from the pinned original title screen's tile plane."""
import argparse
from hashlib import md5
from pathlib import Path
import struct
import zlib

from capture_stage_background import StageBackground
from native_lookup import PINS
from native_startup import NativeStartup

WIDTH, HEIGHT = 144, 90


def capture_logo(native):
    # Start during the original attract movie, then wait for a lit, settled title.
    for age in range(690):
        native.tick(*(("start",) if age == 599 else ()))
    ram = native.memory()
    if ram[0x2e6] != 3 or ram[0x4ab]:
        raise ValueError("The original title did not settle.")
    art = StageBackground.from_native(native)
    if art.scx or art.scy or not art.lcdc & 0x80:
        raise ValueError("Unexpected original title camera or disabled LCD.")
    colors = [bytes(((word & 31) << 3, ((word >> 5) & 31) << 3, ((word >> 10) & 31) << 3))
              for word, in struct.iter_unpack("<H", art.palettes)]
    data = bytearray()
    for shade in art.indices(12, 20, WIDTH, HEIGHT):
        palette, ink = divmod(shade, 4)
        # Keep the subtitle's black letter outlines, but not the title
        # background or the cycling torch cells outside the lettering.
        visible = palette != 1 and (ink != 0 or palette in (4, 6)) and shade not in (21, 31)
        data.extend(colors[shade] + b"\xff" if visible else b"\0\0\0\0")
    if not any(data[3::4]) or all(data[3::4]):
        raise ValueError("The title cutout is not independently transparent.")
    return struct.pack("<4sBHH", b"ORSL", 1, WIDTH, HEIGHT) + zlib.compress(data, 9)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("assets", type=Path)
    parser.add_argument("--gambatte", type=Path, required=True)
    args = parser.parse_args()
    if md5(args.rom.read_bytes(), usedforsecurity=False).hexdigest() != PINS[args.game]:
        raise ValueError("The title needs the pinned ROM.")
    with NativeStartup(args.gambatte, args.rom) as native:
        data = capture_logo(native)
    args.assets.mkdir(parents=True, exist_ok=True)
    out = args.assets / f"{args.game}-selector-logo.orsl"
    out.write_bytes(data)
    print(f"{args.game}: native transparent title artwork")
