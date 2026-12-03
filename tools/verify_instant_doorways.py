"""Capture two native ordinary instant doorway walks, including fractional coordinates."""
import argparse
import struct
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS

FIXTURES = {
    "ages": (0x8d, 0x26, 0x24, 0x02, 0x00, "ages-instant-doorway.orde"),
    "seasons": (0xd4, 0x54, 0x04, 0x00, 0x03, "seasons-instant-doorway.orde"),
}
LINK = 0xd000

def capture(game, rom, directory):
    start, tile, target, request_index, modifier, name = FIXTURES[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        native.run("getChestData")
        for label, value in {
            "wActiveGroup": 0, "wActiveRoom": start, "wRoomStateModifier": modifier,
            "wLoadedTilesetLayout": 0xff, "wLinkObjectIndex": LINK >> 8,
            "wScrollMode": 1, "wMenuDisabled": 0, "wLinkGrabState": 0,
        }.items():
            native.write(label, value)
        native.write("wLoadedObjectGfxIndex" if game == "seasons" else "wcc05", 3 if game == "seasons" else 1)
        for label, argument in (
            ("loadPaletteHeader", 0x0f), ("loadScreenMusicAndSetRoomPack", 0),
            ("loadTilesetData", 0), ("loadTilesetGraphics", 0), ("loadDungeonLayout", 0),
            ("loadTilesetAndRoomLayout", 0), ("loadRoomCollisions", 0),
            ("initializeRoomBoundaryAndLoadAnimations", 0), ("initializeRoom", 0),
        ):
            native.run(label, argument=argument)
        native.write("wScrollMode", 1)
        native.write("wLinkHealth", 12)
        native.write("wLinkMaxHealth", 12)
        native.write("wEnteredWarpPosition", tile)
        m = native.memory
        m[1, LINK] = 1
        m[1, LINK+4:LINK+6] = [1, 0]
        m[1, LINK+8] = 2
        m[1, LINK+10:LINK+16] = [0x19, (tile & 0xf0) + 11, 0x31, (tile & 15) * 16 + 8, 0, 0]
        m[1, LINK+0x24] = 0x80
        m[1, LINK+0x26:LINK+0x28] = [6, 6]
        native.run("specialObjectSetOamVariables", argument=0)
        native.run("animateLinkStanding", argument=0)

        trace = bytearray()

        def sample(key, locked):
            trace.extend(bytes((key, native.read("wActiveRoom"))) +
                         bytes(m[1, LINK+10:LINK+14]) + bytes((m[1, LINK+8], int(locked))))

        for index, key in enumerate([0x80] * 5 + [0x40] * 5):
            native.write("wKeysPressed", key)
            for label in ("updateSpecialObjects", "func_60e9", "updateCamera"):
                native.run(label)
            blocked = native.read("wScrollMode") == 0
            sample(key, blocked)
            if blocked != (index == 9):
                raise RuntimeError(f"{game}: original doorway accepted the wrong approach update {index+1}.")
        fields = [native.read(field) for field in ("wWarpDestGroup", "wWarpDestRoom", "wWarpTransition")]
        if fields != [4, request_index, 4]:
            raise RuntimeError(f"{game}: original door chose unexpected source fields {fields}.")
        native.write("wKeysPressed", 0)
        native.run("updateSpecialObjects")
        if native.read("wWarpTransition2") != 1:
            raise RuntimeError(f"{game}: instant warp did not hand off after one update.")
        sample(0, True)

        for label in ("applyWarpDest", "loadTilesetData", "loadTilesetGraphics", "loadDungeonLayout",
                      "loadTilesetAndRoomLayout", "loadRoomCollisions", "initializeRoomBoundaryAndLoadAnimations",
                      "setEnteredWarpPosition"):
            native.run(label, argument=0)
        native.write("wScrollMode", 1)
        native.write("wLinkForceState", 0)
        native.write("wWarpTransition2", 0)
        m[1, LINK+4:LINK+7] = [0x0a, 0, 0]
        if native.read("wActiveRoom") != target or native.read("wWarpTransition") != 0x93:
            raise RuntimeError(f"{game}: original door chose the wrong destination.")
        for tick in range(1, 30):
            native.run("linkState0a")
            native.run("updateCamera")
            locked = m[1, LINK+4] == 0x0a
            sample(0, locked)
            if locked != (tick < 29):
                raise RuntimeError(f"{game}: original lock ended on a different walk-in update.")
        position = bytes(m[1, LINK+10:LINK+14])
        if position != bytes.fromhex("19953178"):
            raise RuntimeError(f"{game}: fractional walk-in changed: {position.hex()}.")
        # Follow the same native room session back through its bottom edge.
        native.write("wScreenTransitionState", 2)
        for tick in range(1, 22):
            native.write("wKeysPressed", 0x80)
            for label in ("updateSpecialObjects", "screenTransitionState2", "func_60e9"):
                native.run(label)
            blocked = native.read("wScrollMode") == 0
            sample(0x80, blocked)
            if blocked != (tick == 21):
                raise RuntimeError(f"{game}: bottom-edge departure triggered on a different native sample.")
        fields = [native.read(field) for field in ("wWarpDestGroup", "wWarpDestRoom", "wWarpTransition")]
        if fields != [0, 1 if game == "ages" else 0, 0x53]:
            raise RuntimeError(f"{game}: reverse door chose unexpected source fields {fields}.")
        native.write("wKeysPressed", 0)
        for tick in range(1, 18):
            native.run("updateSpecialObjects")
            sample(0, True)
            if native.read("wWarpTransition2") != int(tick == 17):
                raise RuntimeError(f"{game}: reverse exit handoff did not match update 17.")
        for label in ("applyWarpDest", "loadTilesetData", "loadTilesetGraphics", "loadDungeonLayout",
                      "loadTilesetAndRoomLayout", "loadRoomCollisions", "initializeRoomBoundaryAndLoadAnimations",
                      "setEnteredWarpPosition"):
            native.run(label, argument=0)
        native.write("wScrollMode", 1)
        native.write("wLinkForceState", 0)
        native.write("wWarpTransition2", 0)
        m[1, LINK+4:LINK+7] = [0x0a,0,0]
        native.run("linkState0a")
        sample(0, False)
        position = bytes(m[1, LINK+10:LINK+14])
        expected = bytes.fromhex("19283168" if game == "ages" else "19583148")
        if native.read("wActiveRoom") != start or position != expected or m[1, LINK+8] != 2 or (
                native.read("wEnteredWarpPosition") != tile or native.read("wWarpTransition") != 0x81):
            raise RuntimeError(f"{game}: native return landing and facing differed.")
        # Link remains on the original entrance tile. It cannot immediately
        # bounce back through the door until he steps away.
        for _ in range(4):
            native.run("updateSpecialObjects")
            native.run("func_60e9")
            if native.read("wScrollMode") == 0:
                raise RuntimeError(f"{game}: native door re-triggered on arrival.")
            sample(0, False)

    path = directory / name
    path.write_bytes(b"ORDE\x01" + trace[:40*8])
    path.with_name(f"{game}-doorway-roundtrip.orde").write_bytes(b"ORDE\x02" + struct.pack("<H", len(trace)//8) + trace)
    print(f"{game}: {len(trace)//8} original round-trip updates, SHA256={sha256(trace).hexdigest()}")

if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ages", type=Path)
    parser.add_argument("seasons", type=Path)
    parser.add_argument("packs", type=Path)
    args = parser.parse_args()
    for game in PINS:
        capture(game, getattr(args, game), args.packs)
