"""Refresh timed scene effects without rebuilding existing illustration and text packs."""
import argparse
from hashlib import md5
from pathlib import Path
import zlib
import struct

from capture_meadow_performance import capture_approach
from capture_meadow_conflict import WARP_LINE, capture_conflict, separate_warp_audio
from capture_onox_backdrops import record_intro
from capture_room_performance import FADE, PALETTE, PLAY, SCATTER_START_BEAT, SOUND, TEXT, WAIT, capture_scatter, capture_storm_tiles
from capture_selector_audio import NativeAudioCapture
from capture_stage_audio import APPLY_ROOM, START_AUDIO_TRACK, StageAudioTrace, pack_audio_tracks, pack_stage_audio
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
        old_audio_length = 2 + 4 * int.from_bytes(old[:2], "little")
        if len(old) < old_audio_length or (len(old) != old_audio_length and
                not old[old_audio_length:].startswith(b"ORTQ")):
            raise ValueError(f"{game}: the prior timed audio trailer is invalid.")
        payload = payload[:end]
    tracks = b""
    with NativeAudioCapture(core, rom) as native:
        if game == "ages":
            _, _, cues = capture_approach(native, include_audio=True)
            conflict, observed = capture_conflict(native, include_audio=True)
            warp_beat, warp, remaining = separate_warp_audio(conflict, observed)
            tracks = pack_audio_tracks([warp])
            track_count = len(warp)
            cues.extend(remaining)
        else:
            capture_dance(native)
            *_, storm = capture_storm_tiles(native, include_audio=True)
            _, _, scatter = capture_scatter(native, include_audio=True)
            cues = [(SCATTER_START_BEAT + beat, age, command) for beat, age, command in scatter]
            castle = StageAudioTrace(native, game, score_commands=(0x1c,))
            record_intro(native, audio=castle)
            castle_audio = [(age, command) for _, age, command in castle.cues]
            if not castle_audio or castle_audio[0][1] != 0x1c:
                raise ValueError("The original castle score was not captured.")
            tracks = pack_audio_tracks([storm, castle_audio])
            track_count = len(storm) + len(castle_audio)
    # Add an audio start at the existing script boundary without moving the
    # surrounding actor, dialogue, palette, or lightning instructions.
    start_audio = struct.pack("<BBH", APPLY_ROOM, START_AUDIO_TRACK, 0)
    if game == "ages":
        warp = struct.pack("<BHBH", PLAY, warp_beat + 1, TEXT, WARP_LINE)
        expected = start_audio + warp
        previous = ((warp, 1),)
    else:
        stop = struct.pack("<BBH", APPLY_ROOM, SOUND, 0xf0)
        prefix = struct.pack("<BHBH", PLAY, 4, WAIT, 1)
        palette = struct.pack("<BBH", APPLY_ROOM, PALETTE, 0)
        expected = prefix + stop + start_audio + palette
        previous = ((prefix + stop + palette, 1), (prefix + palette, 2))
    width, = struct.unpack_from("<H", payload, 12)
    program_start = 14 + width * 144 * 2
    search_begin, search_end = program_start + 1, program_start + 384
    if payload.find(expected, search_begin, search_end) < 0:
        for prior, added in previous:
            initial = payload.find(prior, search_begin, search_end)
            if initial >= 0:
                payload = (payload[:program_start] + bytes((payload[program_start] + added,))
                           + payload[search_begin:initial] + expected + payload[initial + len(prior):])
                break
        else:
            raise ValueError(f"{game}: expected timed audio anchor not found in the stage script.")
    if game == "seasons":
        bridge = struct.pack("<BBHBH", APPLY_ROOM, FADE, 32, WAIT, 32)
        castle_start = struct.pack("<BBHB", APPLY_ROOM, START_AUDIO_TRACK, 1, PLAY)
        end = payload.find(bridge, search_begin, search_end)
        if end < 0:
            raise ValueError("The original stage pack has no fade before the castle entrance.")
        end += len(bridge)
        if payload[end:end+len(castle_start)] != castle_start:
            if payload[end] != PLAY:
                raise ValueError("Expected the castle exterior after the camp fade.")
            payload = (payload[:program_start] + bytes((payload[program_start] + 1,))
                       + payload[search_begin:end] + castle_start[:-1] + payload[end:])
    save(path, pack[:6] + zlib.compress(payload + pack_stage_audio(cues) + tracks, 9))
    print(f"{game}: updated {len(cues) + track_count} timed audio cues; kept existing artwork and text.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("assets", type=Path)
    parser.add_argument("--gambatte", type=Path, required=True)
    args = parser.parse_args()
    update(args.game, args.rom, args.assets, args.gambatte)
