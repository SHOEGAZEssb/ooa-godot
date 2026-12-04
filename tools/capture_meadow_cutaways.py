"""Read the Ages possession cutaways as staged rooms, not screen recordings."""
from capture_scene_motion import KEEP_ANIMATION, StageCast
from capture_stage_background import StageBackground, StageTrack
from trace_camp_conversations import at_gate

# These source rooms each install their cutscene-specific object-table list.
ROOMS = (0x0039, 0x0098, 0x005a, 0x020e)


def objects(ram):
    return [slot for slot in range(0x1240, 0x1f41, 0x100) if ram[slot]]


def capture_cutaways(native):
    for age in range(2000):
        ram = native.memory()
        if not ram[0xba0]:
            break
        native.tick(*(("a",) if at_gate(ram) and age % 8 == 0 else ()))
    else:
        raise ValueError("The original possession dialogue did not close.")
    native.tick()

    backdrops = []
    casts = []
    for index, room in enumerate(ROOMS):
        track = StageTrack()
        active_cast = {}
        verified = None
        for age in range(2000):
            ram = native.memory()
            if (ram[0xc2d] << 8 | ram[0xc30]) != room:
                break
            art = StageBackground.from_native(native)
            # Original register state $02 swaps the background tilemap at
            # scanline 16. The main plane and camera remain independent.
            split = (ram[0x497], 16) if art.lcdc & 0x80 and (art.scy & 7) == 0 and ram[0x49c] == 15 else None
            track.record(art, split)
            slots = objects(ram)
            if index == 0 and ram[0x1000]:
                slots.insert(0, 0x1000)
            sections = native.state_sections("hram", "vram", "objp")
            for slot in slots:
                if slot in active_cast:
                    continue
                x, y = ram[slot + 13], ram[slot + 11]
                anchor = 0xff00 + len(active_cast)
                actor = active_cast[slot] = StageCast(((anchor, min(x, 159), y, 32, 16),))
                actor.paths[0].extend([(x << 8, y << 8, False, KEEP_ANIMATION)] * age)
            for slot, actor in active_cast.items():
                actor.record(native, ram, art, {0: slot} if slot in slots else {}, sections)
            if verified is None and age in (58, 68, 80, 90, 110, 150, 200) and not ram[0x4ab]:
                matched, compared = track.verify_view(art, native)
                if matched == compared and compared > 17000 and len(set(art.palettes)) > 2:
                    verified = age, compared
                else:
                    print(f"Ages cutaway probe {room:04x} @{age}: {matched}/{compared} pixels, "
                          f"LCDC {art.lcdc:02x} and split {split}.")
            native.tick()
        else:
            raise ValueError(f"The original did not exit cutaway room {room:04x}.")
        if not track.samples or not verified or not active_cast:
            raise ValueError(f"Unverified cutaway room {room:04x}: {len(track.samples)} updates, {verified}.")
        actor_tracks = [actor.make_beat()[1] for actor in active_cast.values() if actor.images[0]]
        if not actor_tracks:
            raise ValueError(f"No native actors appeared in cutaway room {room:04x}.")
        print(f"Ages cutaway {room:04x}: {len(track.samples)} updates, {len(set(track.frames))} tile planes, "
              f"native viewport proof {verified}, actor poses {tuple(len(actor.images[0]) for actor in active_cast.values())}.")
        backdrops.append(track.backdrops())
        casts.append((len(track.samples), *actor_tracks))
    if native.memory()[0xc30] != 0x39:
        raise ValueError("The original cutaways did not return to the meadow.")
    return backdrops, casts
