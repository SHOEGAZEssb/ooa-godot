import unittest

from compare import FRAME_BYTES
from game_state import (CUTSCENE_INDEX, GAME_STATE, PREGAME_INTRO, LINK_ANIM_COUNTER, LINK_ANIM_GRAPHIC, LINK_ANIM_MODE, LINK_X,
                        RAM_LAYOUT, STANDARD_GAMEPLAY, TEXT_ACTIVE, TEXTBOX_POSITION, TEXT_DISPLAY_MODE, OPENED_MENU_TYPE, native_gameplay, native_prologue_dialogue, native_dialogue_position, native_graphics_residency, validate_snapshot, native_rng, rng_differences, differences, INTEGER_FIELDS)
from view import visual_similarity


class GameStateTest(unittest.TestCase):
    def test_both_pinned_ram_layouts_produce_the_same_gameplay_schema(self):
        for game, (group, room, slot_b, health, rupees, sword) in RAM_LAYOUT.items():
            with self.subTest(game=game):
                memory = {GAME_STATE: STANDARD_GAMEPLAY, group: 3, room: 0x66,
                          slot_b: 5, slot_b + 1: 6, health: 9, health + 1: 12,
                          rupees: 0x23, rupees + 1: 0x01, sword: 1,
                          LINK_X: 0x80, LINK_X + 1: 0x34, TEXT_ACTIVE: 1, TEXTBOX_POSITION: 2,
                          LINK_ANIM_MODE: 0x10, LINK_ANIM_GRAPHIC: 0x58, LINK_ANIM_COUNTER: 4}
                state = native_gameplay(lambda address: memory.get(address, 0), game, "gameplay")
                self.assertEqual((state["group"], state["room"]), (3, 0x66))
                self.assertEqual((state["rupees"], state["x_fixed"]), (123, 0x3480))
                self.assertEqual((state["equipped_a"], state["equipped_b"]), (6, 5))
                self.assertEqual((state["health_quarters"], state["sword_level"]), (9, 1))
                self.assertTrue(state["dialogue_open"])
                self.assertEqual(state["dialogue_position"], 2)
                self.assertEqual((state["link_anim_mode"], state["link_anim_graphic"],
                                  state["link_anim_counter"]), (0x10, 0x58, 4))

    def test_textbox_position_ignores_stale_closed_position_and_rejects_bad_schema(self):
        for game in RAM_LAYOUT:
            with self.subTest(game=game):
                memory = {GAME_STATE: STANDARD_GAMEPLAY, TEXTBOX_POSITION: 2}
                read = lambda address: memory.get(address, 0)
                closed = native_gameplay(read, game, "gameplay")
                self.assertIsNone(closed["dialogue_position"])
                validate_snapshot(closed, game, 0)
                with self.assertRaisesRegex(ValueError, "dialogue_position"):
                    validate_snapshot(closed | {"dialogue_position": 2}, game, 0)
                for invalid in (None, True, 7):
                    with self.assertRaisesRegex(ValueError, "dialogue_position"):
                        validate_snapshot(closed | {"dialogue_open": True, "dialogue_position": invalid}, game, 0)
                self.assertEqual(native_dialogue_position(read, True), 2)
                self.assertIsNone(native_dialogue_position(read, False))

    def test_rng_reads_native_hram_and_compares_only_the_two_bytes(self):
        rng = native_rng(lambda address: {0xff94: 0x37, 0xff95: 0x0d}[address])
        original = {"rng": rng}
        self.assertEqual(rng_differences(original, {"rng": rng | {"calls": 16}}, 0), {})
        self.assertEqual(rng_differences(original, {"rng": rng | {"h_rng1": 0x38}}, 0),
                         {"h_rng1": {"native": 0x37, "clone": 0x38}})
        for invalid in (None, True, 256, -1):
            with self.assertRaisesRegex(ValueError, "RNG field"):
                rng_differences(original, {"rng": rng | {"h_rng1": invalid}}, 0)
        with self.assertRaisesRegex(ValueError, "missing RNG"):
            rng_differences(original, {}, 0)

    def test_equal_snapshots_still_validate_every_field_and_ignore_extras(self):
        valid = dict.fromkeys(INTEGER_FIELDS, 0) | {"dialogue_open": False, "dialogue_position": None}
        self.assertEqual(differences(valid, valid.copy(), 1), {})
        self.assertEqual(differences(valid, valid | {"diagnostic": 7}, 1), {})
        for field in INTEGER_FIELDS:
            with self.subTest(field=field):
                invalid = valid | {field: False}  # False compares equal to integer zero.
                with self.assertRaisesRegex(ValueError, field):
                    differences(valid, invalid, 1)
                with self.assertRaisesRegex(ValueError, field):
                    differences(invalid, invalid, 1)
        with self.assertRaisesRegex(ValueError, "dialogue_open"):
            differences(valid, valid | {"dialogue_open": 0}, 1)
        with self.assertRaisesRegex(ValueError, "dialogue_position"):
            differences(valid, valid | {"dialogue_position": 0}, 1)
        self.assertEqual(differences(valid, valid | {"x_fixed": 1}, 1),
                         {"x_fixed": {"native": 0, "clone": 1}})

    def test_graphics_residency_keeps_unused_native_headers(self):
        for game, cursor in (("ages", 0xcc06), ("seasons", 0xcc05)):
            with self.subTest(game=game):
                memory = {cursor: 3, cursor + 2: 0x76, cursor + 3: 0,
                          cursor + 4: 0x74, cursor + 5: 1,
                          0xcd00: 2, CUTSCENE_INDEX: 4, cursor + 0x17: 0x79, cursor + 0x18: 0x6a}
                result = native_graphics_residency(lambda address: memory.get(address, 0), game)
                self.assertEqual(result, {"cursor": 3, "slots": [[0x76, 0], [0x74, 1]] + [[0, 0]] * 6,
                                          "scroll_mode": 2, "native_cutscene": 4,
                                          "extra_enemy": 0x79, "extra_interaction": 0x6a})

    def test_inventory_and_ring_title_threads_are_not_room_dialogue(self):
        for game in RAM_LAYOUT:
            for menu in (1, 4):
                with self.subTest(game=game, menu=menu):
                    memory = {GAME_STATE: STANDARD_GAMEPLAY, TEXT_ACTIVE: 1,
                              OPENED_MENU_TYPE: menu, TEXT_DISPLAY_MODE: 2,
                              TEXTBOX_POSITION: 4}
                    read = lambda address: memory.get(address, 0)
                    title = native_gameplay(read, game, "gameplay")
                    self.assertFalse(title["dialogue_open"])
                    self.assertIsNone(title["dialogue_position"])
                    memory[TEXT_DISPLAY_MODE] = 0
                    description = native_gameplay(read, game, "gameplay")
                    self.assertTrue(description["dialogue_open"])
                    self.assertEqual(description["dialogue_position"], 4)
                    memory[TEXT_DISPLAY_MODE] = 2
                    memory[OPENED_MENU_TYPE] = 0
                    self.assertTrue(native_gameplay(read, game, "gameplay")["dialogue_open"])

    def test_pregame_link_is_not_ordinary_gameplay(self):
        for game in RAM_LAYOUT:
            with self.subTest(game=game):
                memory = {GAME_STATE: STANDARD_GAMEPLAY, CUTSCENE_INDEX: PREGAME_INTRO}
                read = lambda address: memory.get(address, 0)
                self.assertIsNone(native_gameplay(read, game, "gameplay"))
                self.assertIs(native_prologue_dialogue(read, "gameplay"), False)
                memory[TEXT_ACTIVE] = 1
                self.assertIs(native_prologue_dialogue(read, "gameplay"), True)
                memory[CUTSCENE_INDEX] = 0
                self.assertIsNone(native_prologue_dialogue(read, "gameplay"))

    def test_initialization_does_not_snapshot_a_stale_link(self):
        self.assertIsNone(native_gameplay(lambda _: 1, "ages", "gameplay"))

    def test_visual_score_is_color_distance_not_a_pass_fail(self):
        black, white = bytes(FRAME_BYTES), bytes([255]) * FRAME_BYTES
        nearby = bytes([8]) * FRAME_BYTES
        self.assertEqual(visual_similarity(black, black), 100.0)
        self.assertEqual(visual_similarity(black, white), 0.0)
        self.assertGreater(visual_similarity(black, nearby), 95.0)


if __name__ == "__main__":
    unittest.main()
