#!/usr/bin/env python3
"""Measure a fixed top-down stair and its connected side-view exit in pinned Ages."""

import argparse
from hashlib import sha256
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools"))
from native_lookup import NativeLookup, PINS


def trace(rom, output):
    with NativeLookup("ages", rom, PINS["ages"]) as native:
        read, write, run = native.read, native.write, native.run
        memory = native.memory
        link = 0xd000
        records = bytearray()

        def room_routines(large_top_down):
            for routine in ("loadScreenMusicAndSetRoomPack", "loadTilesetData", "loadTilesetGraphics"):
                run(routine, argument=0)
            if large_top_down:
                run("loadDungeonLayout", argument=0)
            for routine in ("loadTilesetAndRoomLayout", "loadRoomCollisions", "generateVramTilesWithRoomChanges",
                            "initializeRoomBoundaryAndLoadAnimations"):
                run(routine, argument=0)

        def sample(key, phase):
            records.extend((key, phase, read("wActiveGroup"), read("wActiveRoom")))
            records.extend(memory[1, link+10:link+14])
            records.extend((memory[1, link+8], read("wEnteredWarpPosition")))

        def prepare_link():
            write("wWarpTransition2", 0)
            write("wLinkForceState", 0)
            write("wScreenTransitionState", 2)
            write("wScrollMode", 1)
            write("wDisableLinkCollisionsAndMenu", 0)
            write("wMenuDisabled", 0)
            write("wDisabledObjects", 0)

        def begin_warp():
            memory[1, link+4:link+7] = [0x0a, 0, 0]
            write("hActiveObjectType", 0)

        def walk(buttons, max_updates, expect_warp):
            for tick in range(1, max_updates + 1):
                write("wKeysPressed", buttons)
                write("wFrameCounter", tick)
                run("updateSpecialObjects")
                run("loadLinkAndCompanionAnimationFrame")
                run("screenTransitionState2")
                run("func_60e9")
                if not read("wScrollMode"):
                    sample(buttons, 1)
                    if not expect_warp:
                        raise RuntimeError(f"Unexpected native transition at update {tick}.")
                    return tick
                sample(buttons, 0)
            if expect_warp:
                raise RuntimeError(f"Native warp not requested: {bytes(memory[1, link+10:link+14]).hex()}.")

        def transfer(group, index, mode, target, tile, destination_mode, updates):
            if (read("wWarpDestGroup"), read("wWarpDestRoom"), read("wWarpTransition")) != (group, index, mode):
                raise RuntimeError("The transition resolved the wrong native source record.")
            begin_warp()
            for update in range(1, updates + 1):
                run("linkState0a")
                if bool(read("wWarpTransition2")) != (update == updates):
                    raise RuntimeError(f"Native handoff timing differed at {update}.")
                sample(0, 2)
            run("applyWarpDest", argument=0)
            room_routines(group < 6)
            run("setEnteredWarpPosition")
            if (read("wActiveGroup"), read("wActiveRoom"), read("wWarpDestPos"), read("wWarpTransition")) != (group, target, tile, destination_mode):
                raise RuntimeError("The transition resolved the wrong native destination record.")
            prepare_link()
            begin_warp()
            run("linkState0a")
            sample(0, 0)

        for label, value in {"wActiveGroup": 5, "wActiveRoom": 0x25, "wLoadedObjectGfxIndex": 3,
                             "wLoadedTilesetLayout": 0xff, "wLinkObjectIndex": 0xd0, "wcc05": 3,
                             "wEnteredWarpPosition": 0xff, "wActiveRing": 0xff, "wLinkHealth": 12,
                             "wLinkMaxHealth": 12}.items():
            write(label, value)
        run("loadPaletteHeader", argument=0x0f)
        room_routines(True)
        run("specialObjectSetOamVariables")
        memory[1, link] = 1
        memory[1, link+4] = 1
        memory[1, link+8] = 0
        memory[1, link+10:link+14] = [0x80, 0x98, 0x80, 0xc8]
        prepare_link()
        run("updateLinkLocalRespawnPosition")
        run("animateLinkStanding")

        entrance = walk(0x40, 35, True)
        transfer(7, 0x0d, 2, 0x10, 0x02, 0xf3, 1)
        walk(0x80, 18, False)
        exit_approach = walk(0x40, 40, True)
        transfer(5, 0x08, 0x33, 0x25, 0x8c, 0x84, 17)
        walk(0, 4, False)
        motion = b"".join(records[i:i + 9] for i in range(0, len(records), 10))
        print(f"Native static stair: {entrance} approach, {exit_approach} climb, {len(records)//10} updates")
        print(f"Motion SHA-256 {sha256(motion).hexdigest()}, with entered tile {sha256(records).hexdigest()}")
        if output is not None:
            output.write_bytes(b"ORSS\x01" + records)
        return records


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ages", type=Path)
    parser.add_argument("--out", type=Path)
    args = parser.parse_args()
    trace(args.ages, args.out)
