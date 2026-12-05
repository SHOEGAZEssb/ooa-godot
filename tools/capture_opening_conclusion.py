"""Measure the original in-world finale from the exact landing to INTRO_DONE."""
from capture_scene_motion import StageCast
from capture_stage_background import StageBackground, StageTrack
from capture_stage_audio import LiveSoundQueue
from trace_camp_conversations import at_gate

INTRO_DONE = 0x0a
AGES_LINES = (0x2a02, 0x2a03, 0x2a04, 0x2a05, 0x2a06, 0x0110, 0x0112, 0x0115, 0x001c, 0x0117)
SEASONS_LINES = (0x2500,)


def room_actors(ram, kinds):
    slots = {ram[i + 1]: i for i in range(0x1240, 0x1f41, 0x100) if ram[i]}
    return {i: 0x1000 if kind == 0 else slots[kind]
            for i, kind in enumerate(kinds) if (kind == 0 and ram[0x1000]) or kind in slots}


def motion_sounds(queue, ram):
    if queue is None:
        return ()
    # Keep dialogue beeps and the item fanfare out of these non-modal tracks.
    # The fanfare straddles the opening of a textbox.
    return (command for command in queue.read(ram) if command not in (0x4c, 0x66, 0x89))


def capture_conclusion(native, lines, symbols, kinds, flag_address, queue):
    tracks = []
    audio = []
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
            commands = motion_sounds(queue, ram)
            if ram[0xba0] or intro_done(ram):
                if tuple(commands):
                    raise ValueError("A conclusion cue falls outside its non-modal scene beat.")
                actual = int.from_bytes(ram[0xba2:0xba4], "little") - 0x400 if ram[0xba0] else None
                if actual != target or (target is None and not intro_done(ram)):
                    raise ValueError(f"Original opening expected line {target}, got {actual}.")
                break
            cues.extend((age, command) for command in commands)
            art = StageBackground.from_native(native)
            split = (ram[0x497], 16) if art.lcdc & 0x80 and (art.scy & 7) == 0 and ram[0x49c] == 15 else None
            track.record(art, split)
            cast.record(native, ram, art, room_actors(ram, kinds))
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
        for _ in range(5000):
            ram = native.memory()
            if queue is not None:
                queue.read(ram)
            if not ram[0xba0]:
                break
            native.tick(*(("a",) if at_gate(ram) and clock % 8 == 0 else ()))
            clock += 1
        else:
            raise ValueError(f"Original opening text did not close at {target:04x}.")
        native.tick()
        clock += 1
    if verified is None:
        raise ValueError("The opening conclusion did not reproduce a lit original viewport.")
    return tracks, audio


def capture_ages_conclusion(native, *, include_audio=False):
    symbols = ((0xffff, 88, 56, 32, 16), (0xff31, 56, 104, 32, 16),
               (0xff37, 72, 40, 32, 16), (0xff60, 73, 103, 32, 16))
    queue = LiveSoundQueue(native, "ages") if include_audio else None
    tracks, audio = capture_conclusion(native, AGES_LINES, symbols, (0, 0x31, 0x37, 0x60), 0x6d0, queue)
    end = native.memory()
    if (end[0x100d], end[0x100b], end[0x1008], end[0x688], end[0x6b2]) != (73, 103, 3, 5, 1):
        raise ValueError("Unexpected original Ages ending, sword ownership or equipment.")
    return tracks, end[0x739], audio


def capture_seasons_conclusion(native, *, include_audio=False):
    queue = LiveSoundQueue(native, "seasons") if include_audio else None
    landing_audio = []
    for delay in range(100):
        ram = native.memory()
        landing_audio.extend((delay, command) for command in motion_sounds(queue, ram))
        if ram[0x2ef] == 1 and ram[0xc4c] != 0:
            break
        native.tick()
    else:
        raise ValueError("Original Seasons did not enter the post-intro room.")
    landing = ram[0xc49] << 8 | ram[0xc4c], ram[0x100d] << 8 | ram[0x100b], ram[0x1008]
    if (delay, landing) != (57, (0x00b6, 0x5848, 0)):
        raise ValueError(f"Unexpected native Seasons landing: {delay} {landing}.")
    symbols = ((0xffff, 88, 72, 32, 16), (0xff9d, 40, 40, 32, 16))
    tracks, audio = capture_conclusion(native, SEASONS_LINES, symbols, (0, 0x9d), 0x6ca, queue)
    end = native.memory()
    if (end[0x100d], end[0x100b], end[0x1008], end[0x680]) != (88, 72, 3, 0):
        raise ValueError("Unexpected original Seasons ending.")
    return delay, landing, tracks, (end[0x798], end[0x7b6], end[0xc4e]), [landing_audio, *audio]
