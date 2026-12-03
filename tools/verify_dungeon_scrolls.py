"""Capture paired ordinary dungeon scrolls from the original games."""
import argparse
from hashlib import sha256
import struct
from pathlib import Path
from native_lookup import NativeLookup, PINS

def capture(game, rom, source, target, key, sx, sy, direction):
    with NativeLookup(game, rom, PINS[game]) as native:
        def run(*labels):
            for label in labels:
                native.run(label, argument=0)
        read, write, m = native.read, native.write, native.memory
        native.run("getChestData")
        for label, value in {
            "wActiveGroup": source >> 8, "wActiveRoom": source & 255, "wRoomStateModifier": 0,
            "wLoadedTilesetLayout": 0xff, "wLinkObjectIndex": 0xd0, "wScrollMode": 1,
            "wMenuDisabled": 0, "wLinkGrabState": 0,
        }.items():
            write(label, value)
        write("wLoadedObjectGfxIndex" if game == "seasons" else "wcc05", 3 if game == "seasons" else 1)
        native.run("loadPaletteHeader", argument=0x0f)
        run("loadScreenMusicAndSetRoomPack", "loadTilesetData", "loadTilesetGraphics", "loadDungeonLayout",
            "loadTilesetAndRoomLayout", "loadRoomCollisions", "generateVramTilesWithRoomChanges",
            "initializeRoomBoundaryAndLoadAnimations", "initializeRoom", "specialObjectSetOamVariables")
        m[1, 0xd000] = 1
        m[1, 0xd004:0xd006] = [1,0]
        m[1, 0xd008] = direction
        m[1, 0xd00a:0xd010] = [0,sy,0,sx,0,0]
        m[1, 0xd024] = 0x80
        m[1, 0xd026:0xd028] = [6,6]
        write("wScrollMode", 1)
        write("wScreenTransitionState", 2)
        write("wLinkHealth", 12)
        write("wLinkMaxHealth", 12)
        write("wEnteredWarpPosition", 0xff)
        run("resetCamera", "animateLinkStanding")
        def position():
            return bytes(m[1,0xd00a:0xd00e])
        approach = bytearray()
        for tick in range(1, 61):
            write("wKeysPressed", key)
            run("updateSpecialObjects", "screenTransitionState2","func_60e9")
            requested = bool(read("wScrollMode") & 4)
            approach.extend(position() + bytes((requested,)))
            if requested:
                break
        else:
            raise RuntimeError(f"{game}: room ${source:04x} never reached the expected edge.")
        if read("wScreenTransitionDirection") != direction:
            raise RuntimeError("The original room chose a different scroll direction.")
        run("getNextActiveRoom","loadScreenMusic","loadTilesetData")
        if read("wActiveRoom") != (target & 255):
            raise RuntimeError("The original floor chose a different room.")
        write("wLoadingRoom",target & 255)
        write("wScrollMode",8)
        run("loadTilesetAndRoomLayout","loadRoomCollisions","generateVramTilesWithRoomChanges")
        trace = bytearray()
        for tick in range(1,65):
            native.memory[0xffa3] = 0
            if read("wPaletteThread_mode") > 0x0e:
                write("wPaletteThread_mode",0)
            run(f"screenTransitionState{read('wScreenTransitionState')}")
            state = read("wScreenTransitionState")
            frame = position() + bytes((read("hCameraX"),read("hCameraY"),read("wGfxRegs2.SCY"),state,read("wScrollMode")))
            trace.extend(frame)
            if state == 2:
                break
        expected = 44 if direction in (0, 2) else 56
        if tick != expected:
            raise RuntimeError("The original dungeon scroll duration changed.")
        print(f"{game} ${source:04x} to ${target:04x}: {len(approach)//5} ordinary updates, "
              f"{tick} scroll updates; SHA256={sha256(trace).hexdigest()}")
        return struct.pack("<HHBBBBBB", source, target, key, sx, sy, direction, len(approach)//5, tick) + approach + trace

if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ages", type=Path)
    parser.add_argument("seasons", type=Path)
    parser.add_argument("packs", type=Path)
    args = parser.parse_args()
    fixtures = {
        "ages": [(0x402, 0x403, 0x80, 0x78, 0xa0, 2), (0x403, 0x402, 0x40, 0x78, 0x18, 0)],
        "seasons": [(0x56f, 0x570, 0x10, 0xe0, 0x68, 1), (0x570, 0x56f, 0x20, 0x10, 0x68, 3)],
    }
    for game, cases in fixtures.items():
        payload = b"".join(capture(game, getattr(args,game), *case) for case in cases)
        (args.packs / (game + "-dungeon-scroll.orld")).write_bytes(b"ORLD" + bytes((1, 1 if game == "ages" else 2, len(cases))) + payload)
