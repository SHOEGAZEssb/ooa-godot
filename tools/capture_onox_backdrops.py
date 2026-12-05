"""Extract the original castle stage planes without baking the characters into them."""
import argparse
import hashlib
from pathlib import Path
import struct

from capture_opening_story import store
from capture_stage_background import StageBackground, StageTrack, pack_backdrop, raster_plane
from capture_scene_motion import StageCast
from native_lookup import PINS
from native_startup import NativeStartup
from trace_camp_conversations import at_gate


def actors_in_castle(ram):
    slots = {}
    for offset in range(0x1240, 0x1f41, 0x100):
        if ram[offset] and ram[offset + 1] == 0x4f:
            role = ram[offset + 2]
            if role <= 1:
                slots[role] = offset
            elif role == 2:
                slots[2 + ram[offset + 3]] = offset
    return slots


def record_intro(native, *, audio=None):
    shots = {1: ("exterior", 80), 3: ("interior", 490)}
    exterior, interior = [], []
    verified = {}
    actors = StageCast(((0xff00, 130, 83, 32, 32), (0xff01, 128, 224, 64, 16)))
    for update in range(650):
        ram = native.memory()
        main, stage = ram[0x2ef], ram[0xc03]
        if main == 7 and stage == 3 and ram[0xba0]:
            line = int.from_bytes(ram[0xba2:0xba4], "little") - 0x400
            if line != 0x1e00:
                raise ValueError(f"Unexpected first Onox dialogue: {line:04x}.")
            break
        active = main == 7 and stage in (1, 2, 3)
        if audio is not None:
            audio.frame(ram, 0 if active else None, len(exterior) + len(interior))
        if active:
            art = StageBackground.from_native(native)
            sample = (art.scx, art.scy, art.palettes)
            if stage != 3:
                exterior.append(sample)
            else:
                interior.append(sample)
                actors.record(native, ram, art, actors_in_castle(ram))
        shot = shots.get(stage) if main == 7 else None
        if shot is not None and update >= shot[1] and not ram[0x4ab]:
            matched, compared = art.verify_view(native)
            if compared > 17000 and matched == compared:
                name, _ = shot
                verified[name] = art
                plane = art.indices(0, 0, 256, 256)
                print(f"Onox {name}: {matched} uncovered native pixels, scroll=({art.scx},{art.scy}), "
                      f"SHA-256={hashlib.sha256(art.palettes + plane).hexdigest()}.")
                del shots[stage]
        native.tick()
    if shots or (len(exterior), len(interior)) != (417, 195):
        raise ValueError(f"Unverified native Onox backdrop {shots}; durations={(len(exterior), len(interior))}.")
    print(f"Onox: 417 exterior updates, 195 interior opening updates, and native actor poses {tuple(map(len, actors.images))}.")
    return ((verified["exterior"], exterior), (verified["interior"], interior)), actors.make_beat()


def dismiss_text(native, clock, note):
    for _ in range(2400):
        ram = native.memory()
        if not ram[0xba0]:
            return clock
        native.tick(*(("a",) if at_gate(ram) and clock % 8 == 0 else ()))
        clock += 1
    raise ValueError(f"Native castle dialogue stuck before {note}.")


def record_gems(native):
    # Continue with native A presses at the original text's actual gates.
    clock = 0
    for line in (0x1e02, 0x1e03, 0x1e04):
        clock = dismiss_text(native, clock, f"{line:04x}")
        for _ in range(20):
            if native.memory()[0xba0]:
                break
            native.tick()
            clock += 1
        ram = native.memory()
        if int.from_bytes(ram[0xba2:0xba4], "little") - 0x400 != line:
            raise ValueError(f"Unexpected native castle dialogue before the gems: {line:04x}.")

    dismiss_text(native, clock, "the gems")
    native.tick()
    symbols = ((0xff00, 130, 83, 32, 32), (0xff01, 128, 137, 64, 16),
               *((0xff02 + role, 0, 0, 24, 16) for role in range(4)))
    cast = StageCast(symbols)
    samples = []
    backdrop = None
    for update in range(550):
        ram = native.memory()
        if ram[0xba0]:
            line = int.from_bytes(ram[0xba2:0xba4], "little") - 0x400
            if line != 0x1e05:
                raise ValueError(f"Unexpected native gem scene response: {line:04x}.")
            break
        art = StageBackground.from_native(native)
        samples.append((art.scx, art.scy, art.palettes))
        cast.record(native, ram, art, actors_in_castle(ram))
        if ram[0xc03] == 4 and backdrop is None:
            matched, compared = art.verify_view(native)
            if matched == compared and compared > 17000:
                backdrop = art
        native.tick()
    if backdrop is None or len(samples) != 523:
        raise ValueError(f"Unverified native Onox gem backdrop: {len(samples)} updates.")
    if any(not poses for poses in cast.images):
        raise ValueError("A native crystal did not appear in OAM.")
    print(f"Onox: {len(samples)} native gem updates and actor pose counts {tuple(map(len, cast.images))}.")
    return (backdrop, samples), cast.make_beat()


