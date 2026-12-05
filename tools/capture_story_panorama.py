"""Extract and verify a scrolling native story illustration, not a cutscene movie."""
import argparse
from hashlib import md5
from pathlib import Path
import struct
import zlib

from native_lookup import PINS
from native_startup import NativeStartup
from trace_camp_conversations import verify


def stitch_horizontal(samples, width, height, bytes_per_pixel):
    """Assemble a wide image and prove that every sampled viewport recrops exactly."""
    max_scroll = max(samples)
    if sorted(samples) != list(range(max_scroll + 1)) or not 0 < max_scroll < width:
        raise ValueError("The scene did not expose a continuous horizontal pan.")
    stride = width * bytes_per_pixel
    canvas_stride = (width + max_scroll) * bytes_per_pixel
    rows = bytearray(canvas_stride * height)
    for y in range(height):
        left = y * stride
        start = y * canvas_stride
        rows[start:start + stride] = samples[0][left:left + stride]
        rows[start + stride:start + canvas_stride] = samples[max_scroll][left + stride - max_scroll * bytes_per_pixel:left + stride]
        for x, frame in samples.items():
            offset = start + x * bytes_per_pixel
            if rows[offset:offset + stride] != frame[left:left + stride]:
                raise ValueError(f"Native view at offset {x}, row {y} has a non-static overlap.")
    return bytes(rows)


def _capture_panorama(native, label, enter, observe=None):
    enter(native)
    samples = {}
    for _ in range(650):
        ram = native.memory()
        if observe is not None:
            observe(native, ram)
        if ram[0xc03] == 2 and ram[0x4ab] == 0:
            # The first frame at a new scroll-register value can still show the
            # old PPU latch. Use the settled frame for each eight-update stop.
            samples[ram[0x487]] = native.screen
        native.tick()
    assert native.pixel_format == 2 and max(samples) == 40
    width, height, scroll = native.WIDTH, native.HEIGHT, max(samples)
    image = stitch_horizontal(samples, width, height, bytes_per_pixel=2)
    assert len(image) == 2 * (width + scroll) * height
    print(f"{label}: all {len(samples)} native viewports recrop pixel-exactly.")
    return struct.pack("<4sBHH", b"ORPN", 1, width + scroll, height) + zlib.compress(image, 9)


def capture_dance(native, observe=None):
    return _capture_panorama(native, "Seasons dance illustration", verify, observe)


def capture_nayru(native, observe=None):
    from trace_meadow_conversations import verify as enter_meadow
    return _capture_panorama(native, "Ages singing illustration", enter_meadow, observe)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("rom", type=Path)
    parser.add_argument("assets", type=Path)
    parser.add_argument("--gambatte", type=Path, required=True)
    parser.add_argument("--game", choices=tuple(PINS), default="seasons")
    args = parser.parse_args()
    if md5(args.rom.read_bytes(), usedforsecurity=False).hexdigest() != PINS[args.game]:
        raise ValueError(f"The ROM does not match the pinned {args.game} build.")
    with NativeStartup(args.gambatte, args.rom) as replay:
        content = capture_nayru(replay) if args.game == "ages" else capture_dance(replay)
    args.assets.mkdir(parents=True, exist_ok=True)
    scene = "singing" if args.game == "ages" else "dance"
    path = args.assets / f"{args.game}-opening-{scene}.orpn"
    temporary = path.with_suffix(".orpn.tmp")
    temporary.write_bytes(content)
    temporary.replace(path)
