"""Verify native room admission and capture ordinary Seasons Stalfos poses."""
import argparse
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprite

def probe(source, seed, direction, output=None, after_clear=None):
    with NativeLookup("seasons", source, PINS["seasons"]) as native:
        native.run("getChestData")
        for label, value in {
            "wActiveGroup": 4,
            "wActiveRoom": 0x19,
            "wLoadedObjectGfxIndex": 3,
            "wLoadedTilesetLayout": 0xff,
            "wLinkObjectIndex": 0xd0,
            "wScrollMode": 8,
            "wScreenTransitionDirection": direction,
        }.items():
            native.write(label, value)

        for label, arg in (
            ("loadPaletteHeader", 0x0f), ("loadScreenMusicAndSetRoomPack", 0),
            ("loadTilesetData", 0), ("loadTilesetGraphics", 0), ("loadDungeonLayout", 0),
            ("loadTilesetAndRoomLayout", 0), ("loadRoomCollisions", 0),
            ("generateVramTilesWithRoomChanges", 0), ("initializeRoomBoundaryAndLoadAnimations", 0),
        ):
            native.run(label, argument=arg)

        rng = native.labels["hRng1"][1]
        memory = native.memory
        memory[rng:rng + 2] = seed.to_bytes(2, "little")
        native.run("initializeRoom", argument=0)
        rooms = [page for page in range(0xd080, 0xe000, 0x100) if memory[1,page] and memory[1,page+1] == 0x31]
        placements = bytes(v for page in rooms for v in (memory[1,page] >> 4 & 7, memory[1,page+11], memory[1,page+13]))
        print(f"seed={seed:04x} dir={direction} count={native.read('wNumEnemies')} placements={placements.hex()} rng={bytes(memory[rng:rng+2]).hex()}")
        script = [(hex(page), hex(memory[1,page+2])) for page in range(0xd040,0xe000,0x100) if memory[1,page] and memory[1,page+1] == 0x12]
        print(f"script={script}")
        native.write("wScrollMode", 1)
        native.write("wDisabledObjects", 0)
        memory[1, 0xd00a:0xd00e] = [0,0xa6,0,0x78]
        frames = bytearray()
        poses = {}
        native.run("loadCommonGraphics", argument=0)
        for tick in range(96):
            native.write("wFrameCounter", tick)
            native.run("setEnemyTargetToLinkPosition")
            native.run("updateEnemies")
            frames.extend(memory[rng:rng+2])
            for page in rooms:
                frames.extend(memory[1, page+10:page+14])
                frames.extend(memory[1,page+offset] for offset in (4,6,9,0x26,0x27,0x28,0x29))
            if output is not None:
                obj = rooms[0]
                pose = memory[1, obj+0x1e]
                if pose not in poses:
                    poses[pose] = capture_sprite(native, obj)
        if output is not None:
            # One original body hit supplies the actual response bytes for
            # this species; art and mechanics remain independent of placement.
            first = rooms[0]
            x, y = memory[1,first + 13], memory[1,first + 11]
            link = 0xd000
            native.write("wLinkHealth", 12)
            native.write("wLinkMaxHealth", 12)
            native.write("wActiveRing", 0xff)
            memory[1, link] = 1
            memory[1, link+4:link+6] = [1, 0]
            memory[1, link+10:link+14] = [0, y, 0, x+8]
            memory[1, link+0x24] = 0x80
            memory[1, link+0x26:link+0x28] = [6, 6]
            native.run("checkEnemyAndPartCollisionsIfTextInactive")
            hit = bytes(memory[1, link+0x2b:link+0x2e])
            body = bytes(memory[1, first+0x26:first+0x29]) + bytes((hit[0], hit[2]))
            if body != bytes.fromhex("0606fc220f"):
                raise RuntimeError(f"Original Stalfos contact profile mismatch: {body.hex()}")
            if len(poses) != 2:
                raise RuntimeError(f"Expected two original Stalfos poses, got {len(poses)}")
            payload = b"".join(poses.values())
            output.write_bytes(b"ORSA\x01" + body + payload)
            print(f"Native Seasons Stalfos pose SHA256={sha256(payload).hexdigest()}")
        print(f"SHA256={sha256(frames).hexdigest()} first={frames[:2+11*len(rooms)].hex()}")
        if seed == 0x715a:
            # Give the native chamber its ordinary defeat parts without
            # depending on a human's sword positioning or damage timing.
            native.run("updateInteractions")
            actor = script[0][0]
            chest_page = int(actor, 16)
            tile = memory[1,chest_page+13] >> 4 | memory[1,chest_page+11] & 0xf0
            at_tile = native.labels["wRoomLayout"][1] + tile
            for page in rooms:
                native.write("hActiveObject", page >> 8)
                native.write("hActiveObjectType", 0x80)
                native.run("enemyDie", object_page=page >> 8)
            clear = reveal = None
            for tick in range(90):
                native.write("wFrameCounter", tick)
                if clear is None and native.read("wNumEnemies") == 0:
                    clear = tick
                native.run("updateInteractions")
                native.run("updateParts")
                if reveal is None and memory[at_tile] == 0xf1:
                    reveal = tick
            if clear is None or reveal is None or reveal - clear != 33 or tile != 0x57:
                raise RuntimeError(f"Native defeat did not reveal its chest: {clear=}, {reveal=}")
            print(f"Native room clear-to-chest delay: {reveal-clear} updates (tile ${tile:02x})")
            if after_clear is not None:
                after_clear(native, tile)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art", type=Path)
    args = parser.parse_args()
    for seed, direction in ((0x715a, 0), (0x99b3, 1), (0xc27e, 3)):
        probe(args.rom, seed, direction, args.art if seed == 0x715a else None)