def record_crystal_reveal(native):
    """Continue through the crystal reveal and the next native exterior line."""
    dismiss_text(native, 0, "the crystal reveal")
    native.tick()
    symbols = ((0xff00, 129, 74, 32, 32), (0xff01, 128, 137, 64, 16))
    tracks = (StageTrack(), StageTrack())
    casts = (StageCast(symbols), StageCast(((0xff06, 0, 40, 32, 16),)))
    verified = [[], []]
    for age in range(400):
        ram = native.memory()
        mode, state = ram[0x2ef], ram[0xc03]
        if mode != 7 or state not in (7, 8, 9):
            raise ValueError("Unexpected source transition during the crystal reveal.")
        if ram[0xba0]:
            line = int.from_bytes(ram[0xba2:0xba4], "little") - 0x400
            if line != 0x1e06:
                raise ValueError(f"Unexpected exterior dialogue: {line:04x}.")
            break
        exterior_cast = {0: slot for slot in range(0x1240, 0x1f41, 0x100)
                         if ram[slot] and ram[slot + 1:slot + 3] == b"\x88\x01"}
        phase = int(bool(exterior_cast))
        art = StageBackground.from_native(native)
        tracks[phase].record(art)
        slots = exterior_cast if phase else actors_in_castle(ram)
        casts[phase].record(native, ram, art, slots)
        # Verify the original indexed plane during a lit, textbox-free instant.
        # The hardware can still show the previous plane during an LCD reload.
        if age in (60, 200, 358, 371):
            if len(set(art.palettes)) <= 2:
                raise ValueError("Unlit crystal reveal cannot verify the backdrop.")
            matched, compared = tracks[phase].verify_view(art, native)
            if matched != compared or compared < 17000:
                raise ValueError(f"Unverified crystal reveal plane at {age}: {matched}/{compared}.")
            verified[phase].append(compared)
        native.tick()
    durations = tuple(len(track.samples) for track in tracks)
    if durations != (312, 61) or not all(verified):
        raise ValueError(f"Unverified crystal reveal timing: {durations} updates.")
    if any(not poses for poses in casts[0].images):
        raise ValueError("The crystal or Onox did not appear during the reveal.")
    for stage, proof in zip(tracks, verified):
        track, tiles = stage.samples, stage.frames
        timing = b"".join(bytes((x, y)) + palette for x, y, palette in track)
        images = hashlib.sha256()
        for (_, _, palette), plane in zip(track, tiles):
            colors = [bytes(((value & 31) << 3, ((value >> 5) & 31) << 3, ((value >> 10) & 31) << 3))
                      for value, in struct.iter_unpack("<H", palette)]
            images.update(b"".join(colors[index] for index in raster_plane(plane)))
        print(f"Onox crystal reveal: {len(track)} updates; {len(set(tiles))} tile planes; native uncovered pixels {proof}; "
              f"timing SHA-256={hashlib.sha256(timing).hexdigest()}; artwork SHA-256={images.hexdigest()}.")
    return tuple(track.backdrops() for track in tracks), tuple(cast.make_beat() for cast in casts)


def capture(native, assets):
    # The standalone reference uses the same physically driven scene entry.
    from capture_room_performance import capture_dance, capture_scatter, capture_storm_tiles
    capture_dance(native)
    capture_storm_tiles(native)
    capture_scatter(native)
    backdrops, _ = record_intro(native)
    gems, _ = record_gems(native)
    ending, _ = record_crystal_reveal(native)
    store_backdrops(assets, (*backdrops, gems, *ending))


def store_backdrops(assets, backdrops):
    for index, description in enumerate(backdrops):
        store(assets, f"seasons-stage-0098-{index:02x}.orsb", pack_backdrop(*description))


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("rom", type=Path)
    p.add_argument("assets", type=Path)
    p.add_argument("--gambatte", type=Path, required=True)
    args = p.parse_args()
    if hashlib.md5(args.rom.read_bytes(), usedforsecurity=False).hexdigest() != PINS["seasons"]:
        raise ValueError("The ROM does not match the pinned Seasons build.")
    args.assets.mkdir(parents=True, exist_ok=True)
    with NativeStartup(args.gambatte, args.rom) as replay:
        capture(replay, args.assets)
