"""Capture an isolated native 24x24 CGB object with its original graphics."""
from io import BytesIO

def capture_sprite(native, slot, x=0x78, y=0x58):
    memory = native.memory
    snapshot = BytesIO()
    native.emulator.save_state(snapshot)
    oam = native.labels["wOam"][1]
    for obj in range(0xd000, 0xe000, 0x40):
        if obj != slot:
            memory[1, obj] = 0
    memory[1, slot+13] = x
    memory[1, slot+11] = y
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
    if not len(xs) or len(xs) > 400:
        raise RuntimeError(f"Native OBJ artwork mask was invalid ({len(xs)} pixels).")
    cx, cy = x, y + 16
    pixels = rgb[cy-12:cy+12, cx-12:cx+12].tobytes()
    if xs.min() < cx-12 or xs.max() >= cx+12 or ys.min() < cy-12 or ys.max() >= cy+12:
        raise RuntimeError(f"Native OBJ outside crop: {xs.min()}, {ys.min()}, {xs.max()}, {ys.max()}")
    rgba = b"".join(bytes(4) if pixels[i:i+3] == b"\xf8\0\xf8" else pixels[i:i+3]+b"\xff"
                    for i in range(0, len(pixels), 3))
    snapshot.seek(0)
    native.emulator.load_state(snapshot)
    return rgba
