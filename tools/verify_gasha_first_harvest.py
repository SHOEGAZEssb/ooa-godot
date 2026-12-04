"""Trace an actual first sword harvest on the two pinned ROMs."""
import argparse
from hashlib import sha256
from pathlib import Path
import struct
from io import BytesIO

from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprite
from capture_treasure_presentation import capture_textbox
from capture_opening_story import store
from capture_room_load_patch import native_room_palette_indices
from verify_dungeon_treasure import load_room
from verify_fired_torch_routes import initialize_link, replay
from verify_gasha_planting import CASES

START = {
    # Walkable position near the relevant side of the tree and facing toward the fruit.
    "ages": ((54, 36), 3, 5, 21),
    "seasons": ((32, 50), 0, 8, 24),
}
ROUTINES = ("updateSpecialObjects", "updateItems", "updateInteractions", "updateParts",
            "loadLinkAndCompanionAnimationFrame", "updateItemsPost", "checkEnemyAndPartCollisionsIfTextInactive")


def text_id(native):
    return native.read("wTextIndexH") << 8 | native.read("wTextIndexL")


def confirm_message(native, art_directory):
    line = text_id(native)
    pixels = capture_textbox(native, line)
    if art_directory is not None:
        store(art_directory, f"{native.name}-text-{line:04x}.ordg", pixels)



def shrink_clips(native, nut, soil):
    # The original chooses one of three tree-disappearance graphic headers by plot.
    bank, address = native.labels["interactionCodeb6@gfxHeaderToLoadWhenTreeDisappears"]
    at = (bank - 1) * 0x4000 + address
    variants = native.rom[at:at + 16]
    assert set(variants) == {0x3d, 0x3e, 0x3f}
    saved = BytesIO()
    native.emulator.save_state(saved)
    directory = bytearray()
    for variant in sorted(set(variants)):
        saved.seek(0)
        native.emulator.load_state(saved)
        native.memory[1, nut + 3] = variants.index(variant)
        frames, timeline = [], bytearray()
        previous = -1
        for tick in range(80):
            native.run("updateInteractions")
            cue = native.memory[1, nut + 7]
            if cue != previous or tick == 0:
                indices = native_room_palette_indices(native)
                x, y = (soil & 15) * 16, ((soil >> 4) - 1) * 16
                pixels = b"".join(indices[row * 160 + x:row * 160 + x + 32] for row in range(y, y + 32))
                if pixels not in frames:
                    frames.append(pixels)
                previous = cue
            timeline.append(frames.index(pixels))
        assert not native.read("wDisabledObjects") and 2 <= len(frames) <= 10, (native.name, variant, len(frames))
        directory.extend(bytes((len(frames),)) + timeline + b"".join(frames))
    saved.seek(0)
    native.emulator.load_state(saved)
    return bytes(directory)



def reward_trace(native, nut):
    saved = BytesIO()
    native.emulator.save_state(saved)
    memory, labels = native.memory, native.labels
    flags, maturity, rng, rings = (labels[x][1] for x in
                                 ("wGashaSpotFlags", "wGashaMaturity", "hRng1", "wUnappraisedRings"))
    rows = bytearray()
    for plot in (0, 1, 4, 7, 12, 15):
        for points in (0, 39, 40, 120, 200, 300, 65535):
            for seed in (0, 0x5070, 0x7142):
                for heart in (False, True):
                    saved.seek(0)
                    native.emulator.load_state(saved)
                    memory[1, nut + 3] = plot
                    memory[flags] = 3 if heart else 1
                    memory[maturity:maturity + 2] = list(points.to_bytes(2, "little"))
                    memory[rng:rng + 2] = list(seed.to_bytes(2, "little"))
                    native.run("updateInteractions")
                    kind = memory[1, nut + 2]
                    ring = memory[rings]
                    assert memory[1, nut + 4] == 6 and (ring != 255) == (1 <= kind <= 5)
                    after = int.from_bytes(bytes(memory[maturity:maturity + 2]), "little")
                    after_rng = int.from_bytes(bytes(memory[rng:rng + 2]), "little")
                    rows.extend(struct.pack("<BHHBBBHHH", plot, points, seed, heart, kind,
                                            ring & 63 if ring != 255 else 255, text_id(native), after, after_rng))
    saved.seek(0)
    native.emulator.load_state(saved)
    print(f"{native.name}: {len(rows) // 14} original later reward samples, SHA256={sha256(rows).hexdigest()}")
    return b"ORHR\x01" + bytes((1 if native.name == "ages" else 2,)) + rows

