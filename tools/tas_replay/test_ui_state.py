import unittest

from ui_state import native_hud, native_text_content, validate_ui, HUD_ABSENT, EMPTY_TEXT


class UIStateTest(unittest.TestCase):
    def test_native_visible_hidden_and_absent_hud(self):
        memory = {0xc486: 0xf0, 0xc48a: 0x0f, 0xcbe4: 11,
                  0xcbe5: 0x42, 0xcbe6: 1, 0xcbea: 5, 0xcbef: 3}
        ram = bytearray(0x8000)
        ram[0x4240 + 0x0b] = 0x1b
        ram[0x4240 + 0x0c] = 0x13
        read = lambda address: memory.get(address, 0)
        hud = native_hud(read, ram, "ages", "gameplay")
        self.assertEqual(hud["mode"], "visible")
        self.assertEqual(hud["displayed_health"], 11)
        self.assertEqual(hud["displayed_money"], 142)
        self.assertEqual(hud["key_count"], 3)
        self.assertEqual((hud["item_a"], hud["item_b"]), (3, 5))
        memory[0xcbe7] = 0xff
        self.assertEqual(native_hud(read, ram, "ages", "gameplay")["mode"], "hidden")
        self.assertEqual(native_hud(read, ram, "ages", "intro"), HUD_ABSENT)
        memory[0xc486] = 0
        self.assertEqual(native_hud(read, ram, "ages", "gameplay"), HUD_ABSENT)

    def test_native_text_uses_published_tiles_not_unrevealed_line_buffer(self):
        ram, vram = bytearray(0x8000), bytearray(0x4000)
        ram[0x70d9] = 0x98
        vram[0x1801] = 2   # box border
        vram[0x1802] = 0x40
        vram[0x1400:0x1410] = b"\xff" * 16
        vram[0x1400] = 0x7f
        # The next glyph exists in the tile buffer, but not the published map.
        vram[0x1410:0x1420] = b"\x00" * 16
        mask = native_text_content(lambda _: 0, ram, vram, True)
        self.assertEqual(mask[:4], "8000")
        self.assertEqual(mask[4:], EMPTY_TEXT[4:])
        self.assertIsNone(native_text_content(lambda _: 0, ram, vram, False))
        vram[0x1803] = 0x41
        self.assertNotEqual(mask, native_text_content(lambda _: 0, ram, vram, True))
        self.assertRaisesRegex(ValueError, "missing textbox", validate_ui, {"hud": HUD_ABSENT}, "clone", 3)
