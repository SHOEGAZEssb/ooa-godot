"""Compile the native Ages meadow approach and illustration for the shared scene runner."""
import argparse
import hashlib
from pathlib import Path
import struct
import zlib

from capture_opening_story import store_dialogue, store
from capture_modal_cast import pack_modal_cast
from capture_opening_conclusion import INTRO_DONE, HOLD_CURRENT_FIELD_STAGE, capture_ages_conclusion, field_text_command
from capture_story_panorama import capture_nayru
from capture_meadow_conflict import CAST, LINES, capture_conflict, pack_beat, record_frame, separate_warp_audio
from capture_meadow_cutaways import capture_cutaways
from capture_stage_background import pack_backdrop
from capture_tileset_animation import capture_group, pattern_plane, phase_at_landing
from native_lookup import NativeLookup, PINS
from capture_selector_audio import NativeAudioCapture
from capture_stage_audio import APPLY_ROOM, START_AUDIO_TRACK, StageAudioTrace, pack_audio_tracks, pack_stage_audio


# Ralph's ponytail is a third OBJ at tile base + $1c; it can extend upward as he hops.
# INTERAC_FLOATING_IMAGE supplies the real drifting note after the illustration.
RETURN_CAST = tuple((anchor, kind, x, y, 64 if kind == 0x37 else size)
                    for anchor, kind, x, y, size in CAST) + ((0xfffb, 0xa0, 108, 15, 24),)


RELEASE_FOLLOWER = 25
RELOAD_BACKGROUND_ANIMATION = 27


def meadow_animation_delay(rom, view):
    """Match the first ordinary flower cycle after the meadow reloads."""
    group, loop, frames, base = capture_group("ages", rom, (0, 0, 0x39))
    # CGB bank 1 signed background tiles $8a/$8b are the meadow flowers.
    tiles = (266, 267)
    if group != 0 or not set(tiles).issubset(set().union(*frames)):
        raise ValueError("Unexpected meadow tile animation group.")
    for age in range(len(view) - 59):
        try:
            phase = phase_at_landing(loop, frames, base, view[age:age + 60], tiles=tiles)
        except ValueError:
            continue
        if phase == 0:
            print(f"Ages: the returning meadow restarts flower animation at update {age}.")
            return age
    raise ValueError("The original meadow did not publish its reload animation phase.")


