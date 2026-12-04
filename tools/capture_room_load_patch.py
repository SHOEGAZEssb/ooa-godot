"""Measure conditional overworld graphics and collision edits with the native loader."""
from io import BytesIO
import struct
import zlib


def overworld_load(native, group, room, variant, room_flags):
    native.run("getChestData")
    native.write("wActiveGroup", group)
    native.write("wActiveRoom", room)
    native.write("wRoomStateModifier", variant)
    native.write("wLoadedTilesetLayout", 0xff)
    native.memory[native.labels["wGroup0RoomFlags"][1] + room] = room_flags
    native.run("loadPaletteHeader", argument=0x0f)
    for routine in ("loadScreenMusicAndSetRoomPack", "loadTilesetData", "loadTilesetGraphics",
                    "loadTilesetAndRoomLayout", "loadRoomCollisions", "generateVramTilesWithRoomChanges"):
        native.run(routine)


def native_room_background(native):
    memory = native.memory
    state = BytesIO()
    native.emulator.save_state(state)
    for bank, label in ((0, "w3VramTiles"), (1, "w3VramAttributes")):
        source_bank, start = native.labels[label]
        memory[bank, 0x9800:0x9a00] = list(memory[source_bank, start:start + 512])
    bank, start = native.labels["w2TilesetBgPalettes"]
    memory[0xff68] = 0x80
    for value in memory[bank, start:start + 64]:
        memory[0xff69] = value
    memory[0xff42] = memory[0xff43] = 0
    memory[0xff40] = 0x81
    native.emulator.tick(3, True)
    image = native.emulator.screen.ndarray[:128, :160, :3].tobytes()
    state.seek(0)
    native.emulator.load_state(state)
    return image


def native_room_palette_indices(native):
    """Read palette and two-bit color from the original signed CGB tile map."""
    memory = native.memory
    tiles_bank, tiles_start = native.labels["w3VramTiles"]
    attrs_bank, attrs_start = native.labels["w3VramAttributes"]
    result = bytearray(160 * 128)
    for y in range(128):
        for x in range(160):
            cell = (y >> 3) * 32 + (x >> 3)
            tile = memory[tiles_bank, tiles_start + cell]
            attr = memory[attrs_bank, attrs_start + cell]
            row = (y & 7) ^ (7 if attr & 0x40 else 0)
            bit = (7 - (x & 7)) ^ (7 if attr & 0x20 else 0)
            address = 0x9000 + (tile if tile < 128 else tile - 256) * 16 + row * 2
            bank = int(bool(attr & 8))
            low, high = memory[bank, address:address + 2]
            result[y * 160 + x] = ((attr & 7) << 2) | ((high >> bit & 1) << 1) | (low >> bit & 1)
    return bytes(result)


def read_collision(native):
    start = native.labels["wRoomCollisions"][1]
    return bytes(native.memory[start:start + 192])


def pack_difference(game, room, variant, flag, active, baseline, active_collision, baseline_collision, palette_indices=None, baseline_indices=None):
    width, height = 160, 128
    clip = []
    packed = bytearray()

    def strip(rgb, x, y, w):
        start = (y * width + x) * 3
        return rgb[start:start + w * 3]

    def changed(x, y):
        for row in range(y, y + 8):
            if strip(active, x, row, 8) != strip(baseline, x, row, 8):
                return True
            if palette_indices is not None and baseline_indices is not None:
                at = row * width + x
                if palette_indices[at:at + 8] != baseline_indices[at:at + 8]:
                    return True
        return False

    # Compare indices as well: equal colors in the initial palette can
    # diverge during a scripted palette change.
    for y in range(0, height, 8):
        x = 0
        while x < width:
            start = x
            while x < width and changed(x, y):
                x += 8
            if x == start:
                x += 8
                continue
            clip.append((start, y, x - start, 8))
            for ry in range(y, y + 8):
                row = strip(active, start, ry, x - start)
                for r, g, b in zip(row[0::3], row[1::3], row[2::3]):
                    packed.extend(struct.pack("<H", (r >> 3) << 11 | (g >> 2) << 5 | b >> 3))
            if palette_indices is not None:
                for ry in range(y, y + 8):
                    at = ry * width + start
                    packed.extend(palette_indices[at:at + x - start])
    collisions = [(index, value) for index, value in enumerate(active_collision[:128])
                  if index & 15 < 10 and value != baseline_collision[index]]
    header = struct.pack("<4sBBBBBBBBB", b"ORVP", 3 if palette_indices is not None else 2, game, 0, room, variant, flag, 1, len(clip), len(collisions))
    return header + b"".join(bytes(rect) for rect in clip) + b"".join(bytes(cell) for cell in collisions) + zlib.compress(packed, 8)


def isolated_actor_sprite(native, chosen, x, y):
    """Render a single actor through the original OAM and PPU routines."""
    memory = native.memory
    state = BytesIO()
    native.emulator.save_state(state)
    for page in range(0xd000, 0xe000, 0x100):
        for part in (0x1a, 0x5a):
            address = page + part
            if address != chosen + 0x1a:
                memory[1, address] = 0
    oam = native.labels["wOam"][1]
    memory[oam:oam + 160] = [0] * 160
    native.write("hOamTail", 0)
    native.write("hCameraX", 0)
    native.write("hCameraY", 0)
    native.write("wScrollMode", 1)
    native.run("drawAllSpritesUnconditionally")
    assert native.read("hOamTail"), "The native actor did not publish its sprites."
    memory[0, 0x97f0:0x9800] = [0] * 16
    memory[0, 0x9800:0x9c00] = [0x7f] * 1024
    memory[1, 0x9800:0x9c00] = [0] * 1024
    memory[0xff68] = 0x80
    for value in (0x1f, 0x7c):
        memory[0xff69] = value
    bank, palette_at = native.labels["w2TilesetSprPalettes"]
    memory[0xff6a] = 0x80
    for value in memory[bank, palette_at:palette_at + 64]:
        memory[0xff6b] = value
    memory[0xfe00:0xfea0] = list(memory[oam:oam + 160])
    memory[0xff42] = memory[0xff43] = 0
    memory[0xff40] = 0x87
    native.emulator.tick(3, True)
    top, left = y + 4, x - 12
    rgb = native.emulator.screen.ndarray[top:top + 24, left:left + 24, :3].tobytes()
    mask = b"\xf8\0\xf8"
    rgba = b"".join(bytes(4) if rgb[i:i + 3] == mask else rgb[i:i + 3] + b"\xff"
                    for i in range(0, len(rgb), 3))
    state.seek(0)
    native.emulator.load_state(state)
    assert len(rgba) == 2304 and any(rgba) and not any(rgba[:4]), "Unusable native actor mask."
    return rgba
