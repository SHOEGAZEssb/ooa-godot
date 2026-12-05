"""Compile the native Ages meadow approach and illustration for the shared scene runner."""
import argparse
import hashlib
from pathlib import Path
import struct
import zlib

from capture_opening_story import store_dialogue, store
from capture_opening_conclusion import INTRO_DONE, capture_ages_conclusion
from capture_story_panorama import capture_nayru
from capture_meadow_conflict import LINES, capture_conflict, separate_warp_audio
from capture_meadow_cutaways import capture_cutaways
from capture_stage_background import pack_backdrop
from native_lookup import NativeLookup, PINS
from capture_scene_motion import KEEP_ANIMATION, UNKNOWN_OAM_ORDER, frame_at, move_clip, oam_order, sprite_pixels, timed_clip
from capture_selector_audio import NativeAudioCapture
from capture_stage_audio import APPLY_ROOM, START_AUDIO_TRACK, StageAudioTrace, pack_audio_tracks, pack_stage_audio


def compile_performance(rom, panorama, actors, conflict, conclusion, room_flags, stage_audio):
    # Object $5d/00's approach gate, its last dialogue script, and the
    # panorama handler's original hold/skip length and scroll divider.
    bear = rom[0x26de6:0x26e01]
    lead = rom[0x32750:0x3275a]
    setup = rom[0xe359:0xe397]
    pan = rom[0xe3aa:0xe3e0]
    if (bear[:16] != bytes.fromhex("cd5225210dd07efe60d82e0b7efe3ed0") or
            lead != bytes.fromhex("fa985706f69104cc0600") or
            setup[38:50] != bytes.fromhex("21b3cb365823360221b6cb36") or
            pan[25:28] != bytes.fromhex("01f000") or
            pan[49:54] != bytes.fromhex("fa00cce607")):
        raise ValueError("Unexpected native Ages singing cue source.")
    scene_start, full_color, first_scroll, fade = 12, 22, 4, 10  # Real first frame/scroll trace.
    hold = setup[42] | setup[45] << 8
    skip = int.from_bytes(pan[26:28], "little")
    width, height = struct.unpack_from("<HH", panorama, 5)
    assert (width, height) == (200, 144)
    pixels = zlib.decompress(panorama[9:])
    command = lambda op, operand: struct.pack("<BH", op, operand)
    program = [command(2, 120), command(3, int.from_bytes(lead[2:4], "big")),
               command(2, 30), command(19, 0), command(19, 1), command(3, 0x2a00)]
    warp_beat, audio_track, stage_audio = separate_warp_audio(conflict, stage_audio)
    beats, palettes, lightning, tile = conflict
    for index, beat in enumerate(beats, start=2):
        if beat.launch:
            program.append(struct.pack("<BBH", 15, 15, 0))
        if index - 1 == warp_beat:
            program.append(struct.pack("<BBH", APPLY_ROOM, START_AUDIO_TRACK, 0))
        program.append(command(19, index))
        if beat.line:
            program.append(command(3, beat.line))
    stages = [cast for cast, _ in conclusion]
    for index, (_, line) in enumerate(conclusion):
        program.append(command(19, 2 + len(beats) + len(stages) + index))
        if line == 0x001c:
            # giveitem TREASURE_SWORD, $00 in the unlinked native Impa script.
            # The live ROM confirms level 1 on B, before the item text closes.
            program.append(struct.pack("<BBH", 15, 21, 0x0501))
        if line is not None:
            program.append(command(3, line))
    program.extend((struct.pack("<BBH", 15, 14, 3), struct.pack("<BBH", 15, 6, room_flags),
                    struct.pack("<BBH", 15, 10, INTRO_DONE), b"\x04"))
    header = struct.pack("<8B3H", 0, 0x39, rom[0x32731], scene_start, full_color, first_scroll, pan[53] + 1,
                         fade, hold, skip, width)
    sections = bytes((1 + len(beats) + len(stages),)) + struct.pack("<HB", 101, len(actors)) + b"".join(actors) + b"\0"
    for beat in beats:
        sections += (struct.pack("<HB", beat.duration, len(beat.actors)) + b"".join(beat.actors) + b"\1" +
                     b"".join(struct.pack("<H", palettes.index(frame)) for frame in beat.palettes))
    for duration, *cast in stages:
        sections += struct.pack("<HB", duration, len(cast)) + b"".join(cast) + b"\0"
    sections += b"\x01" + struct.pack("<BBBb", *lightning) + b"\x01" + bytes(tile)
    sections += struct.pack("<H", len(palettes)) + b"".join(palettes)
    sections += bytes((len(stages), *(2 + len(beats) + index for index in range(len(stages)))))
    sections += bytes((1, bear[8], 0, 0x100 - bear[8], bear[14]))
    # Native cutscene 6 queues its transition cue at update 1, before the illustration is loaded.
    cue = b"ORPS" + bytes((1, 0x55))
    # Cutscene 6 shows the room for two updates, blanks the LCD, then loads the illustration.
    room_fade = bytes((0, 0, *([31] * (scene_start - 2))))
    # The LCD is still blank for 17 updates after the illustration's exit fade.
    room_reload = bytes((17,))
    compiled = header + pixels + room_fade + room_reload + bytes((len(program),)) + b"".join(program) + sections + cue + pack_stage_audio(stage_audio) + pack_audio_tracks([audio_track])
    return b"ORCP\x0b\x01" + zlib.compress(compiled, 9)



