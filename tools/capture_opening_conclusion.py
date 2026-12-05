"""Measure the original in-world finale from the exact landing to INTRO_DONE."""
import struct

from capture_scene_motion import StageCast
from capture_modal_cast import capture_actor
from capture_stage_background import StageBackground, StageTrack
from capture_stage_audio import APPLY_ROOM, LiveSoundQueue
from trace_camp_conversations import at_gate

INTRO_DONE = 0x0a
AGES_LINES = (0x2a02, 0x2a03, 0x2a04, 0x2a05, 0x2a06, 0x0110, 0x0112, 0x0115, 0x001c, 0x0117)
SEASONS_LINES = (0x2500,)
ITEM_FANFARE = 0x4c
START_FIELD_TEXT = 26
HOLD_CURRENT_FIELD_STAGE = 0xff
FIELD_TEXT_UPDATES = 8



def field_text_command(line, backdrop=HOLD_CURRENT_FIELD_STAGE):
    """Show a sourced field textbox, optionally advancing its own cast beat."""
    return [struct.pack("<BBH", APPLY_ROOM, START_FIELD_TEXT, backdrop), struct.pack("<BH", 3, line)]


def record_field_text(native, ram, track, cast, kinds):
    art = StageBackground.from_native(native)
    if art.scx & 7 or art.scy & 7:
        raise ValueError("Field textbox requires a tile-aligned camera.")
    split = (ram[0x497], 16) if art.lcdc & 0x80 and ram[0x49c] == 15 else None
    if split is None:
        raise ValueError("Field textbox did not retain the native status bar.")
    track.record(art, split)
    cast.record(native, ram, art, room_actors(ram, kinds))
    # The scene shows the real HUD, including equipment changes, but the
    # interpreter owns textbox pixels and input. Preserve the unobscured room
    # tiles underneath the top-aligned 144x40 field textbox.
    if len(track.frames) > 1:
        if track.samples[-1][:2] != track.samples[0][:2]:
            raise ValueError("Field textbox camera changed during its opening.")
        covered = {((art.scy // 8 + row) & 31) * 32 + ((art.scx // 8 + col) & 31)
                   for row in range(3, 8) for col in range(1, 19)}
        track.frames[-1] = tuple(track.frames[0][i] if i in covered else tile
                                 for i, tile in enumerate(track.frames[-1]))


def room_actors(ram, kinds):
    slots = {ram[i + 1]: i for i in range(0x1240, 0x1f41, 0x100) if ram[i]}
    return {i: 0x1000 if kind == 0 else slots[kind]
            for i, kind in enumerate(kinds) if (kind == 0 and ram[0x1000]) or kind in slots}


def motion_sounds(commands):
    # The item fanfare belongs to the textbox that opens on the same update.
    return (command for command in commands if command not in (ITEM_FANFARE, 0x66, 0x89))


def capture_conclusion(native, lines, symbols, kinds, flag_address, queue, field_text=(), modal_actor=None, observe=None):
    tracks = []
    audio = []
    text_audio = {}
    text_stages = {}
    text_actors = {}
    delivered_roles = (kinds.index(modal_actor[0]),) if modal_actor is not None else ()
    verified = None

    def intro_done(ram):
        return ram[flag_address + INTRO_DONE // 8] & (1 << (INTRO_DONE % 8))

    # Capture only the non-modal motion. ROM text rendering and A-button
    # gates remain independent of exact frames spent reading the dialogue.
    clock = 0
    for target in (*lines, None):
        track = StageTrack()
        cast = StageCast(symbols)
        cues = []
        for age in range(1800):
            ram = native.memory()
            commands = queue.read(ram) if queue is not None else ()
            motion = tuple(motion_sounds(commands))
            if ram[0xba0] or intro_done(ram):
                if motion:
                    raise ValueError("A conclusion cue falls outside its non-modal scene beat.")
                actual = int.from_bytes(ram[0xba2:0xba4], "little") - 0x400 if ram[0xba0] else None
                if actual != target or (target is None and not intro_done(ram)):
                    raise ValueError(f"Original opening expected line {target}, got {actual}.")
                break
            if ITEM_FANFARE in commands:
                raise ValueError("An item fanfare did not coincide with a conclusion textbox.")
            cues.extend((age, command) for command in motion)
            art = StageBackground.from_native(native)
            if observe is not None and target == lines[0]:
                observe(age, art)
            split = (ram[0x497], 16) if art.lcdc & 0x80 and (art.scy & 7) == 0 and ram[0x49c] == 15 else None
            track.record(art, split)
            cast.record(native, ram, art, room_actors(ram, kinds), delivered_roles=delivered_roles)
            if verified is None and age in (60, 120, 45, 80, 90, 150, 200) and not ram[0x4ab]:
                matched, compared = track.verify_view(art, native)
                if matched == compared and compared > 17000 and len(set(art.palettes)) > 2:
                    verified = compared
            native.tick()
            clock += 1
        else:
            raise ValueError(f"Original opening did not reach line {target}.")
        track_end = None if target is None else ram[0x100b]
        tracks.append((track.backdrops(), cast.make_beat(), target, track_end))
        audio.append(cues)
        print(f"Opening conclusion: {len(track.samples)} motion updates before {target if target is None else format(target, '04x')}; "
              f"player {(ram[0x100d], ram[0x100b], ram[0x1008])}, verified viewport={verified}.")
        if target is None:
            break
        fanfare = []
        field = (StageTrack(), StageCast(symbols)) if target in field_text else None
        if modal_actor is not None:
            kind, spec, period = modal_actor
            modal = StageCast((spec,))
        for age in range(5000):
            ram = native.memory()
            if age and queue is not None:
                commands = queue.read(ram)
            if not ram[0xba0]:
                break
            if field is not None and age < FIELD_TEXT_UPDATES:
                record_field_text(native, ram, *field, kinds)
            if modal_actor is not None:
                modal.record(native, ram, StageBackground.from_native(native), room_actors(ram, (kind,)),
                             delivered_roles=(0,))
            fanfare.extend((age, command) for command in commands if command == ITEM_FANFARE)
            native.tick(*(("a",) if at_gate(ram) and clock % 8 == 0 else ()))
            clock += 1
        else:
            raise ValueError(f"Original opening text did not close at {target:04x}.")
        if field is not None:
            track, cast = field
            if len(track.samples) != FIELD_TEXT_UPDATES:
                raise ValueError("The original textbox closes before its staged opening completes.")
            text_stages[target] = track.backdrops(), cast.make_beat()
        if modal_actor is not None:
            text_actors[target] = capture_actor(modal, repeat=period)
        if fanfare:
            text_audio[target] = tuple(fanfare)
        native.tick()
        clock += 1
    if verified is None:
        raise ValueError("The opening conclusion did not reproduce a lit original viewport.")
    return tracks, audio, text_audio, text_stages, text_actors


def capture_ages_conclusion(native, *, include_audio=False, include_field_text=False, observe=None):
    portal = (0xffe1, 40, 40, 24, 16)
    symbols = ((0xffff, 88, 56, 32, 16), (0xff31, 56, 104, 32, 16),
               (0xff37, 72, 40, 32, 16), (0xff60, 73, 103, 32, 16), portal)
    queue = LiveSoundQueue(native, "ages") if include_audio else None
    tracks, audio, text_audio, text_stages, text_actors = capture_conclusion(
        native, AGES_LINES, symbols, (0, 0x31, 0x37, 0x60, 0xe1), 0x6d0, queue,
        field_text=(0x001c,) if include_field_text else (),
        modal_actor=(0xe1, portal, 6) if include_field_text else None, observe=observe)
    end = native.memory()
    if (end[0x100d], end[0x100b], end[0x1008], end[0x688], end[0x6b2]) != (73, 103, 3, 5, 1):
        raise ValueError("Unexpected original Ages ending, sword ownership or equipment.")
    if include_audio:
        if text_audio != {0x001c: ((0, ITEM_FANFARE), (2, ITEM_FANFARE))}:
            raise ValueError(f"Unexpected original sword award cue sequence: {text_audio}")
        print(f"Ages: original sword award cues {text_audio[0x001c]}.")
    return tracks, end[0x739], audio, text_audio, text_stages, text_actors


def capture_seasons_conclusion(native, *, include_audio=False, include_field_text=False):
    queue = LiveSoundQueue(native, "seasons") if include_audio else None
    landing_audio = []
    for delay in range(100):
        ram = native.memory()
        landing_audio.extend((delay, command) for command in motion_sounds(queue.read(ram) if queue is not None else ()))
        if ram[0x2ef] == 1 and ram[0xc4c] != 0:
            break
        native.tick()
    else:
        raise ValueError("Original Seasons did not enter the post-intro room.")
    landing = ram[0xc49] << 8 | ram[0xc4c], ram[0x100d] << 8 | ram[0x100b], ram[0x1008]
    if (delay, landing) != (57, (0x00b6, 0x5848, 0)):
        raise ValueError(f"Unexpected native Seasons landing: {delay} {landing}.")
    symbols = ((0xffff, 88, 72, 32, 16), (0xff9d, 40, 40, 32, 16))
    tracks, audio, text_audio, text_stages, _ = capture_conclusion(
        native, SEASONS_LINES, symbols, (0, 0x9d), 0x6ca, queue,
        field_text=SEASONS_LINES if include_field_text else ())
    if text_audio:
        raise ValueError("Unexpected treasure in the original Seasons opening conclusion.")
    end = native.memory()
    if (end[0x100d], end[0x100b], end[0x1008], end[0x680]) != (88, 72, 3, 0):
        raise ValueError("Unexpected original Seasons ending.")
    return delay, landing, tracks, (end[0x798], end[0x7b6], end[0xc4e]), [landing_audio, *audio], text_stages
