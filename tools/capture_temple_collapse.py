"""Read Seasons' native temple-collapse cuts, actor poses and fades."""
from capture_onox_backdrops import dismiss_text
from capture_scene_motion import StageCast
from capture_stage_background import StageBackground, StageTrack


def storm_actor(ram):
    return {0: slot for slot in range(0x1240, 0x1f41, 0x100)
            if ram[slot] and ram[slot + 1:slot + 3] == b"\x88\x01"}


def temple_cast(ram):
    roles = {0x77: 0, 0x86: 2, 0x88: 7}
    return {roles[ram[slot + 1]] + (ram[slot + 2] if ram[slot + 1] != 0x88 else 0): slot
            for slot in range(0x1240, 0x1f41, 0x100) if ram[slot] and ram[slot + 1] in roles}


def record_stage(native, mode, limit, cast, bind, line=None):
    track = StageTrack()
    states = {}
    verified = {}
    for age in range(limit):
        ram = native.memory()
        if ram[0x2ef] != mode or ram[0xba0]:
            actual = int.from_bytes(ram[0xba2:0xba4], "little") - 0x400 if ram[0xba0] else None
            if actual != line:
                raise ValueError(f"Unexpected native stage dialogue {actual!r}; expected {line!r}.")
            break
        art = StageBackground.from_native(native)
        track.record(art)
        cast.record(native, ram, art, bind(ram))
        state = ram[0xc03]
        states.setdefault(state, age)
        if state not in verified and age - states[state] in (2, 16, 48) and not ram[0x4ab] and not art.lcdc & 0x20:
            matched, compared = track.verify_view(art, native)
            if matched == compared and compared > 17000 and len(set(art.palettes)) > 2:
                verified[state] = (age, compared)
        native.tick()
    else:
        raise ValueError(f"Native stage {mode:02x} exceeded the source timing bound.")
    if not track.samples or (line is not None and len(verified) < 3):
        raise ValueError(f"The original stage track did not verify: {verified}.")
    print(f"Native stage {mode:02x}: {len(track.samples)} updates, states {states}, verified {verified}, "
          f"{len(set(track.frames))} tile planes, actor pose counts {tuple(map(len, cast.images))}.")
    return track.backdrops(), cast.make_beat()


def record_temple_collapse(native):
    clock = dismiss_text(native, 0, "the temple collapse")
    native.tick()
    tail = record_stage(native, 7, 100, StageCast(((0xff06, 0, 40, 32, 16),)), storm_actor)
    symbols = ((0xff10, 84, 124, 32, 16), (0xff11, 101, 53, 32, 16),
               *((0xff12 + i, 0, 0, 32, 16) for i in range(5)),
               (0xff17, 0, 40, 32, 16))
    collapse = record_stage(native, 8, 1450, StageCast(symbols), temple_cast, 0x1e04)
    dismiss_text(native, clock, "the final temple collapse fade")
    native.tick()
    fade = record_stage(native, 8, 160, StageCast(symbols), temple_cast)
    if native.memory()[0x2ef] != 0 or tuple(part[1][0] for part in (tail, collapse, fade)) != (61, 1114, 122):
        raise ValueError("Unexpected original temple collapse update count or handoff.")
    return tail, collapse, fade
