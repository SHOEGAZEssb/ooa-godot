"""Compile a pinned ROM's camp scene into the shared room-program format."""
import argparse
import hashlib
from pathlib import Path
import struct
import zlib

from capture_opening_story import camp_dialogue_sources, store_dialogue, store
from capture_modal_cast import capture_actor, pack_modal_cast
from capture_room_load_patch import isolated_actor_sprite, overworld_load
from capture_story_panorama import capture_dance
from capture_scene_motion import KEEP_ANIMATION, UNKNOWN_OAM_ORDER, StageCast, frame_at, matching_object_oam, move_clip, oam_order, pack_actor_samples, sprite_pixels, timed_clip
from capture_onox_backdrops import record_crystal_reveal, record_gems, record_intro, store_backdrops
from capture_temple_collapse import record_temple_collapse
from capture_stage_background import StageBackground, pack_backdrop
from capture_opening_conclusion import INTRO_DONE, capture_seasons_conclusion, field_text_command
from native_lookup import NativeLookup, PINS
from capture_selector_audio import NativeAudioCapture
from capture_stage_audio import START_AUDIO_TRACK, StageAudioTrace, pack_audio_tracks, pack_stage_audio
from trace_camp_conversations import at_gate

WAIT, TEXT, END, APPLY_ROOM, TRIGGER, PLAY = 2, 3, 4, 15, 16, 19
PLACE, FACE, LIGHTNING, PALETTE, POSE, ANIMATE, FADE, ENTER = range(13, 21)
ROOM_FLAGS, STORY_FLAG, SEASON, SOUND = 6, 10, 22, 2
SCATTER_START_BEAT = 5
STORM_DIALOGUE = 0x0c08


def scene_source(rom):
    # Link's native special-object script coordinates Din via relatedObj2.
    body = rom[0x1af4c:0x1afc7]
    assert body[:11].hex() == "fad0cfb7c0cdaa232e0636"
    assert body[12:15].hex() == "2e0b3e" and body[18] == body[26] == body[30] == 0x3e
    assert body[33:37].hex() == "1e08af12" and body[37] == body[42] == 0x3e
    assert body[47:52].hex() == "cd91232007" and body[52] == 0x36
    assert body[65:70].hex() == "cd9123c036" and body[71] == body[76] == 0x3e
    assert body[93] == 0x01 and body[115] == 0x36
    return (body[19], body[15], body[31], body[27], body[11], body[53], body[70],
            int.from_bytes(body[94:96], "little"), body[89], body[116])


def held_actor_pose(replay, anchor, x, y, tile_base):
    """Read the actual OAM pair and tile bank the current native scene displays."""
    parts = replay.state_sections("hram", "vram", "objp")
    oam, vram, palettes = parts["hram"][:160], parts["vram"], parts["objp"]
    expected = {(y + 24, x, tile_base), (y + 24, x + 8, tile_base + 2)}
    sprites = [entry for entry in struct.iter_unpack("4B", oam) if entry[:3] in expected]
    if {entry[:3] for entry in sprites} != expected or len(sprites) != 2:
        raise ValueError(f"Native actor pose has unexpected OAM at {x},{y}: {sprites!r}.")
    rgba = sprite_pixels(parts, sprites, x, y, 24)
    if sum(value == 255 for value in rgba[3::4]) < 40:
        raise ValueError("The native held pose is missing its actor.")
    return struct.pack("<HBBBBB", anchor, x, y, 0, 1, 1) + rgba


def dance_cast_observer(before_text, after_text):
    """Retain the camp's delivered OAM before and after the first dance textbox."""
    previous = None
    opened = closed = finished = False

    def observe(native, ram):
        nonlocal previous, opened, closed, finished
        if finished:
            return
        if ram[0xc03] != 4:
            finished = closed
            previous = ram
            return
        if ram[0xba0]:
            previous = ram
            if not opened:
                assert int.from_bytes(ram[0xba2:0xba4], "little") == 0x0c17 + 0x400
                opened = True
            return
        if opened and not closed:
            # The close update still belongs to the textbox. Playback starts one update later.
            previous = ram
            closed = True
            return
        if ram[0x100d] != 80 or ram[0x100b] != 48:
            previous = ram
            return

        track = after_text if closed else before_text
        # The juggler's object is removed at the handoff to the storm.
        absent = {5: track[-1][5][:2]} if closed and track else {}
        track.append(delivered_camp_cast(native, ram, previous, absent))
        previous = ram

    return observe


