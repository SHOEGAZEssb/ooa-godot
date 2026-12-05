"""Refresh timed scene effects without rebuilding existing illustration and text packs."""
import argparse
from hashlib import md5
from pathlib import Path
import zlib
import struct

from capture_meadow_performance import capture_approach
from capture_meadow_conflict import capture_conflict
from capture_room_performance import APPLY_ROOM, PALETTE, PLAY, SCATTER_START_BEAT, SOUND, WAIT, capture_scatter, capture_storm_tiles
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
            _, conflict = capture_conflict(native, include_audio=True)
            cues.extend(conflict)
        else:
            capture_dance(native)
            capture_storm_tiles(native)
            _, _, scatter = capture_scatter(native, include_audio=True)
            cues = [(SCATTER_START_BEAT + beat, age, command) for beat, age, command in scatter]
    if game == "seasons":
        # Stop the score on the same instruction boundary as the first
        # palette change and lightning, without moving any visual cue.
        width, = struct.unpack_from("<H", payload, 12)
        program_start = 14 + width * 144 * 2
        stop = struct.pack("<BBH", APPLY_ROOM, SOUND, 0xf0)
        prefix = struct.pack("<BHBH", PLAY, 4, WAIT, 1)
        palette = struct.pack("<BBH", APPLY_ROOM, PALETTE, 0)
        initial = payload.find(prefix + palette, program_start + 1, program_start + 384)
        if initial >= 0:
            at = initial + len(prefix)
            payload = (payload[:program_start] + bytes((payload[program_start] + 1,))
                       + payload[program_start + 1:at] + stop + payload[at:])
        elif payload.find(prefix + stop + palette, program_start + 1, program_start + 384) < 0:
            raise ValueError("Seasons: unexpected storm script start.")
    save(path, pack[:6] + zlib.compress(payload + pack_stage_audio(cues), 9))
    print(f"{game}: updated {len(cues)} timed audio cues; kept existing artwork and text.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("assets", type=Path)
    parser.add_argument("--gambatte", type=Path, required=True)
    args = parser.parse_args()
    update(args.game, args.rom, args.assets, args.gambatte)
