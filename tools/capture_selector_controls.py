"""Build the launcher's wood panels from native menu art and its ROM lettering."""
import argparse
from pathlib import Path
import struct
import zlib

from native_lookup import NativeLookup, PINS
from capture_opening_story import store

W, H = 160, 144
FRAME = W * H * 2


def rgb565(raw):
    return [((word >> 11) << 3, ((word >> 6) & 31) << 3, (word & 31) << 3, 255)
            for word, in struct.iter_unpack("<H", raw)]


def encode(image, width, height):
    return struct.pack("<4sBHH", b"ORSL", 1, width, height) + zlib.compress(bytes(ch for pixel in image for ch in pixel), 9)


def native_font(game, rom):
    native = NativeLookup(game, rom, PINS[game])
    bank, _ = native.labels["gfx_font"]
    _, origin = native.labels["gfx_font_start"]
    offset = bank * 0x4000 + origin - 0x4000
    return [bytes(255 ^ value for value in native.rom[offset + code * 16:offset + (code + 1) * 16])
            if code >= 32 else bytes(16) for code in range(128)]


def font_sheet(font):
    sheet = [(0, 0, 0, 0)] * (128 * 128)
    for code, glyph in enumerate(font):
        x, y = (code % 16) * 8, (code // 16) * 16
        for row, mask in enumerate(glyph):
            for col in range(8):
                if mask & (0x80 >> col):
                    sheet[(y + row) * 128 + x + col] = (255, 255, 255, 255)
    return encode(sheet, 128, 128)


def compose(raw, font):
    menu, selected = rgb565(raw[:FRAME]), rgb565(raw[FRAME:2 * FRAME])

    def pixel(image, x, y):
        return image[y * W + x]

    def assign(image, x, y, value):
        image[y * W + x] = value

    def crop(image, x, y, width, height):
        return [pixel(image, x + col, y + row) for row in range(height) for col in range(width)]

    def fill(image, x, y, width, height, color):
        for row in range(y, y + height):
            for col in range(x, x + width):
                assign(image, col, row, color)

    def label(image, text, y, color):
        x = (W - len(text) * 8) // 2
        for letter in text:
            for dy, mask in enumerate(font[ord(letter)]):
                for dx in range(8):
                    if mask & (0x80 >> dx):
                        assign(image, x + dx, y + dy, color)
            x += 8

    ink = min(crop(menu, 49, 59, 64, 13), key=lambda color: sum(color[:3]))
    board = menu[:]
    fill(board, 32, 56, 96, 64, pixel(menu, 80, 48))
    # Take the unlettered wood grain from the right half of the title strip.
    for y in range(8, 24):
        for x in range(48, 112):
            assign(board, x, y, pixel(menu, 112 + x % 16, y))
    label(board, "OPTIONS", 8, ink)

    button = [(0, 0, 0, 0)] * (W * 16)
    for row in range(4):
        top = 48 + row * 24
        for y in range(16):
            for x in range(32, 128):
                source_x = x if x < 48 or x >= 112 else 112 + x % 16
                color = pixel(menu, source_x, 56 + y)
                assign(board, x, top + y, color)
                if row == 0 and y >= 3:
                    assign(button, x, y, color)
    label(button, "OPTIONS", 0, ink)
    for row, text in enumerate(("IMPORT", "EXPORT", "RETURN"), start=1):
        label(board, text, 48 + row * 24, ink)
    original_cursor, active_cursor = crop(menu, 33, 56, 8, 16), crop(selected, 33, 56, 8, 16)
    cursor = [b if a != b else (0, 0, 0, 0) for a, b in zip(original_cursor, active_cursor)]
    if not any(pixel[3] for pixel in cursor):
        raise ValueError("The original save selector cursor is missing.")
    return encode(crop(button, 32, 0, 96, 16), 96, 16), encode(board, W, H), encode(cursor, 8, 16)


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("game", choices=("ages", "seasons"))
    p.add_argument("rom", type=Path)
    p.add_argument("assets", type=Path)
    args = p.parse_args()
    save = (args.assets / f"{args.game}-save-menu.orsm").read_bytes()
    if not save.startswith(b"ORSM\x01"):
        raise ValueError("Capture the original save menu first.")
    raw = zlib.decompress(save[5:])
    if len(raw) != 4 * FRAME:
        raise ValueError("Unexpected original save menu frame count.")
    font = native_font(args.game, args.rom)
    for name, data in zip(("wood", "transfer", "cursor"), compose(raw, font)):
        store(args.assets, f"{args.game}-selector-{name}.orsl", data)
    store(args.assets, f"{args.game}-selector-font.orsl", font_sheet(font))
    print(f"{args.game}: native wood button, transfer panel, font and acorn cursor")