def capture_approach(replay, *, include_audio=False):
    poses, paths = [[], []], [[], []]
    audio = None

    def observe(native, ram):
        nonlocal audio
        active = ram[0x2ef] == 6 and ram[0xc03] == 4 and not ram[0xba0]
        if include_audio:
            if audio is None:
                audio = StageAudioTrace(native, "ages")
            audio.frame(ram, 0 if active else None, len(paths[0]))
        if not active:
            return
        impa, = (i for i in range(0x1240, 0x1f41, 0x100) if ram[i] and ram[i + 1:i + 3] == b"\x31\x00")
        parts = native.state_sections("hram", "vram", "objp")
        if ram[0x4ab] == 7:
            # The renderer applies the room's white fade to all layers together.
            # Import the base OBJ palette, not the already brightened PPU output.
            parts["objp"] = ram[0x2ec0:0x2f00]
        oam = tuple(struct.iter_unpack("4B", parts["hram"][:160]))
        for role, slot in enumerate((0x1000, impa)):
            x, y, visible = frame_at(ram, slot)
            pose, order = KEEP_ANIMATION, UNKNOWN_OAM_ORDER
            if visible:
                px, py = x >> 8, y >> 8
                base = ram[slot + 0x1d] & 0xfe
                near = [entry for entry in oam if 0 < entry[0] < 160 and base <= entry[2] < base + 16
                        and abs(entry[1] - px - 8) <= 12 and abs(entry[0] - py - 24) <= 12]
                pixels = sprite_pixels(parts, near, px, py, 24)
                visible = any(pixels[3::4])
                if visible:
                    if pixels not in poses[role]:
                        poses[role].append(pixels)
                    pose = poses[role].index(pixels)
                    order = oam_order(oam, near)
            paths[role].append((x, y, visible, pose, order))

    panorama = capture_nayru(replay, observe)
    for _ in range(110):
        ram = replay.memory()
        if ram[0xba0]:
            assert int.from_bytes(ram[0xba2:0xba4], "little") == 0x2a00 + 0x400
            break
        observe(replay, ram)
        replay.tick()
    assert len(paths[0]) == len(paths[1]) == 101
    motion = b"".join(struct.pack("<HHHH", *link[:2], *impa[:2]) for link, impa in zip(*paths))
    print(f"Ages: 101 post-song actor updates, SHA-256={hashlib.sha256(motion).hexdigest()}.")
    actors = [move_clip(timed_clip(anchor, x, y, poses[role]), paths[role])
              for role, (anchor, x, y) in enumerate(((0xffff, 96, 56), (0xfffd, 80, 56)))]
    cues = audio.cues if audio else []
    if include_audio:
        if cues != [(0, 48, 0x53)]:
            raise ValueError("The original post-song jump cue changed.")
        print(f"Ages: original post-song sound cues {cues}.")
    return panorama, actors, cues


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("rom", type=Path)
    parser.add_argument("assets", type=Path)
    parser.add_argument("--gambatte", type=Path, required=True)
    args = parser.parse_args()
    rom = args.rom.read_bytes()
    if hashlib.md5(rom, usedforsecurity=False).hexdigest() != PINS["ages"]:
        raise ValueError("The ROM does not match the pinned Ages build.")
    args.assets.mkdir(parents=True, exist_ok=True)
    with NativeAudioCapture(args.gambatte, args.rom) as replay:
        panorama, actors, approach_audio = capture_approach(replay, include_audio=True)
        conflict, conflict_audio = capture_conflict(replay, include_audio=True)
        cuts, stage_casts = capture_cutaways(replay)
        end, room_flags = capture_ages_conclusion(replay)
    texts = [(line, 48) for line in (0x2a00, *LINES)] + [(line, y) for _, _, line, y in end if line is not None]
    for line, y in texts:
        store_dialogue("ages", args.rom, args.assets, f"ages-text-{line:04x}", line, y,
                       timed_input=line in (0x2a00, 0x1d00, 0x2a22))
    conclusion = [(cast, None) for cast in stage_casts] + [(cast, line) for _, cast, line, _ in end]
    store(args.assets, "ages.orcp", compile_performance(rom, panorama, actors, conflict, conclusion, room_flags, approach_audio + conflict_audio))
    for index, cut in enumerate([*cuts, *(cut for cut, _, _, _ in end)]):
        store(args.assets, f"ages-stage-0039-{index:02x}.orsb", pack_backdrop(*cut))
