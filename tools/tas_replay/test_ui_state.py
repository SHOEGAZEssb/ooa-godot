import unittest

from ui_state import native_hud, native_text_content, validate_ui, HUD_ABSENT, EMPTY_TEXT, ui_differences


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

    def test_seasons_status_gate_follows_high_money_byte(self):
        ram = bytearray(0x8000)
        ram[0x4240] = 1
        memory = {0xc486: 0xf0, 0xcbe5: 0xa5, 0xcbe6: 0x42, 0xcbe7: 1}
        def hud():
            return native_hud(lambda addr: memory.get(addr, 0), ram, "seasons", "gameplay")
        self.assertEqual(hud()["displayed_money"], 142)
        self.assertTrue(hud()["updates_enabled"])
        memory[0xcbe7] = 0
        memory[0xcbe8] = 0xff
        self.assertFalse(hud()["updates_enabled"])
        self.assertEqual(hud()["mode"], "hidden")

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

    def test_equal_hud_fast_path_still_validates_schema_values_and_text(self):
        hud = dict(mode="visible", updates_enabled=True, displayed_health=0,
                   displayed_money=0, money_selector=None, key_count=None,
                   item_a=0, item_b=0, item_a_tiles="0000", item_b_tiles="0000", layout="normal")
        row = {"hud": hud, "text_content": None}
        self.assertEqual(ui_differences(row, {"hud": hud.copy(), "text_content": None}, 2), ({}, {}))
        for invalid in (hud | {"displayed_health": False}, hud | {"updates_enabled": 1},
                        hud | {"item_a": False}, hud | {"extra": 0},
                        {key: value for key, value in hud.items() if key != "layout"}):
            with self.subTest(invalid=invalid):
                bad = row | {"hud": invalid}
                with self.assertRaises(ValueError):
                    ui_differences(row, bad, 2)
                with self.assertRaises(ValueError):
                    ui_differences(bad, bad, 2)
        with self.assertRaisesRegex(ValueError, "glyph plane"):
            bad = row | {"text_content": "z" * len(EMPTY_TEXT)}
            ui_differences(bad, bad, 2)
        self.assertEqual(ui_differences(row, row | {"hud": hud | {"item_a": 1}}, 2),
                         ({"item_a": {"native": 0, "clone": 1}}, {}))
        self.assertEqual(ui_differences(row, row | {"text_content": EMPTY_TEXT}, 2),
                         ({}, {"text_content": {"native": None, "clone": EMPTY_TEXT}}))
