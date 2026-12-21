import unittest

from compare import FRAME_BYTES
from game_state import (CUTSCENE_INDEX, GAME_STATE, PREGAME_INTRO, LINK_ANIM_COUNTER, LINK_ANIM_GRAPHIC, LINK_ANIM_MODE, LINK_X,
                        RAM_LAYOUT, STANDARD_GAMEPLAY, TEXT_ACTIVE, native_gameplay, native_prologue_dialogue)
from view import visual_similarity


class GameStateTest(unittest.TestCase):
    def test_both_pinned_ram_layouts_produce_the_same_gameplay_schema(self):
        for game, (group, room, slot_b, health, rupees, sword) in RAM_LAYOUT.items():
            with self.subTest(game=game):
                memory = {GAME_STATE: STANDARD_GAMEPLAY, group: 3, room: 0x66,
                          slot_b: 5, slot_b + 1: 6, health: 9, health + 1: 12,
                          rupees: 0x23, rupees + 1: 0x01, sword: 1,
                          LINK_X: 0x80, LINK_X + 1: 0x34, TEXT_ACTIVE: 1,
                          LINK_ANIM_MODE: 0x10, LINK_ANIM_GRAPHIC: 0x58, LINK_ANIM_COUNTER: 4}
                state = native_gameplay(lambda address: memory.get(address, 0), game, "gameplay")
                self.assertEqual((state["group"], state["room"]), (3, 0x66))
                self.assertEqual((state["rupees"], state["x_fixed"]), (123, 0x3480))
                self.assertEqual((state["equipped_a"], state["equipped_b"]), (6, 5))
                self.assertEqual((state["health_quarters"], state["sword_level"]), (9, 1))
                self.assertTrue(state["dialogue_open"])
                self.assertEqual((state["link_anim_mode"], state["link_anim_graphic"],
                                  state["link_anim_counter"]), (0x10, 0x58, 4))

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
