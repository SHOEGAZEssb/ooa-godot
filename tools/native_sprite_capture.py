"""Capture isolated native CGB objects with their original graphics."""
from io import BytesIO

def capture_sprite(native, slot, x=0x78, y=0x58):
    return capture_sprites(native, (slot,), x, y)


def capture_sprites(native, slots, x=0x78, y=0x58, size=24, preserve_elevation=False):
    memory = native.memory
    snapshot = BytesIO()
    native.emulator.save_state(snapshot)
    oam = native.labels["wOam"][1]
    anchor = slots[0]
    dx, dy = x - memory[1, anchor+13], y - memory[1, anchor+11]
    for obj in range(0xd000, 0xe000, 0x40):
        if obj not in slots:
            memory[1, obj] = 0
    for slot in slots:
        memory[1, slot+13] = (memory[1, slot+13] + dx) & 255
        memory[1, slot+11] = (memory[1, slot+11] + dy) & 255
        if not preserve_elevation:
            memory[1, slot+15] = 0
    for label in ("hCameraX", "hCameraY", "hOamTail"):
        native.write(label, 0)
    memory[oam:oam+160] = [0]*160
    native.run("loadPaletteHeader", argument=0x0f)
    native.run("drawAllSpritesUnconditionally")
    memory[0, 0x97f0:0x9800] = [0]*16
    memory[0, 0x9800:0x9c00] = [0x7f]*1024
    memory[1, 0x9800:0x9c00] = [0]*1024
    memory[0xff68] = 0x80
    memory[0xff69] = 0x1f
    memory[0xff69] = 0x7c
    memory[0xff6a] = 0x80
    bank, address = native.labels["w2TilesetSprPalettes"]
    for color in memory[bank, address:address+64]:
        memory[0xff6b] = color
    memory[0xfe00:0xfea0] = list(memory[oam:oam+160])
    memory[0xff42], memory[0xff43], memory[0xff40] = 0, 0, 0x87
    native.emulator.tick(3, True)
    # Hardware Y includes the 16-pixel OAM bias.
    rgb = native.emulator.screen.ndarray[:, :, :3]
    mask = (rgb != (248, 0, 248)).any(axis=2)
    ys, xs = mask.nonzero()
    if not len(xs) or len(xs) > size * size:
        raise RuntimeError(f"Native OBJ artwork mask was invalid ({len(xs)} pixels).")
    cx, cy = x, y + 16
    half = size // 2
    pixels = rgb[cy-half:cy+half, cx-half:cx+half].tobytes()
    if xs.min() < cx-half or xs.max() >= cx+half or ys.min() < cy-half or ys.max() >= cy+half:
        raise RuntimeError(f"Native OBJ outside crop: {xs.min()}, {ys.min()}, {xs.max()}, {ys.max()}")
    rgba = b"".join(bytes(4) if pixels[i:i+3] == b"\xf8\0\xf8" else pixels[i:i+3]+b"\xff"
                    for i in range(0, len(pixels), 3))
    snapshot.seek(0)
    native.emulator.load_state(snapshot)
    return rgba
