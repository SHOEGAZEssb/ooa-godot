"""Verify the original room-map chest trigger and capture its treasure sprite."""
import argparse
from hashlib import sha256
from pathlib import Path

from native_sprite_capture import capture_sprite
from verify_random_stalfos import probe

def verify(native, tile, output):
    memory = native.memory
    at_tile = native.labels["wRoomLayout"][1] + tile
    drop = native.labels["w1ReservedInteraction0"][1]
    flags = native.labels["wGroup4RoomFlags"][1] + native.read("wActiveRoom")
    if memory[at_tile] != 0xf1 or native.read("wDungeonIndex") != 1 or memory[flags] != 0x10:
        raise RuntimeError("The original chest fixture was not ready.")
    memory[1, 0xd000+8] = 0
    memory[1, 0xd000+10:0xd000+14] = [0, 0x62, 0, 0x78]
    native.write("w1Link.adjacentWallsBitset", 0xc0)
    native.write("wGameKeysJustPressed", 1)
    native.emulator.register_file.C = tile
    native.run("nextToChestTile")
    if memory[at_tile] != 0xf0 or memory[flags] != 0x30 or bytes(memory[1,drop:drop+4]) != b"\x81\x60\x33\x02":
        raise RuntimeError("The original tile, award flag or map descriptor did not match.")

    native.write("wGameKeysJustPressed", 0)
    for tick in range(16):
        native.write("wFrameCounter", tick)
        native.run("updateInteractions")
        if tick < 15 and (native.read("wTextIsActive") or native.read("wDungeonMaps")):
            raise RuntimeError(f"The original awarded the map early at update {tick+1}.")
    text = native.read("wTextIndexH") << 8 | native.read("wTextIndexL")
    if not native.read("wTextIsActive") or native.read("wDungeonMaps") != 2 or text != 0x0418 or (
            bytes(memory[1,drop+10:drop+14]) != b"\x00\x54\x00\x78"):
        raise RuntimeError("The original map award did not match on update 16.")

    graphics = memory[1,drop+2]
    if output is not None:
        art = capture_sprite(native, drop)
        path = output / f"seasons-treasure-{graphics:02x}.orti"
        path.write_bytes(b"ORTI\x01" + bytes((graphics,)) + art)
        print(f"Native map OBJ {graphics:02x} SHA256={sha256(art).hexdigest()}")
        memory[1, 0xd000] = 1
        memory[1, 0xd000+4] = 1
        memory[1, 0xd000+0x1a] = 0xc1
        memory[1, 0xd000+0x24] = 0x80
        native.write("wLinkHealth", 12)
        native.write("wLinkMaxHealth", 12)
        native.run("specialObjectSetOamVariables", argument=0)
        native.run("linkState04")
        native.run("loadLinkAndCompanionAnimationFrame")
        link_art = capture_sprite(native, 0xd000)
        (output / "seasons-link-hold-two-hands.orlp").write_bytes(b"ORLP\x01" + link_art)
        print(f"Native Link hold pose SHA256={sha256(link_art).hexdigest()}")


    native.write("wTextIsActive", 0)
    native.run("updateInteractions")
    if memory[1,drop] or native.read("wDisabledObjects") or native.read("wDisableLinkCollisionsAndMenu"):
        raise RuntimeError("The original map text did not release control.")
    print("Native room chest: $f0 and flag $20 on open; map bit $02 and text $0418 on update 16; control restored on close.")

if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    probe(args.rom, 0x715a, 0, after_clear=lambda native, tile: verify(native, tile, args.art_directory))
