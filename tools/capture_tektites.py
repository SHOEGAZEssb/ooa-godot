"""Capture ordinary Ages Tektite poses and leap velocity from the pinned ROM."""

import argparse
from hashlib import sha256
from importlib.metadata import version
from pathlib import Path

from native_lookup import NativeLookup, PINS

PAGES = tuple(range(0xd000, 0xe000, 0x100))
FIXTURES = {
    # Subtype, native Y and X for each independently admitted actor.
    0x0031: ((0, 0x18, 0x68),),
    0x0119: ((1, 0x58, 0x58), (0, 0x58, 0x38)),
}


def load_tektites(native, room, load_art=False):
    native.run("getChestData")
    for label, value in (("wActiveGroup", room >> 8), ("wActiveRoom", room & 255),
                         ("wLoadedTilesetLayout", 0xff), ("wLinkObjectIndex", 0xd0), ("wcc05", 2)):
        native.write(label, value)
    if load_art:
        native.run("loadPaletteHeader", argument=0x0f)
    for name in ("loadScreenMusicAndSetRoomPack", "loadTilesetData", "loadTilesetAndRoomLayout", "loadRoomCollisions"):
        native.run(name, argument=0)
    if load_art:
        native.run("loadTilesetGraphics", argument=0)
    for name in ("initializeRoomBoundaryAndLoadAnimations", "refreshObjectGfx", "clearEnemies", "parseObjectData"):
        native.run(name, argument=0)
    memory = native.memory
    slots = [page + 0x80 for page in PAGES if memory[1, page + 0x80] and memory[1, page + 0x81] == 0x30]
    anchors = tuple(tuple(memory[1, base + i] for i in (2, 11, 13)) for base in slots)
    if anchors != FIXTURES[room]:
        raise RuntimeError(f"Ages ${room:04x}: the original loader produced unexpected Tektites {anchors}.")
    return slots


def sprite(native, x, y):
    memory = native.memory
    native.write("hOamTail", 0)
    native.run("drawAllSpritesUnconditionally", argument=0)
    if native.read("hOamTail") != 8:
        raise RuntimeError("The original Tektite did not draw two sprite entries.")
    oam = native.labels["wOam"][1]
    bank, palette = native.labels["w2TilesetSprPalettes"]
    memory[0, 0x9800:0x9c00] = [0x7f] * 0x400
    memory[1, 0x9800:0x9c00] = [0] * 0x400
    memory[0, 0x87f0:0x8800] = [0] * 16
    memory[0xff68] = 0x80
    for value in (0x1f, 0x7c):
        memory[0xff69] = value
    memory[0xff6a] = 0x80
    for value in memory[bank, palette:palette + 64]:
        memory[0xff6b] = value
    memory[0xfe00:0xfea0] = list(memory[oam:oam + 160])
    memory[0xff42] = memory[0xff43] = 0
    memory[0xff40] = 0x97
    native.emulator.tick(3, True)
    rgb = native.emulator.screen.ndarray[y:y + 32, x - 16:x + 16, :3].tobytes()
    rgba = b"".join(bytes(4) if rgb[i:i+3] == b"\xf8\0\xf8" else rgb[i:i+3] + b"\xff"
                    for i in range(0, len(rgb), 3))
    if len(rgba) != 4096 or not any(rgba) or rgba[:4] != bytes(4):
        raise RuntimeError("The original Tektite did not separate from the CGB background mask.")
    return rgba


def capture(rom):
    with NativeLookup("ages", rom, PINS["ages"]) as native:
        output = bytearray(b"ORTK\x01\x01")
        bank, address = native.labels["objectSpeedTable"]
        start = bank * 0x4000 + (address & 0x3fff) - 0x50 + 0x32 * 16
        for angle in range(32):
            at = start + angle * 2
            output.extend(native.rom[at:at+2] + native.rom[at+16:at+18])
        for room, index in ((0x0031, 0), (0x0119, 0)):
            slots = load_tektites(native, room, load_art=True)
            slot = slots[index]
            for other in slots:
                if other != slot:
                    native.memory[1, other] = 0
            memory = native.memory
            native.write("wScrollMode", 1)
            native.run("updateEnemies")
            x, y = memory[1, slot + 0x0d], memory[1, slot + 0x0b]
            output.extend(memory[1, slot + field] for field in (0x26, 0x27, 0x28, 0x29))
            for animation in (1, 2):
                native.run("enemySetAnimation", object_page=slot >> 8, argument=animation)
                output.extend(sprite(native, x, y))
        return output


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ages", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    if version("pyboy") != "2.9.0":
        raise RuntimeError("Install the pinned PyBoy 2.9.0 dependency.")
    pack = capture(args.ages)
    args.output.mkdir(parents=True, exist_ok=True)
    file = args.output / "ages-tektite.ortk"
    temp = file.with_suffix(".tmp")
    temp.write_bytes(pack)
    temp.replace(file)
    print(f"Native Tektite pack: {len(pack)} bytes, SHA={sha256(pack).hexdigest()}")


if __name__ == "__main__":
    main()
