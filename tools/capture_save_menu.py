"""Extract and verify the shared normal save menu after each original opening."""
import argparse
from hashlib import md5
from pathlib import Path
import zlib

from capture_meadow_conflict import capture_conflict
from capture_meadow_cutaways import capture_cutaways
from capture_meadow_performance import capture_approach
from capture_onox_backdrops import record_crystal_reveal, record_gems, record_intro
from capture_opening_conclusion import capture_ages_conclusion, capture_seasons_conclusion
from capture_opening_story import store
from capture_room_performance import capture_dance, capture_scatter, capture_storm_tiles
from capture_temple_collapse import record_temple_collapse
from native_lookup import PINS
from native_startup import NativeStartup


def finish_intro(native, game):
    if game == "ages":
        capture_approach(native)
        capture_conflict(native)
        capture_cutaways(native)
        capture_ages_conclusion(native)
    else:
        capture_dance(native)
        capture_storm_tiles(native)
        capture_scatter(native)
        record_intro(native)
        record_gems(native)
        record_crystal_reveal(native)
        record_temple_collapse(native)
        capture_seasons_conclusion(native)


def menu_art(native):
    for _ in range(10):
        native.tick()
    native.tick("start", "select")
    interactive = None
    for age in range(111):
        ram = native.memory()
        if ram[0xbcb] == 3 and ram[0xbcc] == 1 and not ram[0x4ab] and age >= 19 and interactive is None:
            interactive = age
        native.tick()
    if interactive != 29 or native.pixel_format != 2:
        raise ValueError(f"Native save menu input gate was {interactive}, expected 29.")
    frames = [native.screen]
    for _ in range(2):
        native.tick("down")
        native.tick()
        frames.append(native.screen)
    if len(set(frames)) != 3:
        raise ValueError("The original save selector did not visit its three rows.")
    # Only the cursor changes across rows. The most-common byte at each
    # position supplies the true native panel with the cursor hidden.
    panel = bytearray()
    for first, second, third in zip(*frames):
        if first != second and first != third and second != third:
            raise ValueError("The original menu changes more than its selector.")
        panel.append(second if second == third else first)
    for frame in frames:
        positions = [i // 2 for i, (a, b) in enumerate(zip(frame, panel)) if a != b]
        if not positions or len(positions) > 160 or max(positions) - min(positions) > 2560:
            raise ValueError("Expected the difference to be a single native cursor.")
    return b"ORSM\x01" + zlib.compress(bytes(panel) + b"".join(frames), 9)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("assets", type=Path)
    parser.add_argument("--gambatte", type=Path, required=True)
    args = parser.parse_args()
    if md5(args.rom.read_bytes(), usedforsecurity=False).hexdigest() != PINS[args.game]:
        raise ValueError("The save menu must be extracted from the pinned ROM.")
    with NativeStartup(args.gambatte, args.rom) as replay:
        finish_intro(replay, args.game)
        data = menu_art(replay)
    args.assets.mkdir(parents=True, exist_ok=True)
    store(args.assets, f"{args.game}-save-menu.orsm", data)
    print(f"{args.game}: native save menu input @29, three cursor locations, and the original panel.")