def compile_performance(rom, panorama, approach, conflict, conclusion, room_flags, conflict_audio, conclusion_audio, field_text, text_actors, reload_delay):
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
    approach_beats, approach_audio = approach
    program = [command(2, 120), command(3, int.from_bytes(lead[2:4], "big")),
               command(2, 30), command(19, 0), command(19, 1),
               struct.pack("<BBH", APPLY_ROOM, RELEASE_FOLLOWER, 0), command(19, 2), command(3, 0x2a00)]
    warp_beat, audio_track, conflict_audio = separate_warp_audio(conflict, conflict_audio)
    stage_audio = approach_audio + [(beat + 1, age, sound) for beat, age, sound in conflict_audio]
    beats, palettes, lightning, tile = conflict
    for index, beat in enumerate(beats, start=3):
        if beat.launch:
            program.append(struct.pack("<BBH", 15, 15, 0))
        if index - 2 == warp_beat:
            program.append(struct.pack("<BBH", APPLY_ROOM, START_AUDIO_TRACK, 0))
        program.append(command(19, index))
        if beat.line:
            program.append(command(3, beat.line))
    tracks = [audio_track]
    stages = [cast for cast, _ in conclusion]
    extra_stages = tuple(field_text)
    extra_actors = [field_text[line][1] for line in extra_stages]
    stage_start = 3 + len(beats) + len(stages) + len(extra_actors)
    for index, ((_, line), cues) in enumerate(zip(conclusion, conclusion_audio, strict=True)):
        if cues:
            program.append(struct.pack("<BBH", APPLY_ROOM, START_AUDIO_TRACK, len(tracks)))
            tracks.append(cues)
        if line == 0x2a02:
            program.append(struct.pack("<BBH", APPLY_ROOM, RELOAD_BACKGROUND_ANIMATION, reload_delay))
        program.append(command(19, stage_start + index))
        if line == 0x001c:
            # giveitem TREASURE_SWORD, $00 in the unlinked native Impa script.
            # The live ROM confirms level 1 on B, before the item text closes.
            program.append(struct.pack("<BBH", 15, 21, 0x0501))
        if line is not None:
            # All native conclusion text opens in the field below its HUD.
            # Only the equipment handoff animates a separate opening beat.
            backdrop = len(stages) + extra_stages.index(line) if line in field_text else HOLD_CURRENT_FIELD_STAGE
            program.extend(field_text_command(line, backdrop))
    program.extend((struct.pack("<BBH", 15, 14, 3), struct.pack("<BBH", 15, 6, room_flags),
                    struct.pack("<BBH", 15, 10, INTRO_DONE), b"\x04"))
    header = struct.pack("<8B3H", 0, 0x39, rom[0x32731], scene_start, full_color, first_scroll, pan[53] + 1,
                         fade, hold, skip, width)
    sections = bytes((len(approach_beats) + len(beats) + len(stages) + len(extra_actors),))
    for beat in approach_beats:
        sections += struct.pack("<HB", beat.duration, len(beat.actors)) + b"".join(beat.actors) + b"\0"
    for beat in beats:
        sections += (struct.pack("<HB", beat.duration, len(beat.actors)) + b"".join(beat.actors) + b"\1" +
                     b"".join(struct.pack("<H", palettes.index(frame)) for frame in beat.palettes))
    for duration, *cast in [*stages, *extra_actors]:
        sections += struct.pack("<HB", duration, len(cast)) + b"".join(cast) + b"\0"
    sections += b"\x01" + struct.pack("<BBBb", *lightning) + b"\x01" + bytes(tile)
    sections += struct.pack("<H", len(palettes)) + b"".join(palettes)
    backdrop_count = len(stages) + len(extra_actors)
    sections += bytes((backdrop_count, *(3 + len(beats) + index for index in range(backdrop_count))))
    sections += bytes((1, bear[8], 0, 0x100 - bear[8], bear[14]))
    # Native cutscene 6 queues its transition cue at update 1, before the illustration is loaded.
    cue = b"ORPS" + bytes((1, 0x55))
    # Cutscene 6 shows the room for two updates, blanks the LCD, then loads the illustration.
    room_fade = bytes((0, 0, *([31] * (scene_start - 2))))
    # The LCD is still blank for 17 updates after the illustration's exit fade.
    room_reload = bytes((17,))
    compiled = header + pixels + room_fade + room_reload + bytes((len(program),)) + b"".join(program) + sections + cue + pack_stage_audio(stage_audio) + pack_audio_tracks(tracks) + pack_modal_cast(text_actors)
    return b"ORCP\x0b\x01" + zlib.compress(compiled, 9)



