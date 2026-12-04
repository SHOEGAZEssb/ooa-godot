#!/usr/bin/env python3
"""Read random enemy placement after tile landings in the original Oracle rooms."""

import argparse
from hashlib import sha256
from importlib.metadata import version
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools"))
from native_lookup import NativeLookup, PINS


def probe(game, rom, address, landing, seed, defeated=0, flight=0):
    group, room = divmod(address, 256)
    with NativeLookup(game, rom, PINS[game]) as native:
        for label, value in {
            "wActiveGroup": group, "wActiveRoom": room, "wLoadedObjectGfxIndex": 3,
            "wLoadedTilesetLayout": 0xff, "wLinkObjectIndex": 0xd0,
            "wScrollMode": 1, "wWarpDestPos": landing, "wScreenTransitionDirection": 1,
        }.items():
            native.write(label, value)
        if game == "ages":
            native.write("wcc05", 3)
        for routine, arg in (
            ("loadPaletteHeader", 0x0f), ("loadScreenMusicAndSetRoomPack", 0), ("loadTilesetData", 0),
            ("loadTilesetGraphics", 0), ("loadTilesetAndRoomLayout", 0), ("loadRoomCollisions", 0),
            ("generateVramTilesWithRoomChanges", 0), ("initializeRoomBoundaryAndLoadAnimations", 0),
        ):
            native.run(routine, argument=arg)

        rng = native.labels["hRng1"][1]
        memory = native.memory
        memory[rng:rng + 2] = seed.to_bytes(2, "little")
        if defeated:
            recent = native.labels["wEnemiesKilledList"][1]
            memory[recent:recent + 2] = [room, defeated]
        native.run("initializeRoom", argument=0)
        actors = [page for page in range(0xd080, 0xe000, 0x100) if memory[1, page]]
        rows = [(memory[1, page+1], memory[1, page+2], (memory[1, page] >> 4) & 7,
                 memory[1, page+11], memory[1, page+13]) for page in actors]
        remaining = int.from_bytes(bytes(memory[rng:rng + 2]), "little")
        print(f"{game} ${address:04x} landing=${landing:02x} seed=${seed:04x} defeated=${defeated:02x}"
              f" rng=${remaining:04x} actors=" + " ".join(
                  f"id=${enemy:02x}:{subtype:02x}/slot{slot}@{x:02x},{y:02x}" for enemy, subtype, slot, y, x in rows))

        if flight:
            native.write("wDisabledObjects", 0)
            trace = bytearray()
            for tick in range(flight):
                native.write("wFrameCounter", tick & 255)
                native.run("setEnemyTargetToLinkPosition")
                native.run("updateEnemies")
                trace.extend(memory[rng:rng + 2])
                for actor in actors:
                    trace.extend(memory[1, actor+10:actor+14])
                    trace.extend(memory[1, actor+i] for i in (4, 6, 9, 0x1e, 0x20))
            print(f"Native flight: {flight} updates, SHA-256 {sha256(trace).hexdigest()}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ages", type=Path)
    parser.add_argument("seasons", type=Path)
    args = parser.parse_args()
    if version("pyboy") != "2.9.0":
        raise RuntimeError("Install the pinned PyBoy 2.9.0 dependency.")
    cases = (
        ("ages", 0x0525, 0x8c, 0x715a, 0),
        ("ages", 0x0525, 0x8c, 0x9983, 0x04),
        ("ages", 0x0525, 0xff, 0x715a, 0),
        ("ages", 0x0525, 0x8c, 0x99b3, 0),
        ("ages", 0x0525, 0xff, 0x99b3, 0),
        ("ages", 0x0525, 0x8c, 0xc27e, 0),
        ("ages", 0x0525, 0xff, 0xc27e, 0),
        ("ages", 0x011d, 0x13, 0x715a, 0),
        ("ages", 0x0042, 0x66, 0x99b3, 0),
        ("seasons", 0x0407, 0x79, 0x715a, 0),
    )
    for game, address, landing, seed, defeated in cases:
        probe(game, getattr(args, game), address, landing, seed, defeated)
    probe("ages", args.ages, 0x0710, 0x02, 0x99b3, flight=650)


if __name__ == "__main__":
    main()