def delivered_camp_cast(native, ram, previous, absent):
    """Match the troupe and player to the exact OAM delivered by the native scene."""
    slots = {ram[i + 2]: i for i in range(0x1240, 0x1f41, 0x100) if ram[i] and ram[i + 1] == 0x4e}
    slots[7] = 0x1000
    sections = native.state_sections("hram", "vram", "objp")
    if ram[0x4ab] == 7:
        sections["objp"] = ram[0x2ec0:0x2f00]
    oam = tuple(struct.iter_unpack("4B", sections["hram"][:160]))
    poses = []
    for role in range(8):
        if role not in slots:
            if role not in absent:
                raise ValueError(f"Native camp cast is missing role {role}.")
            x, y = absent[role]
            poses.append((x, y, None, UNKNOWN_OAM_ORDER))
            continue
        slot = slots[role]
        x, y, _ = frame_at(ram, slot)
        size = 48 if role == 6 else 32
        selected = matching_object_oam(native.data, ram, previous, slot, oam, 0x12)
        pixels = sprite_pixels(sections, selected, x >> 8, y >> 8, size)
        poses.append((x, y, pixels if any(pixels[3::4]) else None, oam_order(oam, selected)))
    return poses


def pack_camp_cast(rows, anchors):
    actors = []
    for role, anchor in enumerate(anchors):
        size = 48 if role == 6 else 32
        x, y = rows[0][role][:2]
        actors.append(pack_actor_samples(anchor, x >> 8, y >> 8, size, (row[role] for row in rows)))
    return len(rows), *actors


def capture_storm_tiles(replay, *, include_audio=False, observe=None):
    # The scene's four cue bits restore the unobstructed native metatiles.
    # Run the actual event to obtain their resulting collision and tile values.
    data = replay.data
    lists = []
    observed = 0
    palettes = []
    fading = False
    launches, first_visible = {}, {}
    actors = None
    audio = StageAudioTrace(replay, "seasons") if include_audio else None
    storm_start = None
    for bit in range(4):
        offset = 0xf54f + bit * 2
        pointer = int.from_bytes(data[offset:offset + 2], "little") + 0x8000
        lists.append(data[pointer + 1:pointer + 1 + data[pointer]])
    for update in range(650, 3100):
        ram = replay.memory()
        if observe is not None:
            observe(replay, ram)
        if ram[0xc03] == 5 and storm_start is None:
            storm_start = update
        if audio is not None:
            during_storm = ram[0xc03] == 5 and storm_start is not None
            audio.frame(ram, 0 if during_storm else None, update - storm_start if during_storm else 0)
        if ram[0xc03] == 5:
            if ram[0xfd0] == 3 and actors is None:
                lx, ly, dx, dy, *_ = scene_source(replay.data)
                actors = (held_actor_pose(replay, 0xffff, lx, ly, 0x70),
                          held_actor_pose(replay, 0x4810, dx, dy, 0x00))
            for slot in range(0x10c0, 0x1fc1, 0x100):
                if ram[slot] and ram[slot + 1] == 0x27:
                    strike = tuple(ram[slot + field] for field in (13, 11, 3))
                    launches.setdefault(strike, update)
                    if ram[slot + 0x1a]:
                        first_visible.setdefault(strike, update)
            observed |= ram[0xfd2] & 15
            if ram[0x4ab] == 8 or fading:
                fading = ram[0x4ab] == 8
                colors = replay.state_sections("bgp")["bgp"]
                assert len(colors) == 64
                palettes.append(colors)
        if ram[0xc03] == 6:
            assert observed == 15 and len(palettes) == 33 and actors is not None
            assert all(palette[:16] == palettes[0][:16] for palette in palettes)
            tiles = [(1 << bit, cell, ram[0xf00 + cell], ram[0xe00 + cell])
                     for bit, cells in enumerate(lists) for cell in cells]
            delays = {strike: 2 - (first_visible[strike] - launch) for strike, launch in launches.items()}
            assert list(delays.values()) == [-1] + [1] * 9
            ordinary = tiles, palettes, delays, actors
            return ordinary if audio is None else (*ordinary, [(age, command) for _, age, command in audio.cues])
        replay.tick(*(("a",) if at_gate(ram) and update % 8 == 0 else ()))
    raise RuntimeError("The original camp did not apply its storm tile changes.")