def capture_approach(replay, *, include_audio=False, split_release=False):
    rows = []
    follower = []
    audio = None

    def observe(native, ram):
        nonlocal audio
        active = ram[0x2ef] == 6 and ram[0xc03] == 4 and not ram[0xba0]
        if include_audio:
            if audio is None:
                audio = StageAudioTrace(native, "ages")
            audio.frame(ram, 0 if active else None, len(rows))
        if active:
            follower.append(bool(ram[0xce8]))
            rows.append(record_frame(native, ram, cast=RETURN_CAST, base_obj_palette=ram[0x4ab] == 7,
                                     extra_tiles={0x37: (0x1c,)}))

    panorama = capture_nayru(replay, observe)
    for _ in range(110):
        ram = replay.memory()
        if ram[0xba0]:
            assert int.from_bytes(ram[0xba2:0xba4], "little") == 0x2a00 + 0x400
            break
        observe(replay, ram)
        replay.tick()
    beat = pack_beat(rows, cast=RETURN_CAST)
    assert beat.duration == 101
    motion = b"".join(struct.pack("<HHHH", *cast[0][:2], *cast[1][:2]) for cast, _ in rows)
    print(f"Ages: {beat.duration} post-song updates for {len(beat.actors)} actors; "
          f"Link/Impa SHA-256={hashlib.sha256(motion).hexdigest()}.")
    cues = audio.cues if audio else []
    if include_audio:
        if cues != [(0, 48, 0x53)]:
            raise ValueError("The original post-song jump cue changed.")
        print(f"Ages: original post-song sound cues {cues}.")
    if not split_release:
        return panorama, beat.actors, cues
    # The scene actor keeps its original pose after the gameplay trail is released.
    release = follower.index(False)
    if release != 15 or any(follower[release:]):
        raise ValueError(f"Unexpected native meadow follower departure at update {release}.")
    before = pack_beat(rows[:release], cast=RETURN_CAST)
    after = pack_beat(rows[release:], cast=RETURN_CAST)
    cues = [(0, age, sound) if age < release else (1, age - release, sound) for _, age, sound in cues]
    return panorama, (before, after), cues


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("rom", type=Path)
    parser.add_argument("assets", type=Path)
    parser.add_argument("--gambatte", type=Path, required=True)
    parser.add_argument("--scene-only", action="store_true", help="Refresh ORCP and its scene-specific text audio against existing artwork and dialogue packs.")
    args = parser.parse_args()
    rom = args.rom.read_bytes()
    if hashlib.md5(rom, usedforsecurity=False).hexdigest() != PINS["ages"]:
        raise ValueError("The ROM does not match the pinned Ages build.")
    args.assets.mkdir(parents=True, exist_ok=True)
    with NativeAudioCapture(args.gambatte, args.rom) as replay:
        panorama, approach, approach_audio = capture_approach(replay, include_audio=True, split_release=True)
        meadow_text_actors = {}
        conflict, conflict_audio = capture_conflict(replay, include_audio=True, modal_actors=meadow_text_actors)
        cuts, stage_casts = capture_cutaways(replay)
        meadow_view = []
        def observe_meadow(age, art):
            if age < 110:
                meadow_view.append(pattern_plane(art.vram))
        end, room_flags, ending_audio, text_audio, field_text, text_actors = capture_ages_conclusion(
            replay, include_audio=True, include_field_text=True, observe=observe_meadow)
    reload_delay = meadow_animation_delay(args.rom, meadow_view)
    texts = [(line, 48) for line in (0x2a00, *LINES)] + [(line, y) for _, _, line, y in end if line is not None]
    for line, y in texts:
        if not args.scene_only or line in text_audio:
            store_dialogue("ages", args.rom, args.assets, f"ages-text-{line:04x}", line, y,
                           timed_input=line in (0x2a00, 0x1d00, 0x2a22), scene_audio=text_audio.get(line, ()))
    conclusion = [(cast, None) for cast in stage_casts] + [(cast, line) for _, cast, line, _ in end]
    store(args.assets, "ages.orcp", compile_performance(rom, panorama, (approach, approach_audio), conflict, conclusion, room_flags, conflict_audio,
        [[] for _ in stage_casts] + ending_audio, field_text, meadow_text_actors | text_actors, reload_delay))
    if not args.scene_only:
        for index, cut in enumerate([*cuts, *(cut for cut, _, _, _ in end)]):
            store(args.assets, f"ages-stage-0039-{index:02x}.orsb", pack_backdrop(*cut))

    last = len(cuts) + len(end)
    for index, (track, _) in enumerate(field_text.values(), start=last):
        store(args.assets, f"ages-stage-0039-{index:02x}.orsb", pack_backdrop(*track))
