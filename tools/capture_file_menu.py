"""Measure native file creation and capture source menu art for the shared frontend."""
import argparse
from hashlib import md5
from pathlib import Path
import struct
import zlib

from native_lookup import PINS
from native_startup import NativeStartup

# First naturally reachable title after the full intro. All controls are physical
# joypad presses; there are no WRAM patches, including for the test save.
INPUT = {5200: "start", 5300: "a", 5350: "a", 5380: "a", 5400: "start", 5420: "a",
         5500: "a", 6200: "a"}
CAPTURES = {5280: "files", 5330: "new", 5370: "name", 5390: "name-one", 5460: "filled", 5550: "speed"}
MENU = 0xcbb3
SUBSTATE = 0xcbb4
CURSOR = 0xcbbc
OUTPUT = 0xcbbe


# All four channels in audio/common/mus/fileSelect.s repeat every 448
# music updates after the intro. Clip at a matching pair of live engine
# states, not by guessing a loop from PCM amplitude.
MUSIC_START = 5238
MUSIC_LOOP = 5710
MUSIC_PERIOD = 448
MUSIC_CHANNELS = (0, 1, 4, 6)


def capture_music(core, rom, game, assets):
    def music_state(ram):
        return tuple(ram[base + channel]
                     for base in (0x6d, 0x75, 0x7d) for channel in MUSIC_CHANNELS)

    audio = bytearray()
    states = {}
    loop_sample = None
    with NativeStartup(core, rom) as native:
        for tick in range(1, MUSIC_LOOP + 2 * MUSIC_PERIOD):
            native.tick(*("start",) if tick == 5200 else ())
            if MUSIC_LOOP <= tick:
                ram = native.memory()
                assert ram[MENU - 0xc000] == 1 and ram[SUBSTATE - 0xc000] == 1
                states[tick] = music_state(ram)
            if tick == MUSIC_LOOP:
                loop_sample = len(audio) // 4
            if MUSIC_START <= tick < MUSIC_LOOP + MUSIC_PERIOD:
                audio.extend(native.audio)

    assert all(states[tick] == states[tick + MUSIC_PERIOD] for tick in range(MUSIC_LOOP, MUSIC_LOOP + MUSIC_PERIOD))
    assert loop_sample and 240000 < len(audio) // 4 - loop_sample < 252000
    header = struct.pack("<4sBBII", b"ORMS", 1, 1 if game == "ages" else 2, loop_sample, len(audio) // 4)
    path = assets / f"{game}-file-menu.orms"
    temp = path.with_suffix(".tmp")
    temp.write_bytes(header + zlib.compress(audio, 6))
    temp.replace(path)
    print(f"{game}: file select music repeats after {MUSIC_PERIOD} validated updates "
          f"(PCM samples {loop_sample}–{len(audio) // 4})")

def capture(core, rom, game, assets):
    if md5(rom.read_bytes(), usedforsecurity=False).hexdigest() != PINS[game]:
        raise ValueError(f"{game}: ROM does not match the pinned build.")
    pictures = {}
    with NativeStartup(core, rom) as native:
        for tick in range(1, 6237):
            native.tick(*([INPUT[tick]] if tick in INPUT else []))
            if tick in CAPTURES:
                assert native.pixel_format == 2
                pictures[CAPTURES[tick]] = native.screen
            if tick in (5248, 5304, 5356, 5434, 5500, 6200):
                expected = {5248: (1, 1), 5304: (5, 1), 5356: (2, 1), 5434: (1, 1),
                            5500: (1, 2), 6200: (1, 3)}[tick]
                actual = native.read(MENU), native.read(SUBSTATE)
                assert actual == expected, (game, tick, actual)
            if tick == 5380:
                assert native.read(OUTPUT) == 1
            if tick == 5400:
                assert native.read(CURSOR) == 0x5a
            if tick == 5500:
                assert native.read(0xc602) == ord("A") and native.read(0xc629) == 2
        assert native.read(0xc2ee) == 2 and native.read(0xc2ef) == 13  # game-specific intro's initial dispatch
        saved = native.memory(0)
        assert saved and any(saved), f"{game}: the native file was not written"
    # Alternate cursor locations expose the pixels underneath the original cursors.
    # These are sampled from physical input variants, not edited ROM state.
    alternates = {
        "files-down": (5250, "down", 5280),
        "new-down": (5320, "down", 5330),
        "name-right": (5360, "right", 5370),
        "speed-right": (5530, "right", 5550),
    }
    for label, (at, button, end) in alternates.items():
        with NativeStartup(core, rom) as native:
            for tick in range(1, end + 1):
                key = button if tick == at else INPUT.get(tick)
                native.tick(*([key] if key else []))
            pictures[label] = native.screen
    # Isolate graphics: keep source frames local, with cursor/name compositing left
    # to the engine instead of replaying the recorded menu choices.
    assets.mkdir(parents=True, exist_ok=True)
    pack = assets / f"{game}-file-menu.orfm"
    head = struct.pack("<4sBBH", b"ORFM", 1, 2, len(pictures))
    compressed = zlib.compress(b"".join(pictures[key] for key in (*CAPTURES.values(), *alternates)), 8)
    temporary = pack.with_suffix(".tmp")
    temporary.write_bytes(head + compressed)
    temporary.replace(pack)
    capture_music(core, rom, game, assets)
    print(f"{game}: original new file named A saved, default message speed 3, source menu captures written")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--gambatte", type=Path, required=True)
    parser.add_argument("--assets", type=Path, required=True)
    args = parser.parse_args()
    capture(args.gambatte, args.rom, args.game, args.assets)
