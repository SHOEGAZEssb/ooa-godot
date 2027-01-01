"""Canonical UI state, sampled at the same native update entry as gameplay.

Textbox content is a 128x32 one-bit glyph plane, not a screenshot or palette
comparison. Read the actual published text tile map and its glyph tiles, so
progressive reveal, line scrolling and substitutions are included.
"""
HUD_FIELDS = ("mode", "updates_enabled", "displayed_health", "displayed_money",
              "money_selector", "key_count", "item_a", "item_b", "item_a_tiles", "item_b_tiles", "layout")
HUD_ABSENT = dict.fromkeys(HUD_FIELDS)
HUD_ABSENT["mode"] = "absent"
TEXT_MASK_BYTES = 16 * 32
EMPTY_TEXT = "00" * TEXT_MASK_BYTES


def native_hud(read, wram, game, phase):
    # gfxRegisterStates uses SCY=$f0 for the two-row HUD (normal/menu
    # layouts); full-screen and map callers do not select that strip.
    if phase != "gameplay" or read(0xC486) != 0xf0 or read(0xC48A) >= 0x20:
        return HUD_ABSENT.copy()
    shift = int(game == "seasons")
    # Bank four's HUD tile map is authoritative, even before a DMA publishes it.
    tiles = wram[0x4240:0x4280]
    # wDisplayedMoneyAddress shifts wDontUpdateStatusBar past both BCD bytes in Seasons.
    dont_update = read(0xCBE7 + shift)
    hidden = dont_update == 0xff or not any(tiles)
    layout_byte = read(0xCBE8 + shift)
    extra = bool(layout_byte & 1)
    big = bool(layout_byte & 0x80)
    offset = -1 if extra else 0
    key_count = (tiles[0x0c + offset] - 0x10
                 if not hidden and tiles[0x0b + offset] == 0x1b else None)
    low = read(0xCBE5 + shift)
    high = read(0xCBE6 + shift)
    # loadEquippedItemSpriteData@clearItem fills all five fields with $ff.
    # This and the clone's treasure NONE both mean no visible item.
    def item_at(address):
        item = read(address)
        return 0 if item == 0xff else item
    return dict(mode="hidden" if hidden else "visible",
                updates_enabled=dont_update == 0,
                displayed_health=read(0xCBE4),
                displayed_money=(low >> 4) * 10 + (low & 15) + 100 * high,
                money_selector=read(0xCBE5) if game == "seasons" else None,
                key_count=key_count,
                item_a=item_at(0xCBEF + shift) if not hidden and not big else None,
                item_b=item_at(0xCBEA + shift) if not hidden and not big else None,
                item_a_tiles=bytes(tiles[0x27 + offset:0x29 + offset]).hex() if not hidden and not big else None,
                item_b_tiles=bytes(tiles[0x22:0x24]).hex() if not hidden and not big else None,
                layout=None if hidden else "biggoron" if big else "extra_hearts" if extra else "normal")


def native_text_content(read, wram, vram, opened):
    if not opened:
        return None
    # w7TextboxVramPos is the actual destination of dmaTextboxMap.
    pos = wram[0x70D8] | wram[0x70D9] << 8
    if not 0x9800 <= pos < 0xA000:
        return EMPTY_TEXT
    base = (pos & 0xfc00) - 0x8000
    row_start = (pos & 0x3e0) >> 5
    column_start = (wram[0x70CC] + 2) & 31
    content = bytearray(TEXT_MASK_BYTES)
    for row in range(4):
        map_row = base + (((row_start + row) & 31) << 5)
        # While opening the box, the old room may still be on screen.
        # Only the published textbox region (with its blank border) counts.
        if vram[map_row + ((column_start - 1) & 31)] != 2:
            continue
        for column in range(16):
            addr = map_row + ((column_start + column) & 31)
            tile = vram[addr]
            # Standard text rows use $40-$7f. Arrow/cursor/background tiles
            # are not text characters. Bank/attributes are read independently.
            if not 0x40 <= tile <= 0x7f:
                continue
            attributes = vram[0x2000 + addr]
            tile_addr = 0x1000 + tile * 16 + (0x2000 if attributes & 8 else 0)
            for y in range(8):
                source = tile_addr + (7 - y if attributes & 0x40 else y) * 2
                # Color 3 is the glyph background for every textbox ink palette.
                bits = (~(vram[source] & vram[source + 1])) & 0xff
                if attributes & 0x20:
                    bits = int(f"{bits:08b}"[::-1], 2)
                content[(row * 8 + y) * 16 + column] = bits
    return content.hex()
