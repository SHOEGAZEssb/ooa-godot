"""Refresh timed scene effects without rebuilding existing illustration and text packs."""
import argparse
from hashlib import md5
from pathlib import Path
import zlib

from capture_meadow_performance import capture_approach
from capture_room_performance import SCATTER_START_BEAT, capture_scatter, capture_storm_tiles
from capture_selector_audio import NativeAudioCapture
from capture_stage_audio import pack_stage_audio
from capture_story_panorama import capture_dance
from capture_world_audio import save
from native_lookup import PINS


def update(game, rom, directory, core):
    if md5(rom.read_bytes(), usedforsecurity=False).hexdigest() != PINS[game]:
        raise ValueError(f"{game}: ROM does not match the pinned build.")
    path = directory / f"{game}.orcp"
    pack = path.read_bytes()
    version = b"\x08\x01" if game == "ages" else b"\x06\x02"
    if not pack.startswith(b"ORCP" + version):
        raise ValueError(f"{game}: generate the published opening scene pack first.")
    payload = zlib.decompress(pack[6:])
    panorama_cue = b"ORPS\x01\x55" if game == "ages" else b"ORPS\x0c\x55"
    if not payload.endswith(panorama_cue):
        offset = payload.rfind(panorama_cue + b"ORSA")
        if offset < 0:
            raise ValueError(f"{game}: the opening scene has an unexpected trailer.")
        end = offset + len(panorama_cue)
        old = payload[end + 4:]
        if len(old) < 2 or len(old) != 2 + 4 * int.from_bytes(old[:2], "little"):
            raise ValueError(f"{game}: the prior timed audio trailer is invalid.")
        payload = payload[:end]
    with NativeAudioCapture(core, rom) as native:
        if game == "ages":
            _, _, cues = capture_approach(native, include_audio=True)
        else:
            capture_dance(native)
            capture_storm_tiles(native)
            _, _, scatter = capture_scatter(native, include_audio=True)
            cues = [(SCATTER_START_BEAT + beat, age, command) for beat, age, command in scatter]
    save(path, pack[:6] + zlib.compress(payload + pack_stage_audio(cues), 9))
    print(f"{game}: updated {len(cues)} timed sound cues without changing the existing scene.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("assets", type=Path)
    parser.add_argument("--gambatte", type=Path, required=True)
    args = parser.parse_args()
    update(args.game, args.rom, args.assets, args.gambatte)
