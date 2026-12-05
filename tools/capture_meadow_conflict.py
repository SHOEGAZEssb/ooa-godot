"""Read the native Ages stage motion and palette cues between modal dialogue gates."""
from dataclasses import dataclass
import hashlib
import struct

from capture_scene_motion import UNKNOWN_OAM_ORDER, frame_at, matching_object_oam, oam_order, pack_actor_samples, sprite_pixels
from trace_camp_conversations import at_gate
from capture_stage_audio import StageAudioTrace

# Stable actor bindings use the original room placements. The exceptional
# player/follower and newly spawned actors have separate scene identities.
CAST = (
    (0xffff, None, 96, 56, 24),      # Link
    (0xfffd, 0x31, 80, 56, 24),      # Impa
    (0x7818, 0x36, 120, 24, 32),     # Nayru
    (0x8830, 0x37, 136, 48, 24),     # Ralph
    (0xfffc, 0x3e, 54, 102, 32),     # Veran
    (0x5838, 0x5d, 88, 56, 24),      # Bear
    (0x7850, 0x39, 120, 80, 24),     # Monkey
    (0x8850, 0x4b, 136, 80, 24),     # Rabbit
    (0x6848, 0x3c, 104, 72, 24),     # Boy
    (0x482c, 0x4c, 72, 44, 24),      # Bird
)
# Leave space for Ralph's high jump and third OBJ above the usual two-tile body.
STAGED_CAST = tuple((anchor, kind, x, y, 64 if kind == 0x37 else size)
                    for anchor, kind, x, y, size in CAST)
WARP_LINE = 0x5607
WARP_START = 0x95
# Ralph changes facing as his first reply opens, after the approach beat ends.
MODAL_POSES = {0x1d00: (0x8830, 3)}
LINES = (0x1d00, 0x2a22, 0x1d22, 0x5600, 0x5606, 0x5601, 0x5602,
         0x2a01, 0x5603, 0x5604, 0x5605, 0x5607)


@dataclass
class Beat:
    actors: list
    palettes: list
    line: int = 0
    launch: bool = False

    @property
    def duration(self):
        return len(self.palettes)