def capture_scatter(replay, *, include_audio=False, modal_actors=None, storm_absent=None):
    # Each beat begins after a native text box closes. Retain the native actors'
    # fractional coordinates and visible OAM, but not a frame of the room itself.
    phases = {8: 0, 9: 0, 11: 1, 13: 2, 14: 2, 15: 2}
    rows = [[[] for _ in range(9)] for _ in range(3)]
    frames = {6: [], 7: [], 8: []}
    prior = [(0, 0, False)] * 9
    current_text = None
    storm_reply = previous = None
    audio = StageAudioTrace(replay, "seasons", score_commands=(0x21,)) if include_audio else None
    for tick in range(4000):
        ram = replay.memory()
        if ram[0x2ef] == 7:
            break
        if storm_absent is not None and storm_reply is None and ram[0xc03] == 7 and ram[0xba0]:
            assert int.from_bytes(ram[0xba2:0xba4], "little") == STORM_DIALOGUE + 0x400
            storm_reply = delivered_camp_cast(replay, ram, previous, storm_absent)
        phase = phases.get(ram[0xc03]) if ram[0x2ef] == 6 else None
        if modal_actors is not None:
            current_text = capture_camp_modal_actor(replay, ram, current_text, modal_actors)
        if audio is not None:
            audio.frame(ram, phase, len(rows[phase][8]) if phase is not None else 0)
        if phase is not None:
            slots = {ram[i + 2]: i for i in range(0x1240, 0x1f41, 0x100) if ram[i] and ram[i + 1] == 0x4e}
            slots[8] = 0x1000
            sections = replay.state_sections("hram", "vram", "objp")
            oam = tuple(struct.iter_unpack("4B", sections["hram"][:160]))
            for role in range(9):
                slot = slots.get(role)
                if slot is None:
                    x, y, _ = prior[role]
                    visible = False
                else:
                    x, y, visible = frame_at(ram, slot)
                pose, order = KEEP_ANIMATION, UNKNOWN_OAM_ORDER
                if visible and role not in frames:
                    px, py = x >> 8, y >> 8
                    base = ram[slot + 0x1d]
                    sprites = [entry for entry in oam if entry[0] and base <= entry[2] < base + 16
                               and abs(entry[1] - px - 8) <= 12 and abs(entry[0] - py - 24) <= 12]
                    order = oam_order(oam, sprites)
                if role in frames and visible:
                    if role == 6:
                        # Din switches from the post-dance body tiles to a
                        # turned pose with a separate ponytail OBJ.
                        size = 32
                        accepts = lambda tile, attr: tile < 0x40 and attr & 7 == 2
                    else:
                        base, count, size = (0xd2, 5, 64) if role == 7 else (0x70, 2, 24)
                        accepts = lambda tile, attr: base <= tile < base + count * 2
                    px, py = x >> 8, y >> 8
                    selected = [entry for entry in oam if entry[0] and accepts(entry[2], entry[3])
                                and abs(entry[1] - px - 8) <= size // 2
                                and abs(entry[0] - py - 24) <= size // 2]
                    if role == 8 and len(selected) > count:
                        # Two player tiles can share a bank with neighboring
                        # actors. Keep the nearest source OAM per player tile.
                        selected = [min((entry for entry in selected if entry[2] == tile),
                                        key=lambda entry: (entry[0] - py - 24) ** 2 + (entry[1] - px - 4) ** 2,
                                        default=None) for tile in (base, base + 2)]
                        selected = [entry for entry in selected if entry is not None]
                    if selected:
                        pixels = sprite_pixels(sections, selected, px, py, size)
                        if pixels not in frames[role]:
                            frames[role].append(pixels)
                        pose = frames[role].index(pixels)
                        order = oam_order(oam, selected)
                    else:
                        visible = False
                rows[phase][role].append((x, y, visible, pose, order))
                prior[role] = (x, y, visible)
        previous = ram
        replay.tick(*(("a",) if at_gate(ram) and tick % 8 == 0 else ()))
    lengths = [len(stage[8]) for stage in rows]
    if lengths != [629, 134, 353]:
        raise ValueError(f"Native stage boundaries changed: {lengths}")
    print(f"Native camp scatter: fixed-point beats {lengths}, pose counts {[len(v) for v in frames.values()]}.")
    for number, stage in enumerate(rows):
        motion = b"".join(struct.pack("<HHBHHB", *link[:3], *wind[:3])
                          for link, wind in zip(stage[8], stage[7]))
        print(f"Native stage motion {number + 1} SHA-256: {hashlib.sha256(motion).hexdigest()}")
    cues = audio.cues if audio else []
    if include_audio:
        print(f"Seasons: original scatter sounds {cues}.")
    if storm_absent is not None and storm_reply is None:
        raise ValueError("The original camp did not publish its storm dialogue cast.")
    return rows, frames, cues, storm_reply



def capture_camp_modal_actor(replay, ram, current_text, actors):
    if not ram[0xba0]:
        return None
    if current_text is None:
        line = int.from_bytes(ram[0xba2:0xba4], "little") - 0x400
        if line not in (0x0c09, 0x0c14):
            return None
        current_text = line
        actors[line] = StageCast(((0xfffe, 24, 112, 64, 16),))
    slot = next((i for i in range(0x1240, 0x1f41, 0x100) if ram[i] and ram[i + 1:i + 3] == b"\x4e\x07"), None)
    actors[current_text].record(replay, ram, StageBackground.from_native(replay), {0: slot} if slot is not None else {})
    return current_text


def capture(native, rom, assets, panorama, dance_cast, resumed_cast, storm_tiles, palettes, phase_offsets, held_actors, storm_audio, scatter, castle_audio, backdrop_casts, resumption, modal_actors, *, scene_only=False):

    lx, ly, dx, dy, first, second, still, text, wait, again = scene_source(native.rom)
    _, (prerequisites, completion, _) = camp_dialogue_sources(native.rom)
    room, din_anchor = 0x98, 0x4810
    overworld_load(native, 0, room, 0, 0)
    for routine in ("loadCommonGraphics", "initializeRoomBoundaryAndLoadAnimations", "initializeRoom"):
        native.run(routine)
    native.write("wDisabledObjects", 0)
    native.run("updateInteractions")
    memory = native.memory
    authored = [[p for p in range(0xd240, 0xdf41, 0x100)
                 if memory[1, p] and bytes(memory[1, p + 1:p + 3]) == bytes((0x4e, role))]
                for role in range(7)]
    if not all(len(actors) == 1 for actors in authored):
        raise ValueError("The original scene did not admit its seven actors.")
    crowd = []
    for (actor,) in authored[:6]:
        x, y = memory[1, actor + 13], memory[1, actor + 11]
        crowd.append(timed_clip(x << 8 | y, x, y, [isolated_actor_sprite(native, actor, x, y)]))
    din, = authored[6]
    assert (memory[1, din + 13] << 8) | memory[1, din + 11] == din_anchor
    anchors = [int.from_bytes(clip[:2], "little") for clip in crowd] + [din_anchor, 0xffff]
    assert len(dance_cast) == first + second + still and len(resumed_cast) == wait + again
    tracks = [pack_camp_cast(dance_cast[:first], anchors),
              pack_camp_cast(dance_cast[first:first + second], anchors),
              pack_camp_cast(dance_cast[first + second:], anchors),
              pack_camp_cast(resumed_cast, anchors),
              (1, *(move_clip(clip) for clip in held_actors))]
    scatter_rows, native_poses, scatter_audio, storm_reply = scatter
    assert len(tracks) == SCATTER_START_BEAT
    audio = pack_stage_audio([(SCATTER_START_BEAT + beat, age, command) for beat, age, command in scatter_audio])
    actors = [*crowd, timed_clip(din_anchor, dx, dy, native_poses[6]),
              timed_clip(0xfffe, 24, 112, native_poses[7]), timed_clip(0xffff, lx, ly, native_poses[8])]
    sizes = {6: 32, 7: 64}
    tracks.extend((len(beat[8]), *(move_clip(clip, path, size=sizes.get(role, 24))
                                   for role, (clip, path) in enumerate(zip(actors, beat))))
                  for beat in scatter_rows)
    storm_reply_beat = len(tracks)
    tracks.append(pack_camp_cast([storm_reply], anchors))
    backdrop_beats = []
    for beat in (*backdrop_casts, *(cast for _, cast in resumption[-1].values())):
        if beat:
            tracks.append(beat)
        backdrop_beats.append(len(tracks) if beat else 0)

    def stage(index):
        return short(PLAY, len(tracks) + index + 1)
    short = lambda op, operand: struct.pack("<BH", op, operand)
    effect = lambda name, value: struct.pack("<BBH", APPLY_ROOM, name, value)
    storm = native.rom[0xf4d1:0xf4fa]
    assert len(storm) == 41 and storm[-1] == 255 and sum(storm[:-1:4]) == 340
    strikes = [tuple(storm[i:i + 4]) for i in range(0, len(storm) - 1, 4)]
    commands = [
        short(TRIGGER, prerequisites | completion), short(PLAY, 0), short(WAIT, 14),
        effect(PLACE, lx << 8 | ly), effect(FACE, 0), short(PLAY, 1),
        short(PLAY, 2), short(PLAY, 3), *field_text_command(text), short(PLAY, 4),
        effect(SOUND, 0xf0), effect(START_AUDIO_TRACK, 0), effect(PALETTE, 0),
    ]
    for index, (hold, _, _, _) in enumerate(strikes):
        commands.append(effect(LIGHTNING, index))
        if index == 0:
            # After the background fade the original holds the actual OAM
            # pose on both actors through the first thunder dialogue.
            commands += [effect(ANIMATE, 0), short(WAIT, 33), effect(POSE, 4), short(WAIT, hold - 1)]
        else:
            commands.append(short(WAIT, hold + (60 if index == len(strikes) - 1 else 0)))
    # Native camp text opens under the active 16-pixel HUD even after the tint changes.
    commands += [effect(POSE, storm_reply_beat), *field_text_command(STORM_DIALOGUE), effect(LIGHTNING, len(strikes)),
                 short(PLAY, 6), *field_text_command(0x0c09), short(PLAY, 7), *field_text_command(0x0c14),
                 short(PLAY, 8), effect(FADE, 32), short(WAIT, 32),
                 effect(START_AUDIO_TRACK, 1), stage(0), stage(1), short(TEXT, 0x1e00)]
    for line in (0x1e02, 0x1e03, 0x1e04):
        commands += [short(WAIT, 10), short(TEXT, line)]
    commands.extend((stage(2), short(TEXT, 0x1e05), stage(3), stage(4), short(TEXT, 0x1e06),
                     stage(5), stage(6), short(TEXT, 0x1e04), stage(7)))
    delay, (room_address, position, facing), conclusion, (camp_flags, room_flags, season), conclusion_audio, field_text = resumption
    audio_tracks = [storm_audio, castle_audio]

    def start_audio(cues):
        if cues:
            commands.append(effect(START_AUDIO_TRACK, len(audio_tracks)))
            audio_tracks.append(cues)

    start_audio(conclusion_audio[0])
    commands += [short(WAIT, delay), effect(ROOM_FLAGS, camp_flags), effect(SEASON, season),
                 effect(PLACE, position), effect(FACE, facing), effect(ENTER, room_address)]
    for index, ((_, _, line, _), cues) in enumerate(zip(conclusion, conclusion_audio[1:], strict=True)):
        start_audio(cues)
        commands.append(stage(8 + index))
        if line is not None:
            commands.extend(field_text_command(line, len(backdrop_casts) + tuple(field_text).index(line)))
    commands += [effect(FACE, 3), effect(ROOM_FLAGS, room_flags), effect(STORY_FLAG, INTRO_DONE), bytes((END,))]
    content = bytes((len(commands),)) + b"".join(commands) + bytes((len(tracks),))
    for duration, *actors in tracks:
        content += struct.pack("<HB", duration, len(actors)) + b"".join(actors) + b"\0"
    content += bytes((len(strikes) + 1,)) + b"".join(struct.pack("<BBBb", x, y, cue, phase_offsets[x, y, cue])
                                                     for _, cue, y, x in strikes)
    # The post-text strike supplies the source trigger for the next beat.
    cue, y, x = native.rom[0xf4fa:0xf4fd]
    assert cue == 0x10
    content += struct.pack("<BBBb", x, y, cue, 0)
    content += bytes((len(storm_tiles),)) + b"".join(bytes(tile) for tile in storm_tiles)
    content += struct.pack("<H", len(palettes)) + b"".join(palettes)
    content += bytes((len(backdrop_beats), *backdrop_beats, 0))  # no approach bounds
    magic, version, width, height = struct.unpack_from("<4sBHH", panorama)
    assert (magic, version, width, height) == (b"ORPN", 1, 200, 144)
    pixels = zlib.decompress(panorama[9:])
    setup, player, step = native.rom[0xf348:0xf386], native.rom[0xf428:0xf458], native.rom[0xf458:0xf46a]
    assert setup[38:41] == b"\x21\xb3\xcb" and player[30:37] == bytes.fromhex("d0fa82c4e601c8")
    assert step[:5] == bytes.fromhex("fa00cce607")
    hold = setup[42] | setup[45] << 8
    skip = int.from_bytes(player[25:27], "little")
    scene_start = 24
    header = struct.pack("<8B3H", 0, room, prerequisites | completion, scene_start, 34, 1, step[4] + 1, 10, hold, skip, width)
    # The troupe script starts a fast room fade before cutscene 6 blanks the LCD.
    room_fade = bytes((*range(0, 31, 3), 30, *([31] * (scene_start - 12))))
    # The Seasons camp reload has a shorter blank interval.
    room_reload = bytes((14,))
    if not scene_only:
        store_dialogue("seasons", rom, assets, f"seasons-text-{text:04x}", text, ly, timed_input=True)
        texts = [(STORM_DIALOGUE, ly), (0x0c09, 48), (0x0c14, 94), (0x1e00, 0),
                 (0x1e02, 0), (0x1e03, 0), (0x1e04, 0), (0x1e05, 0), (0x1e06, 0)]
        texts.extend((line, y) for _, _, line, y in conclusion if line is not None)
        for line, y in texts:
            store_dialogue("seasons", rom, assets, f"seasons-text-{line:04x}", line, y,
                           timed_input=line in (STORM_DIALOGUE, 0x0c09))
    # The scene includes the native room-to-cutscene prelude (11 updates) before cutscene 6 queues its cue.
    cue = b"ORPS" + bytes((12, 0x55))
    store(assets, "seasons.orcp", b"ORCP\x0b\x02" + zlib.compress(header + pixels + room_fade + room_reload + content + cue + audio + pack_audio_tracks(audio_tracks) + pack_modal_cast(modal_actors), 9))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("rom", type=Path)
    parser.add_argument("assets", type=Path)
    parser.add_argument("--gambatte", type=Path, required=True)
    parser.add_argument("--scene-only", action="store_true", help="Refresh ORCP against existing current artwork and dialogue packs.")
    args = parser.parse_args()
    args.assets.mkdir(parents=True, exist_ok=True)
    with NativeAudioCapture(args.gambatte, args.rom) as replay:
        dance_cast, resumed_cast = [], []
        observe_cast = dance_cast_observer(dance_cast, resumed_cast)
        panorama = capture_dance(replay, observe_cast)
        storm_tiles, palettes, phase_offsets, held_actors, storm_audio = capture_storm_tiles(
            replay, include_audio=True, observe=observe_cast)
        modal_actors = {}
        scatter = capture_scatter(replay, include_audio=True, modal_actors=modal_actors,
                                  storm_absent={5: resumed_cast[-1][5][:2]})
        castle = StageAudioTrace(replay, "seasons", score_commands=(0x1c,))
        backdrops, actors_inside = record_intro(replay, audio=castle)
        castle_audio = [(age, command) for _, age, command in castle.cues]
        gems, actors_gems = record_gems(replay)
        reveal, actors_reveal = record_crystal_reveal(replay)
        stages, stage_casts = zip(*record_temple_collapse(replay))
        resumption = capture_seasons_conclusion(replay, include_audio=True, include_field_text=True)
    ending = resumption[2]
    with NativeLookup("seasons", args.rom, PINS["seasons"]) as native:
        capture(native, args.rom, args.assets, panorama, dance_cast, resumed_cast, storm_tiles, palettes, phase_offsets, held_actors, storm_audio, scatter, castle_audio,
                (None, actors_inside, actors_gems, *actors_reveal, *stage_casts, *(cast for _, cast, _, _ in ending)),
                resumption, {line: capture_actor(cast, repeat=12) for line, cast in modal_actors.items()}, scene_only=args.scene_only)
    if not args.scene_only:
        store_backdrops(args.assets, (*backdrops, gems, *reveal, *stages, *(cut for cut, _, _, _ in ending)))

    for index, (track, _) in enumerate(resumption[-1].values(), start=len(backdrops) + 1 + len(reveal) + len(stages) + len(ending)):
        store(args.assets, f"seasons-stage-0098-{index:02x}.orsb", pack_backdrop(*track))
