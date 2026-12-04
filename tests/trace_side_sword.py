#!/usr/bin/env python3
"""Measure native L1 sword taps in a dry Ages side-view passage."""

import argparse
from hashlib import sha256
from io import BytesIO
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools"))
from native_lookup import NativeLookup, PINS


def probe(rom, show_rows=False):
    with NativeLookup("ages", rom, PINS["ages"]) as native:
        read, write, run = native.read, native.write, native.run
        memory = native.memory
        player = 0xd000
        for label, value in {
            "wActiveGroup": 7, "wActiveRoom": 0x10, "wLoadedObjectGfxIndex": 3,
            "wLoadedTilesetLayout": 0xff, "wLinkObjectIndex": 0xd0, "wcc05": 3,
            "wScrollMode": 1, "wWarpDestPos": 2, "wScreenTransitionState": 2,
            "wLinkHealth": 12, "wLinkMaxHealth": 12, "wActiveRing": 0xff,
        }.items():
            write(label, value)
        for routine, arg in (
            ("loadPaletteHeader", 0x0f), ("loadScreenMusicAndSetRoomPack", 0), ("loadTilesetData", 0),
            ("loadTilesetGraphics", 0), ("loadTilesetAndRoomLayout", 0), ("loadRoomCollisions", 0),
            ("generateVramTilesWithRoomChanges", 0), ("initializeRoomBoundaryAndLoadAnimations", 0),
            ("initializeRoom", 0), ("specialObjectSetOamVariables", 0),
        ):
            run(routine, argument=arg)
        actors = [page for page in range(0xd080, 0xe000, 0x100) if memory[1, page] and memory[1, page+1] == 0x32]
        if len(actors) != 3:
            raise RuntimeError("The original side room no longer admits three Keese.")
        for other in actors[1:]:
            memory[1, other] = 0
        write("wNumEnemies", 1)
        actor = actors[0]
        run("updateEnemies")
        memory[1, player] = 1
        memory[1, player+4] = 1
        memory[1, player+8] = 1
        memory[1, player+0x24] = 0x80
        memory[1, player+0x26:player+0x28] = [6, 6]
        memory[1, player+0x29] = 1
        run("animateLinkStanding")
        snapshot = BytesIO()
        native.emulator.save_state(snapshot)


        for name, x, y, foe_x, foe_y, initial_facing in (
            ("floor-hit", 0x7880, 0x4980, 0x8880, 0x4980, 1),
            ("floor-miss", 0x7880, 0x4980, 0xa880, 0x4980, 1),
            ("ladder-tap", 0x2880, 0x2880, 0x2880, 0x1880, 0),
        ):
            snapshot.seek(0)
            native.emulator.load_state(snapshot)
            memory[1, player+8] = initial_facing
            memory[1, player+10:player+14] = list(y.to_bytes(2, "little") + x.to_bytes(2, "little"))
            memory[1, actor+10:actor+14] = list(foe_y.to_bytes(2, "little") + foe_x.to_bytes(2, "little"))
            write("wSwordLevel", 1)
            write("wInventoryA", 5)
            data = bytearray()
            for tick in range(60):
                write("wKeysPressed", int(tick == 0))
                write("wFrameCounter", tick)
                run("updateSpecialObjects")
                run("updateItems")
                run("setEnemyTargetToLinkPosition")
                run("updateEnemies")
                run("updateParts")
                run("loadLinkAndCompanionAnimationFrame")
                run("updateItemsPost")
                run("checkEnemyAndPartCollisionsIfTextInactive")
                weapon = native.labels["w1WeaponItem.enabled"][1]
                smoke = next((address for address in range(0xd0c0,0xe000,0x100)
                              if memory[1,address] and memory[1,address+1] == 2), None)
                row = bytes(memory[1, player+10:player+14]) + bytes((
                    read("wLinkHealth"), memory[1,player+8], int(read("wLinkInAir") != 0),
                    int(memory[1,weapon] != 0), memory[1,weapon+0x24],
                    int(memory[1,actor] != 0), memory[1,actor+0x29], memory[1,actor+0x2d],
                    read("wNumEnemies"), int(smoke is not None)))
                data.extend(row)
                if show_rows:
                    print(f"{name} {tick:02} {row.hex()}")
            print(f"{name}: 60 updates, SHA-256 {sha256(data).hexdigest()}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ages", type=Path)
    parser.add_argument("--rows", action="store_true")
    args = parser.parse_args()
    probe(args.ages, args.rows)