def record_frame(native, ram, *, cast=CAST, base_obj_palette=False, extra_tiles=None, prior_ram=None):
    parts = native.state_sections("hram", "vram", "objp", "bgp")
    if base_obj_palette:
        # The room fade is applied separately by the shared renderer.
        parts["objp"] = ram[0x2ec0:0x2f00]
    oam = tuple(struct.iter_unpack("4B", parts["hram"][:160]))
    slots = {ram[i + 1]: i for i in range(0x1240, 0x1f41, 0x100) if ram[i]}
    actors = []
    for _, kind, start_x, start_y, size in cast:
        slot = 0x1000 if kind is None else slots.get(kind)
        if slot is None:
            actors.append((start_x << 8, start_y << 8, None, UNKNOWN_OAM_ORDER))
            continue
        x, y, visible = frame_at(ram, slot)
        pixels, order = None, UNKNOWN_OAM_ORDER
        if visible:
            px, py = x >> 8, y >> 8
            sprites = matching_object_oam(native.data, ram, prior_ram, slot, oam, 0x13) if prior_ram is not None else []
            if not sprites:
                # The older staged tracks identify their sprites by tile slot and position.
                base = ram[slot + 0x1d] & 0xfe
                extra = (extra_tiles or {}).get(kind, ())
                width = 12 if extra else size // 2
                sprites = [entry for entry in oam if 0 < entry[0] < 160 and
                           (base <= entry[2] < base + 16 or entry[2] - base in extra)
                           and abs(entry[1] - px - 8) <= width and abs(entry[0] - py - 24) <= size // 2]
            if sprites:
                image = sprite_pixels(parts, sprites, px, py, size)
                if any(image[3::4]):
                    pixels = image
                    order = oam_order(oam, sprites)
        actors.append((x, y, pixels, order))
    return actors, parts["bgp"]


def pack_beat(rows, line=0, launch=False, *, cast=CAST):
    packed = []
    for role, (anchor, _, x, y, size) in enumerate(cast):
        # A transparent binding also suppresses the ordinary room sprite while hidden.
        packed.append(pack_actor_samples(anchor, x, y, size, (actors[role] for actors, _ in rows)))
    return Beat(packed, [palette for _, palette in rows], line, launch)


def capture_conflict(native, *, include_audio=False, modal_actors=None):
    beats, palettes, timings = [], [], []
    lightning, born, visible, struck = None, None, None, None
    clock = 734
    audio = StageAudioTrace(native, "ages", score_commands=(0xfa, 0x2f, 0x1d)) if include_audio else None
    prior_line, previous = 0x2a00, None
    for line in LINES:
        modal = MODAL_POSES.get(prior_line) if modal_actors is not None else None
        samples = []
        if modal is not None:
            anchor, duration = modal
            spec, = (actor for actor in STAGED_CAST if actor[0] == anchor)
        for tick in range(3000):
            ram = native.memory()
            if audio is not None:
                audio.frame(ram)
            if not ram[0xba0]:
                break
            if modal is not None and tick < duration + 5:
                cast, _ = record_frame(native, ram, cast=(spec,), prior_ram=previous)
                samples.extend(cast)
            previous = ram
            native.tick(*(("a",) if at_gate(ram) and clock % 8 == 0 else ()))
            clock += 1
        else:
            raise ValueError(f"Native dialogue did not close before {line:04x}.")

        if modal is not None:
            held = samples[duration - 1]
            if held[2] is None or any(sample != held for sample in samples[duration:]):
                raise ValueError(f"Native modal pose ${anchor:04x} does not settle after {duration} updates.")
            _, _, x, y, size = spec
            modal_actors[prior_line] = duration, 0xffff, pack_actor_samples(anchor, x, y, size, samples[:duration])

        rows = []
        previous = ram
        start = clock
        native.tick()
        clock += 1
        launch_in_beat = False
        for _ in range(2400):
            ram = native.memory()
            if ram[0xba0]:
                actual = int.from_bytes(ram[0xba2:0xba4], "little") - 0x400
                if actual != line:
                    raise ValueError(f"Expected {line:04x}; native dialogue opened {actual:04x}.")
                break
            strike = next((i for i in range(0x10c0, 0x1fc1, 0x100) if ram[i] and ram[i + 1] == 0x27), None)
            if lightning is None:
                if strike is not None:
                    lightning = ram[strike + 13], ram[strike + 11], ram[strike + 3]
                    born = clock
                    if rows:
                        beats.append(pack_beat(rows, cast=STAGED_CAST))
                        rows = []
                    launch_in_beat = True
            if strike is not None and ram[strike + 0x1a] and visible is None:
                visible = clock
            if born is not None and struck is None and ram[0xf22] == 0xd7:
                struck = clock
            if audio is not None:
                audio.frame(ram, len(beats) + 1, len(rows))
            rows.append(record_frame(native, ram, cast=STAGED_CAST, prior_ram=previous))
            previous = ram
            native.tick()
            clock += 1
        else:
            raise ValueError(f"The original did not open {line:04x}.")
        beats.append(pack_beat(rows, line, launch_in_beat, cast=STAGED_CAST))
        timings.append((line, clock - start, clock))
        prior_line = line
    if lightning != (40, 36, 1) or born is None or visible is None or struck is None:
        raise ValueError(f"Unexpected native lightning source {lightning}.")
    delay = visible - born
    print(f"Native Ages lightning at {born}, location and cue {lightning}, visible after {delay} and tile after {struck - born}.")
    ram = native.memory()
    tile = (0xff, 0x22, ram[0xf22], ram[0xe22])
    if tile[2] != 0xd7:
        raise ValueError(f"The original lightning did not apply its metatile: {tile}.")
    for beat in beats:
        for palette in beat.palettes:
            if palette not in palettes:
                palettes.append(palette)
    digest = hashlib.sha256(b"".join(p for beat in beats for p in beat.palettes)).hexdigest()
    print(f"Native Ages cast beats {timings}; {len(palettes)} source palettes, SHA-256={digest}.")
    result = beats, palettes, (*lightning, 2 - delay), tile
    if audio is None:
        return result
    return result, audio.cues


def separate_warp_audio(conflict, cues):
    """The final meadow beat starts its original warp independently of its actor track."""
    beats, _, _, _ = conflict
    index, = (i for i, beat in enumerate(beats, start=1) if beat.line == WARP_LINE)
    track = [(age, command) for beat, age, command in cues if beat == index and command == WARP_START]
    if not track:
        raise ValueError("The original Ages opening did not queue its warp sound.")
    cues = [cue for cue in cues if not (cue[0] == index and cue[2] == WARP_START)]
    return index, track, cues
