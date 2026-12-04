"""Read shared sword-enemy kinematics and original Sword Masked Moblin artwork."""

import argparse
from hashlib import sha256
from importlib.metadata import version
from pathlib import Path

from native_lookup import NativeLookup, PINS

# Original fixed anchors in native slot order, indexed by game and room.
FIXTURES = {
    "seasons": (0x00cc, ((0x4a, 1, 0x58, 0x58),)),
    "ages": (0x0441, ((0x20, 0, 0x58, 0x78), (0x20, 0, 0x58, 0xb8),
                      (0x4a, 1, 0x88, 0x78), (0x4a, 1, 0x68, 0x28))),
}
ENEMY_PAGES = tuple(range(0xd000, 0xe000, 0x100))
SIZE = 32


def load_fixed_enemies(native, game, artwork=False):
    room, expected = FIXTURES[game]
    # Boot before setting room variables so cartridge initialization cannot clear them.
    native.run("getChestData")
    for label, value in (("wActiveGroup", room >> 8), ("wActiveRoom", room & 255),
                         ("wLoadedTilesetLayout", 0xff), ("wLinkObjectIndex", 0xd0),
                         ("wRoomStateModifier", 0)):
        native.write(label, value)
    if game == "ages":
        native.write("wcc05", 2)
    if artwork:
        native.run("loadPaletteHeader", argument=9)
    for routine in ("loadScreenMusicAndSetRoomPack", "loadTilesetData", "loadTilesetAndRoomLayout", "loadRoomCollisions"):
        native.run(routine, argument=0)
    if artwork:
        native.run("loadTilesetGraphics", argument=0)
        native.run("generateVramTilesWithRoomChanges", argument=0)
    native.run("refreshObjectGfx", argument=0)
    native.run("parseObjectData", argument=0)

    memory = native.memory
    enemies = tuple(page for page in ENEMY_PAGES if memory[1, page + 0x80])
    anchors = tuple(tuple(memory[1, page + 0x80 + field] for field in (1, 2, 11, 13)) for page in enemies)
    if anchors != expected or enemies != ENEMY_PAGES[:len(expected)]:
        raise RuntimeError(f"Original enemy placement or slot order changed in {game} ${room:04x}: {anchors}, {enemies}.")
    return enemies


def load_red_moblin_group(native):
    native.run("getChestData")
    for label, value in {
        "wActiveGroup": 0, "wActiveRoom": 0x40, "wLoadedObjectGfxIndex": 3,
        "wLoadedTilesetLayout": 0xff, "wLinkObjectIndex": 0xd0, "wcc05": 3,
        "wScrollMode": 8, "wScreenTransitionDirection": 1,
    }.items():
        native.write(label, value)
    for routine, arg in (
        ("loadPaletteHeader", 0x0f), ("loadScreenMusicAndSetRoomPack", 0), ("loadTilesetData", 0),
        ("loadTilesetGraphics", 0), ("loadTilesetAndRoomLayout", 0), ("loadRoomCollisions", 0),
        ("generateVramTilesWithRoomChanges", 0), ("initializeRoomBoundaryAndLoadAnimations", 0), ("initializeRoom", 0),
    ):
        native.run(routine, argument=arg)
    memory = native.memory
    enemies = tuple(page for page in ENEMY_PAGES if memory[1, page + 0x80])
    moblins = tuple((memory[1, page + 0x81], memory[1, page + 0x82],
                     memory[1, page + 0x8b], memory[1, page + 0x8d]) for page in enemies
                    if memory[1, page + 0x81] == 0x4a)
    if moblins != ((0x4a, 0, 0x28, 0x48), (0x4a, 0, 0x38, 0x58)):
        raise RuntimeError(f"Native red Sword Masked Moblin placement changed: {moblins}.")
    return enemies


def code_bytes(native, label, size):
    bank, address = native.labels[label]
    offset = bank * 0x4000 + (address & 0x3fff)
    return native.rom[offset:offset + size]


def motion_arrays(native):
    probes = code_bytes(native, "ecom_sideviewAdjacentWallOffsetTable", 64)
    collision = code_bytes(native, "checkGivenCollision_disallowHoles@specialCollisions", 16)
    angles = code_bytes(native, "pushDirectionData", 64)
    pose_angles = code_bytes(native, "ecom_updateAnimationFromAngle@angleToAnimIndex", 32)
    bank, address = native.labels["objectSpeedTable"]
    offset = bank * 0x4000 + (address & 0x3fff) - 0x50
    velocity = bytearray()
    for speed in (0x14, 0x19):
        for angle in range(32):
            start = offset + speed * 16 + angle * 2
            velocity.extend(native.rom[start:start + 2] + native.rom[start + 16:start + 18])
    sword = code_bytes(native, "partCode1d@table_524d", 16) + code_bytes(native, "partCode1d@table_525d", 4)
    guard = code_bytes(native, "swordEnemy_checkIgnoreCollision@angleBits", 16)
    return probes + collision + angles + pose_angles + velocity + sword + guard