def reward_poses(native, nut, art_directory):
    # Exercise genuine state-5 draws, including the original palette and held tile for each item.
    def code(label, length):
        bank, address = native.labels["interactionCodeb6@" + label]
        offset = (bank - 1) * 0x4000 + address
        return native.rom[offset:offset + length]

    pointers = code("gashaSpotRanks", 16)
    ranks = [(pointer + i - 16) // 50 for i, pointer in enumerate(pointers)]
    weights = code("rank0Spot", 250)
    saved = BytesIO()
    native.emulator.save_state(saved)
    memory, labels = native.memory, native.labels
    flags, maturity, rng = (labels[x][1] for x in ("wGashaSpotFlags", "wGashaMaturity", "hRng1"))
    images = []
    for kind in (0, 6, 7, 8, 9):
        spot, level = next((p, level) for p, rank in enumerate(ranks) for level in range(5)
                           if weights[(rank * 5 + level) * 10 + kind])
        offset = (ranks[spot] * 5 + level) * 10
        roll = sum(weights[offset:offset + kind])
        high = next(high for high in range(256) if 3 * high % 256 == roll)
        saved.seek(0)
        native.emulator.load_state(saved)
        memory[1, nut + 3] = spot
        memory[flags] = 1  # already harvested, has not earned a Gasha heart piece
        memory[maturity:maturity + 2] = list((300, 200, 120, 40, 0)[level].to_bytes(2, "little"))
        memory[rng:rng + 2] = [0, high]
        native.run("updateInteractions")
        assert (memory[1, nut + 4], memory[1, nut + 2]) == (6, kind), (native.name, kind)
        images.append(capture_sprite(native, nut))
        confirm_message(native, art_directory)
        if kind == 6:
            # The harvested potion must revive Link exactly once at the original damage routine.
            for expected_health in (12, 0):
                memory[1, labels["w1Link.damageToApply"][1]] = 0xd0
                native.run("linkApplyDamage")
                assert native.read("wLinkHealth") == expected_health, (native.name, expected_health)
        if kind == 0:
            timing = []
            for count in range(4):
                saved.seek(0)
                native.emulator.load_state(saved)
                memory[1, nut + 3] = spot
                memory[flags] = 1
                memory[maturity:maturity + 2] = list((300, 200, 120, 40, 0)[level].to_bytes(2, "little"))
                memory[rng:rng + 2] = [0, high]
                native.write("wNumHeartPieces", count)
                native.write("wLinkHealth", 8)
                native.run("updateInteractions")
                assert text_id(native) == 0x3903
                before = (count + 1, 12, 8)
                changes = []

                def observe(frame):
                    nonlocal before
                    current = tuple(native.read(x) for x in ("wNumHeartPieces", "wLinkMaxHealth", "wLinkHealth"))
                    if current != before:
                        changes.append((frame, current))
                        before = current

                text = capture_textbox(native, 0x3903, observe)
                expected = [(count + 1, 12, 12)] if count < 3 else [(0, 12, 8), (0, 16, 16)]
                assert [v for _, v in changes] == expected, (native.name, count, changes)
                timing.extend(frame for frame, _ in changes)
                store(art_directory, f"{native.name}-gasha-heart-{count+1}.ordg", text)
            store(art_directory, f"{native.name}-gasha-heart.orhc", b"ORHC\x01" +
                  bytes((1 if native.name == "ages" else 2,)) + struct.pack("<5H", *timing))
    saved.seek(0)
    native.emulator.load_state(saved)
    return b"".join(images)

def verify(game, rom, art_directory, trace_path):
    room, tile, plot, _ = CASES[game]
    start, facing, launch, catch = START[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        memory, labels = native.memory, native.labels
        planted = labels["wGashaSpotsPlantedBitset"][1] + plot // 8
        mask = 1 << (plot & 7)
        memory[planted] = mask
        memory[labels["wGashaSpotKillCounters"][1] + plot] = 40
        rings = labels["wUnappraisedRings"][1]
        memory[rings:rings + 64] = [255] * 64
        load_room(native, game, room)
        native.run("generateVramTilesWithRoomChanges")
        native.write("wDisabledObjects", 0)
        native.run("updateInteractions")
        native.run("updateParts")
        nut, = [s for s in range(0xd040, 0xe000, 0x100)
                if memory[1, s] and tuple(memory[1, s + i] for i in (1, 2)) == (0xb6, 0x0a)]
        link_foot = ((start[1] + 5) & 0xf0) | start[0] >> 4
        assert memory[labels["wRoomCollisions"][1] + link_foot] == 0
        initialize_link(native, start, facing, 5)
        native.write("wSwordLevel", 1)
        native.write("wInventoryB", 0)
        replay_input = replay(native)
        rows = bytearray()
        for tick in range(catch + 1):
            replay_input(tick, int(tick == 0))
            for routine in ROUTINES:
                native.run(routine)
            state = memory[1, nut + 4]
            assert state == (3 if tick < launch else 4 if tick < catch else 5), (game, tick, state)
            assert native.read("wDisabledObjects") == (0 if tick < launch else 0x80)
            rows.extend(struct.pack("<BHHh", state,
                        int.from_bytes(bytes(memory[1, nut + 12:nut + 14]), "little"),
                        int.from_bytes(bytes(memory[1, nut + 10:nut + 12]), "little"),
                        int.from_bytes(bytes(memory[1, nut + 14:nut + 16]), "little", signed=True)))
        assert text_id(native) == 0x3901 and native.read("wTextIsActive")
        # Confirm both real textboxes; control has to remain locked during the prize.
        if art_directory is not None:
            art_directory.mkdir(parents=True, exist_ok=True)
        confirm_message(native, art_directory)
        repeat_art = reward_poses(native, nut, art_directory) if art_directory is not None else b""
        if art_directory is not None:
            store(art_directory, f"{game}-gasha-later-rewards.orhr", reward_trace(native, nut))
        rng = labels["hRng1"][1]
        memory[rng:rng + 2] = [0x70, 0x50]
        native.run("updateInteractions")
        assert text_id(native) == 0x3904 and memory[1, nut + 4] == 6
        assert bytes(memory[rings:rings + 64]) == bytes([0x6c] + [255] * 63)
        assert tuple(memory[rng:rng + 2]) == (0x61, 0xf1), tuple(memory[rng:rng + 2])
        if art_directory is not None:
            ring = capture_sprite(native, nut)
            held_state = BytesIO()
            native.emulator.save_state(held_state)
            # The force-state handoff and hold-pose setup happen on separate updates.
            for _ in range(4):
                native.run("updateSpecialObjects")
                native.run("loadLinkAndCompanionAnimationFrame")
                if (memory[1, 0xd004], memory[1, 0xd005]) == (4, 1):
                    break
            else:
                raise RuntimeError("The original Link did not enter the hold pose.")
            link = capture_sprite(native, 0xd000)
            held_state.seek(0)
            native.emulator.load_state(held_state)
        confirm_message(native, art_directory)
        native.write("wDisplayedHearts", 12)
        if art_directory is not None:
            store(art_directory, f"{game}-gasha-harvest.orha", b"ORHA\x02" +
                  bytes((1 if game == "ages" else 2,)) + link + ring + shrink_clips(native, nut, tile) + repeat_art)
        for tick in range(80):
            native.run("updateInteractions")
            assert bool(native.read("wDisabledObjects")) == (tick < 79)
        assert not memory[planted] & mask and not memory[1, nut]
        trace = b"ORHF\x01" + bytes((1 if game == "ages" else 2, launch, catch)) + rows
        if art_directory is not None:
            store(art_directory, f"{game}-gasha-first-harvest.orhf", trace)
        if trace_path is not None:
            trace_path.write_bytes(trace)
        print(f"{game}: sword launch {launch}, pickup {catch}, ring $2c, 80-update tree shrink. Motion {sha256(rows).hexdigest()}.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    parser.add_argument("--trace", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, args.art_directory, args.trace)
