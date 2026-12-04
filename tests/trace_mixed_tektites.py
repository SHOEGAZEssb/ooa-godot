"""Measure fixed and random enemy admission in the same original Ages room."""

import argparse
from hashlib import sha256
from importlib.metadata import version
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools"))
from native_lookup import NativeLookup, PINS


def probe(rom, room, seed, direction, defeated=0, show_rows=False):
    with NativeLookup("ages", rom, PINS["ages"]) as native:
        native.run("getChestData")
        for label, value in {
            "wActiveGroup": 0, "wActiveRoom": room, "wLoadedObjectGfxIndex": 3,
            "wLoadedTilesetLayout": 0xff, "wLinkObjectIndex": 0xd0, "wcc05": 3,
            "wScrollMode": 8, "wScreenTransitionDirection": direction,
        }.items():
            native.write(label, value)

        for label, arg in (
            ("loadPaletteHeader", 0x0f), ("loadScreenMusicAndSetRoomPack", 0), ("loadTilesetData", 0),
            ("loadTilesetGraphics", 0), ("loadTilesetAndRoomLayout", 0), ("loadRoomCollisions", 0),
            ("generateVramTilesWithRoomChanges", 0), ("initializeRoomBoundaryAndLoadAnimations", 0),
        ):
            native.run(label, argument=arg)

        rng = native.labels["hRng1"][1]
        memory = native.memory
        memory[rng:rng + 2] = seed.to_bytes(2, "little")
        if defeated:
            recent = native.labels["wEnemiesKilledList"][1]
            memory[recent:recent + 2] = [room, defeated]
        native.run("initializeRoom", argument=0)
        actors = [page for page in range(0xd080, 0xe000, 0x100) if memory[1, page]]
        placements = [
            (memory[1, page + 1], memory[1, page + 2], (memory[1, page] >> 4) & 7,
             memory[1, page + 11], memory[1, page + 13])
            for page in actors
        ]
        if not defeated and tuple(row[0] for row in placements) != (0x4a, 0x4a, 0x30, 0x30):
            raise RuntimeError(f"Ages ${room:02x}: unexpected native mixed room placement {placements}")
        print(f"Ages ${room:04x} seed=${seed:04x} direction={direction} mask=${defeated:02x} "
              f"count={native.read('wNumEnemies')} placements={placements} rng={bytes(memory[rng:rng+2]).hex()}")
        native.write("wScrollMode", 1)
        native.write("wDisabledObjects", 0)
        memory[1, 0xd00a:0xd00e] = [0, 0x68, 0, 0x68]
        output = bytearray()
        for tick in range(1, 385):
            native.write("wFrameCounter", tick & 0xff)
            native.run("setEnemyTargetToLinkPosition")
            native.run("updateEnemies")
            native.run("updateParts")
            row = bytearray(memory[rng:rng+2])
            for page in actors:
                row.append(memory[1, page+1])
                row.extend(memory[1, page+offset] for offset in (4, 6, 7, 9, 10, 11, 12, 13, 14, 15, 0x20, 0x21))
            linked_swords = [slot for slot in range(16) if memory[1, 0xd0c0 + slot * 0x100]
                             and memory[1, 0xd0c1 + slot * 0x100] == 0x1d]
            row.append(len(linked_swords))
            for slot in linked_swords:
                page = 0xd0c0 + slot * 0x100
                row.extend((slot, memory[1, page+11], memory[1, page+13], memory[1, page+0x26], memory[1, page+0x27]))
            output.extend(row)
            if show_rows:
                print(f"{tick:03d} {row.hex()}")
        print(f"Native mixed trace {sha256(output).hexdigest()}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ages", type=Path)
    parser.add_argument("--rows", action="store_true")
    args = parser.parse_args()
    if version("pyboy") != "2.9.0":
        raise RuntimeError("Install the pinned PyBoy 2.9.0 dependency.")
    for room, seed, direction, mask in ((0x40, 0x715a, 1, 0), (0x42, 0x99b3, 0, 0),
                                         (0x60, 0xc27e, 3, 0), (0x40, 0x715a, 1, 0x0a)):
        probe(args.ages, room, seed, direction, mask, args.rows)


if __name__ == "__main__":
    main()