def image(native, x, y):
    memory = native.memory
    native.write("hOamTail", 0)
    native.run("drawAllSpritesUnconditionally", argument=0)
    if native.read("hOamTail") not in (12, 16):
        raise RuntimeError(f"Unexpected Sword Masked Moblin OAM size: {native.read('hOamTail')}.")
    oam = native.labels["wOam"][1]
    memory[0, 0x9800:0x9c00] = [0x7f] * 0x400
    memory[1, 0x9800:0x9c00] = [0] * 0x400
    memory[0, 0x87f0:0x8800] = [0] * 16
    memory[0xff68] = 0x80
    for value in (0x1f, 0x7c):
        memory[0xff69] = value
    memory[0xff6a] = 0x80
    bank, palette_at = native.labels["w2TilesetSprPalettes"]
    for value in memory[bank, palette_at:palette_at + 64]:
        memory[0xff6b] = value
    memory[0xfe00:0xfea0] = list(memory[oam:oam + 160])
    memory[0xff42] = memory[0xff43] = 0
    memory[0xff40] = 0x97
    native.emulator.tick(3, True)
    top, left = y, x - SIZE // 2
    rgb = native.emulator.screen.ndarray[top:top + SIZE, left:left + SIZE, :3].tobytes()
    rgba = b"".join(bytes(4) if rgb[i:i + 3] == b"\xf8\x00\xf8" else rgb[i:i + 3] + b"\xff"
                    for i in range(0, len(rgb), 3))
    if len(rgba) != SIZE * SIZE * 4 or not any(rgba) or rgba[:4] != bytes(4):
        raise RuntimeError("The original Sword Masked Moblin was not separated from the raster mask.")
    return rgba


def capture(game, rom, red=False):
    with NativeLookup(game, rom, PINS[game]) as native:
        enemies = load_red_moblin_group(native) if red else load_fixed_enemies(native, game, artwork=True)
        memory = native.memory
        selected = next(page for page in enemies if memory[1, page + 0x81] == 0x4a)
        for page in enemies:
            if page != selected:
                memory[1, page + 0x80] = 0
        base = selected + 0x80
        x, y = 0x58, 0x58
        memory[1, base + 11], memory[1, base + 13] = y, x
        native.write("wScrollMode", 1)
        native.run("updateEnemies")
        native.run("updateParts")
        if memory[1, 0xd0c1] != 0x1d or memory[1, 0xd0d7] != selected >> 8:
            raise RuntimeError("The native sword was not linked to the retained enemy.")
        hitbox = bytes(memory[1, base + 0x26:base + 0x2a])
        sword_damage = memory[1, 0xd0e8]
        poses = []
        for direction in range(4):
            memory[1, base + 8], memory[1, base + 9] = direction, direction * 8
            native.run("enemySetAnimation", object_page=selected >> 8, argument=direction)
            for frame in range(2):
                native.run("updateParts")
                duration, parameter = memory[1, base + 0x20:base + 0x22]
                if (duration, parameter) != (12, frame):
                    raise RuntimeError(f"Unexpected Sword Masked Moblin pose durations: {(duration, parameter)}.")
                poses.append(image(native, x, y))
                for _ in range(duration):
                    native.run("enemyAnimate", object_page=selected >> 8)
        return b"".join(poses), hitbox, sword_damage, motion_arrays(native)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(FIXTURES))
    parser.add_argument("rom", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--red", action="store_true", help="capture the red subtype in Ages")
    args = parser.parse_args()
    if args.red and args.game != "ages":
        parser.error("--red currently verifies the Ages red fixed group")
    if version("pyboy") != "2.9.0":
        raise RuntimeError("Install the pinned PyBoy 2.9.0 dependency.")
    poses, hitbox, sword, tables = capture(args.game, args.rom, args.red)
    args.output.mkdir(parents=True, exist_ok=True)
    suffix = "-red" if args.red else ""
    file = args.output / f"{args.game}-sword-moblin{suffix}.orsm"
    temp = file.with_suffix(".tmp")
    game_id = 1 if args.game == "ages" else 2
    temp.write_bytes(b"ORSM" + bytes((1, game_id)) + hitbox + bytes((sword,)) + tables + poses)
    temp.replace(file)
    print(f"{args.game}: native poses {sha256(poses).hexdigest()} body={hitbox.hex()} sword={sword:02x}")
    print(f"{args.game}: movement and guard tables {len(tables)} bytes, SHA={sha256(tables).hexdigest()}")


if __name__ == "__main__":
    main()
