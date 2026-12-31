import copy
import unittest

from applicability_audit import classify, summarize, held_item_relation_applicable, flipper_applicability, field_applicability, walk_variant_applicability
from coverage_audit import audit
from native import native_object_slots
from slot_state import FIELDS, slot_comparison


class ApplicabilityAuditTests(unittest.TestCase):
    def test_seed_origin_scope_is_not_an_unused_object_wide_field(self):
        slot = native_object_slots(bytearray(0x8000))["item"][1]
        slot["occupied"] = True
        slot["fields"].update(id=0x20, subid=0x73, state=1, ages_seed_shooter_origin=True)
        ages = field_applicability("ages", "item", slot)
        self.assertIs(ages["ages_seed_shooter_origin"], True)
        self.assertIs(ages["subid"], False) # source only reads the nonzero predicate
        self.assertIs(field_applicability("seasons", "item", slot)["ages_seed_shooter_origin"], False)
        slot["fields"].update(subid=0, ages_seed_shooter_origin=False)
        self.assertIs(field_applicability("ages", "item", slot)["subid"], True)
        slot["fields"].update(id=0x25)
        self.assertIs(field_applicability("ages", "item", slot)["ages_seed_shooter_origin"], False)
    def test_shared_renderer_reads_ordinary_visibility_and_visible_payload(self):
        for game in ("ages", "seasons"):
            for pool in ("item", "enemy", "interaction", "part"):
                slot = native_object_slots(bytearray(0x8000))[pool][0]
                slot["occupied"] = True
                slot["fields"].update(id=0xff, subid=0, state=1, visible_flags=0, visible=False)
                hidden=field_applicability(game,pool,slot)
                self.assertNotIn("visible",hidden)
                self.assertNotIn("oam_flags",hidden)
                self.assertNotIn("visible_flags",hidden)
                slot["fields"].update(visible_flags=0xc3,visible=True)
                visible=field_applicability(game,pool,slot)
                for field in ("visible","visible_flags","oam_flags"):
                    self.assertIs(visible[field],True)
                self.assertNotIn("oam_tile_base",visible)
                self.assertNotIn("x_fixed",visible)
                self.assertNotIn("y_fixed",visible)
            parent = native_object_slots(bytearray(0x8000))["special"][2]
            parent["occupied"]=True
            parent["fields"].update(id=0xff,visible_flags=0xc3,visible=True)
            self.assertNotIn("oam_flags",field_applicability(game,"special",parent))

    def test_dungeon_switch_actual_collision_and_tile_position_after_init(self):
        for game in ("ages", "seasons"):
            slot = native_object_slots(bytearray(0x8000))["part"][0]
            slot["occupied"] = True
            slot["fields"].update(id=5, subid=4, state=0)
            fields = field_applicability(game, "part", slot)
            self.assertIs(fields["state"], True)
            self.assertNotIn("var30", fields)
            slot["fields"]["state"] = 1
            fields = field_applicability(game, "part", slot)
            for field in ("var30", "z_fixed", "hit_pending", "invincibility_counter", "collision_radius_x"):
                self.assertIs(fields[field], True)
            self.assertNotIn("counter1", fields)

    def test_one_shot_door_counter_only_applies_after_native_interleaving(self):
        for game in ("ages", "seasons"):
            slot = native_object_slots(bytearray(0x8000))["interaction"][0]
            slot["occupied"] = True
            for state in (2, 3):
                slot["fields"].update(id=0x1e, subid=0, state=state, substate=0)
                fields=field_applicability(game,"interaction",slot)
                self.assertIs(fields["counter1"],False)
                self.assertIs(fields["substate"],True)
                slot["fields"]["substate"]=1
                self.assertIs(field_applicability(game,"interaction",slot)["counter1"],True)
            for subtype in range(0x0c,0x10):
                for state in (2,3):
                    slot["fields"].update(subid=subtype,state=state,substate=0)
                    fields=field_applicability(game,"interaction",slot)
                    self.assertIs(fields["counter1"],False)
                    self.assertIs(fields["substate"],True)
                    slot["fields"]["substate"]=1
                    self.assertIs(field_applicability(game,"interaction",slot)["counter1"],True)
            slot["fields"].update(subid=4,state=2,substate=0)
            self.assertIs(field_applicability(game,"interaction",slot)["counter1"],True)

    def test_minecart_door_angle_is_written_before_native_use(self):
        for game, start in (("ages", 0x4742), ("seasons", 0x472b)):
            slot = native_object_slots(bytearray(0x8000))["interaction"][0]
            slot["occupied"] = True
            for subtype in range(0x0c,0x10):
                entry = start + 7*(subtype-0x0c)
                slot["fields"].update(id=0x1e, subid=subtype, state=1)
                for cursor in (entry, entry+3):
                    slot["fields"]["related_obj2"] = cursor
                    self.assertIs(field_applicability(game,"interaction",slot)["angle"],False)
                slot["fields"]["related_obj2"] = entry+5
                self.assertIs(field_applicability(game,"interaction",slot)["angle"],True)

    def test_key_sprite_subtype_is_source_tile_before_graphics(self):
        for game in ("ages", "seasons"):
            slot = native_object_slots(bytearray(0x8000))["interaction"][0]
            slot["occupied"] = True
            slot["fields"].update(id=0x17, subid=0x71, state=0)
            fields = field_applicability(game, "interaction", slot)
            self.assertIs(fields["subid"], True)
            self.assertNotIn("counter1", fields)
            slot["fields"].update(subid=0, state=1)
            fields = field_applicability(game, "interaction", slot)
            for field in ("counter1", "z_fixed", "visible_flags", "anim_parameter"):
                self.assertIs(fields[field], True)
            self.assertNotIn("anim_counter", fields)

    def test_push_block_trigger_uses_saved_tile_until_countdown(self):
        for game in ("ages", "seasons"):
            slot = native_object_slots(bytearray(0x8000))["interaction"][0]
            slot["occupied"] = True
            slot["fields"].update(id=0x13, subid=1, state=0)
            self.assertNotIn("var18", field_applicability(game, "interaction", slot))
            for state in (1, 2):
                slot["fields"]["state"] = state
                fields = field_applicability(game, "interaction", slot)
                self.assertIs(fields["var18"], True)
                self.assertIs(fields["var19"], True)
                self.assertNotIn("related_obj2", fields)
                self.assertNotIn("counter1", fields)
            slot["fields"]["state"] = 3
            fields = field_applicability(game, "interaction", slot)
            self.assertIs(fields["counter1"], True)
            self.assertNotIn("var18", fields)

    def test_armos_body_motion_depends_on_actual_handler_phase(self):
        slot = native_object_slots(bytearray(0x8000))["enemy"][0]
        slot["occupied"] = True
        slot["fields"].update(id=0x73, subid=1, state=9, substate=0)
        fields = field_applicability("ages", "enemy", slot)
        self.assertIs(fields["speed_z"], True)
        self.assertNotIn("angle", fields)
        self.assertNotIn("counter1", fields)
        slot["fields"]["substate"] = 4
        fields = field_applicability("ages", "enemy", slot)
        self.assertIs(fields["angle"], True)
        self.assertIs(fields["counter1"], True)
        self.assertNotIn("speed_z", fields)
        slot["fields"]["state"] = 11
        fields = field_applicability("ages", "enemy", slot)
        self.assertIs(fields["var30"], True)
        self.assertNotIn("substate", fields)
        slot["fields"]["state"] = 16
        fields = field_applicability("ages", "enemy", slot)
        self.assertIs(fields["speed_z"], True)
        self.assertNotIn("var30", fields)
        slot["fields"]["subid"] = 2
        self.assertNotIn("speed_z", field_applicability("ages", "enemy", slot))
        slot["fields"]["subid"] = 1
        self.assertNotIn("speed_z", field_applicability("seasons", "enemy", slot))

    def test_patch_cart_motion_and_collision_are_owned_by_initialized_cart(self):
        slot = native_object_slots(bytearray(0x8000))["interaction"][0]
        slot["occupied"] = True
        slot["fields"].update(id=0x94, subid=2, state=0)
        self.assertNotIn("angle", field_applicability("ages", "interaction", slot))
        slot["fields"]["state"] = 2
        fields = field_applicability("ages", "interaction", slot)
        for field in ("angle", "speed", "collision_radius_y", "anim_counter", "visible_flags"):
            self.assertIs(fields[field], True)
        slot["fields"]["subid"] = 1
        self.assertNotIn("angle", field_applicability("ages", "interaction", slot))

    def test_triforce_stone_motion_fields_follow_interaction_substate(self):
        slot = native_object_slots(bytearray(0x8000))["interaction"][0]
        slot["occupied"] = True
        slot["fields"].update(id=0x34, subid=0, state=1, substate=0)
        fields = field_applicability("ages", "interaction", slot)
        self.assertIs(fields["counter1"], True)
        self.assertNotIn("speed", fields)
        slot["fields"]["substate"] = 1
        self.assertIs(field_applicability("ages", "interaction", slot)["speed"], True)
        slot["fields"]["substate"] = 2
        fields = field_applicability("ages", "interaction", slot)
        self.assertNotIn("counter1", fields)
        self.assertIs(fields["x_fixed"], True)
        self.assertNotIn("speed", field_applicability("seasons", "interaction", slot))

    def test_bubble_turn_fields_are_shared_and_require_initialization(self):
        for game in ("ages", "seasons"):
            slot = native_object_slots(bytearray(0x8000))["interaction"][0]
            slot["occupied"] = True
            slot["fields"].update(id=0x91, subid=0, state=0)
            fields = field_applicability(game, "interaction", slot)
            self.assertIs(fields["x_fixed"], True)
            self.assertNotIn("var30", fields)
            slot["fields"]["state"] = 1
            fields = field_applicability(game, "interaction", slot)
            self.assertIs(fields["var30"], True)
            self.assertIs(fields["var31"], True)
            self.assertNotIn("counter2", fields)  # only top-down owns this countdown
            slot["fields"]["subid"] = 1
            fields = field_applicability(game, "interaction", slot)
            self.assertNotIn("var30", fields)
            self.assertIs(fields["related_obj1"], True)
            self.assertIs(fields["counter1"], True)

    def test_vire_native_parent_and_bat_use_distinct_live_fields(self):
        slot = native_object_slots(bytearray(0x8000))["enemy"][0]
        slot["occupied"] = True
        slot["fields"].update(id=0x75, subid=0, state=8, substate=1)
        fields = field_applicability("ages", "enemy", slot)
        self.assertIs(fields["related_obj2"], True)
        self.assertNotIn("related_obj1", fields)
        slot["fields"].update(subid=1, state=12)
        fields = field_applicability("ages", "enemy", slot)
        self.assertIs(fields["related_obj1"], True)
        self.assertIs(fields["var35"], True)
        self.assertNotIn("related_obj2", fields)
        for field in ("var03", "var32", "substate", "counter2"):
            self.assertNotIn(field, fields)
        slot["fields"]["state"] = 9
        self.assertNotIn("var35", field_applicability("ages", "enemy", slot))

    def test_big_bang_wave_spawner_fields_require_source_state_five(self):
        slot = native_object_slots(bytearray(0x8000))["part"][0]
        slot["occupied"] = True
        slot["fields"].update(id=0x49, subid=0xff, state=0)
        self.assertNotIn("var30", field_applicability("ages", "part", slot))
        slot["fields"]["state"] = 5
        fields = field_applicability("ages", "part", slot)
        for name in ("counter1", "var30", "var35"):
            self.assertIs(fields[name], True)
        self.assertNotIn("x_fixed", fields)
        self.assertNotIn("var30", field_applicability("seasons", "part", slot))

    def test_tower_soldier_facing_cooldown_is_scoped_to_initialized_guard(self):
        slot = native_object_slots(bytearray(0x8000))["interaction"][0]
        slot["occupied"] = True
        slot["fields"].update(id=0x40, subid=0x0c, state=0)
        fields = field_applicability("ages", "interaction", slot)
        self.assertIs(fields["x_fixed"], True)
        self.assertNotIn("invincibility_counter", fields)
        slot["fields"]["state"] = 1
        self.assertIs(field_applicability("ages", "interaction", slot)["invincibility_counter"], True)
        self.assertNotIn("invincibility_counter", field_applicability("seasons", "interaction", slot))

    def test_ground_treasure_modes_are_classified_after_treasure_data_load(self):
        for game in ("ages", "seasons"):
            slot = native_object_slots(bytearray(0x8000))["interaction"][0]
            slot["occupied"] = True
            slot["fields"].update(id=0x60, subid=0x25, state=0)
            fields = field_applicability(game, "interaction", slot)
            self.assertIs(fields["subid"], True)
            for name in ("var30", "var31", "var32", "collision_radius_y", "collision_radius_x"):
                self.assertNotIn(name, fields)
            slot["fields"].update(subid=0x3a, state=1)
            fields = field_applicability(game, "interaction", slot)
            for name in ("var30", "var31", "var32", "collision_radius_y", "collision_radius_x"):
                self.assertIs(fields[name], True)
            for name in ("var33", "var34", "var35"):
                self.assertIs(fields[name], True)
            slot["fields"].update(var31=3, substate=1)
            fields = field_applicability(game, "interaction", slot)
            for name in ("collision_radius_y", "collision_radius_x"):
                self.assertIs(fields[name], False)
            for name in ("var33", "var34", "var35", "counter1", "angle", "speed", "visible_flags"):
                self.assertIs(fields[name], True)
            slot["fields"]["substate"] = 2
            fields = field_applicability(game, "interaction", slot)
            self.assertNotIn("counter1", fields)
            for name in ("var33", "var34", "var35"):
                self.assertIs(fields[name], False)
            slot["fields"].update(var31=6, substate=1)
            fields = field_applicability(game, "interaction", slot)
            self.assertIs(fields["collision_radius_y"], False)
            self.assertIs(fields["counter1"], True)
            self.assertNotIn("angle", fields)
            self.assertNotIn("speed", fields)
            slot["fields"]["substate"] = 2
            fields = field_applicability(game, "interaction", slot)
            for name in ("var33", "var34", "var35"):
                self.assertIs(fields[name], False)
            for name in ("x_fixed", "y_fixed", "visible_flags"):
                self.assertIs(fields[name], True)
            slot["fields"]["state"] = 4
            self.assertNotIn("var31", field_applicability(game, "interaction", slot))

    def test_explosion_render_fields_require_initialized_shared_owner(self):
        for game in ("ages", "seasons"):
            slot = native_object_slots(bytearray(0x8000))["interaction"][0]
            slot["occupied"] = True
            slot["fields"].update(id=0x56, subid=0, state=0)
            fields = field_applicability(game, "interaction", slot)
            for name in ("var03", "state", "x_fixed", "y_fixed"):
                self.assertIs(fields[name], True)
            for name in ("anim_counter", "anim_parameter", "visible", "visible_flags"):
                self.assertNotIn(name, fields)
            slot["fields"]["state"] = 1
            fields = field_applicability(game, "interaction", slot)
            for name in ("anim_counter", "anim_parameter", "visible", "visible_flags"):
                self.assertIs(fields[name], True)

    def test_moonlit_falling_key_uses_actual_spawn_position(self):
        slot = native_object_slots(bytearray(0x8000))["interaction"][0]
        slot["occupied"] = True
        slot["fields"].update(id=0x21, subid=0x0e, state=0)
        fields = field_applicability("ages", "interaction", slot)
        for name in ("subid", "state", "x_fixed", "y_fixed"):
            self.assertIs(fields[name], True)
        self.assertNotIn("anim_counter", fields)
        self.assertNotIn("x_fixed", field_applicability("seasons", "interaction", slot))

    def test_moonlit_crystal_fields_follow_ages_part_owner_and_initialization(self):
        slot = native_object_slots(bytearray(0x8000))["part"][0]
        slot["occupied"] = True
        slot["fields"].update(id=0x24, subid=0x20, state=0)
        fields = field_applicability("ages", "part", slot)
        self.assertIs(fields["x_fixed"], True)
        self.assertNotIn("collision_type", fields)
        slot["fields"]["state"] = 1
        self.assertIs(field_applicability("ages", "part", slot)["collision_type"], True)
        self.assertNotIn("collision_type", field_applicability("seasons", "part", slot))

    def test_fireball_shooter_cooldown_is_owned_by_initialized_child(self):
        for game in ("ages", "seasons"):
            slot = native_object_slots(bytearray(0x8000))["enemy"][0]
            slot["occupied"] = True
            slot["fields"].update(id=0x50, subid=1, state=1)
            fields = field_applicability(game, "enemy", slot)
            self.assertIs(fields["y_fixed"], True)
            self.assertNotIn("x_fixed", fields)
            self.assertNotIn("counter1", fields)
            slot["fields"].update(subid=0x81, state=8)
            self.assertIs(field_applicability(game, "enemy", slot)["var03"], True)
            self.assertNotIn("counter1", field_applicability(game, "enemy", slot))
            slot["fields"]["state"] = 9
            self.assertIs(field_applicability(game, "enemy", slot)["counter1"], True)

    def test_puzzle_chest_source_coordinates_are_only_classified_for_actual_state_zero_predicates(self):
        slot = native_object_slots(bytearray(0x8000))["interaction"][0]
        slot["occupied"] = True
        for id, subid in ((0x21,0x11),(0x21,0x12),(0x21,0x15),(0x90,1),(0x90,3),(0x90,0x1a)):
            slot["fields"].update(id=id, subid=subid, state=0)
            fields = field_applicability("ages", "interaction", slot)
            self.assertIs(fields["x_fixed"], True)
            self.assertIs(fields["y_fixed"], True)
            self.assertNotIn("anim_counter", fields)
            self.assertNotIn("x_fixed", field_applicability("seasons", "interaction", slot))


    def test_minecart_gate_normalizes_subtype_before_reading_switch_and_animation_fields(self):
        slot = native_object_slots(bytearray(0x8000))["interaction"][0]
        slot["occupied"] = True
        slot["fields"].update(id=0x1b, subid=0x23, state=0)
        self.assertIs(field_applicability("ages", "interaction", slot)["subid"], True)
        self.assertNotIn("var03", field_applicability("ages", "interaction", slot))
        slot["fields"].update(subid=2, state=3)
        self.assertIs(field_applicability("ages", "interaction", slot)["var03"], True)
        self.assertIs(field_applicability("ages", "interaction", slot)["anim_counter"], True)
        self.assertNotIn("var03", field_applicability("seasons", "interaction", slot))

    def test_tingle_body_fall_registers_require_actual_falling_state(self):
        slot = native_object_slots(bytearray(0x8000))["interaction"][0]
        slot["occupied"] = True
        slot["fields"].update(id=0xc8, subid=0, state=1)
        fields = field_applicability("ages", "interaction", slot)
        self.assertIs(fields["z_fixed"], True)
        self.assertNotIn("speed_z", fields)
        slot["fields"]["state"] = 3
        self.assertIs(field_applicability("ages", "interaction", slot)["speed_z"], True)
        self.assertNotIn("speed_z", field_applicability("seasons", "interaction", slot))

    def test_frame_priority_is_specific_to_link_and_physical_parent_pages(self):
        for game in ("ages", "seasons"):
            slots = native_object_slots(bytearray(0x8000))["special"]
            for i, slot in enumerate(slots):
                slot["occupied"] = True
                slot["fields"].update(id=0 if i < 2 else 5, state=1)
                fields = field_applicability(game, "special", slot)
                if i == 1:
                    self.assertNotIn("var3f", fields)
                else:
                    self.assertIs(fields["var3f"], True)
                if i >= 2:
                    self.assertIs(fields["animation_pointer"], True)
                if i == 2:
                    self.assertIs(fields["var3a"], True)
                else:
                    self.assertNotIn("var3a", fields)

    def test_enemy_shutter_return_is_only_applicable_inside_native_subscript(self):
        for game, helper in (("ages", (0x46b1, 0x46b2, 0x46b5)),
                             ("seasons", (0x469a, 0x469b, 0x469e))):
            slot = native_object_slots(bytearray(0x8000))["interaction"][0]
            slot["occupied"] = True
            for cursor in helper:
                slot["fields"].update(id=0x1e, subid=9, state=1, related_obj2=cursor)
                fields = field_applicability(game, "interaction", slot)
                self.assertIs(fields["var35"], True)
                self.assertIs(fields["var36"], True)
            slot["fields"]["related_obj2"] = helper[-1] + 1
            self.assertNotIn("var35", field_applicability(game, "interaction", slot))
            slot["fields"].update(subid=4, related_obj2=helper[0])
            self.assertIs(field_applicability(game, "interaction", slot)["var35"], True)
            slot["fields"].update(subid=0x14)
            self.assertNotIn("var35", field_applicability(game, "interaction", slot))

    def test_projectile_reaction_mask_follows_physical_collision_gate(self):
        for game in ("ages", "seasons"):
            part = native_object_slots(bytearray(0x8000))["part"][0]
            part["occupied"] = True
            for identity in (0x18, 0x1a, 0x1d, 0x1f, 0x21):
                part["fields"].update(id=identity, state=1, collision_type=identity | 0x80)
                self.assertIs(field_applicability(game, "part", part)["var3e"], True)
                part["fields"]["collision_type"] = identity
                self.assertIs(field_applicability(game, "part", part)["var3e"], False)

    def test_link_contact_mask_only_when_actual_contact_is_published(self):
        for game in ("ages", "seasons"):
            link = native_object_slots(bytearray(0x8000))["special"][0]
            link["occupied"] = True
            link["fields"].update(id=0, state=1, var2a=8)
            self.assertIs(field_applicability(game, "special", link)["var2a"], True)
            link["fields"]["var2a"] = 0
            self.assertNotIn("var2a", field_applicability(game, "special", link))

    def test_nayru_link_motion_fields_follow_actual_substates(self):
        slot = native_object_slots(bytearray(0x8000))["special"][0]
        slot["occupied"] = True
        slot["fields"].update(id=8, subid=3, state=1, substate=5)
        fields = field_applicability("ages", "special", slot)
        for name in ("subid", "state", "substate", "counter1", "angle", "speed"):
            self.assertIs(fields[name], True)
        self.assertNotIn("counter1", field_applicability("seasons", "special", slot))
        slot["fields"].update(subid=4, substate=2)
        fields = field_applicability("ages", "special", slot)
        self.assertIs(fields["counter1"], True)
        self.assertNotIn("angle", fields)
        self.assertNotIn("speed", fields)
        slot["fields"]["substate"] = 1
        self.assertNotIn("counter1", field_applicability("ages", "special", slot))

    def test_impa_link_motion_uses_only_source_dispatch_and_active_waits(self):
        slot = native_object_slots(bytearray(0x8000))["special"][0]
        slot["occupied"] = True
        for subid, waits, moves, terminal in ((1, (0, 2, 3), (1, 3), 4),
                                               (2, (2, 5, 7), (1, 3, 4, 6), 8),
                                               (6, (), (0,), 2)):
            for substate in range(terminal + 1):
                slot["fields"].update(id=8, subid=subid, state=1, substate=substate)
                fields = field_applicability("ages", "special", slot)
                for name in ("subid", "state", "substate"):
                    self.assertIs(fields[name], True)
                self.assertEqual("counter1" in fields, substate in waits)
                self.assertEqual("angle" in fields, substate in moves)
                self.assertEqual("speed" in fields, substate in moves)
                self.assertEqual("counter1" in field_applicability("seasons", "special", slot),
                                 subid == 1 and substate in (1, 2, 3, 4, 5) or subid == 2 and substate == 2)
            slot["fields"]["state"] = 0
            fields = field_applicability("ages", "special", slot)
            self.assertNotIn("substate", fields)
            self.assertNotIn("counter1", fields)
            self.assertNotIn("angle", fields)

    def test_shared_peahat_audit_classifies_actual_flight_and_visibility(self):
        slot = native_object_slots(bytearray(0x8000))["enemy"][0]
        slot["occupied"] = True
        slot["fields"].update(id=0x3e, subid=0, state=8)
        for game in ("ages", "seasons"):
            for state in (8, 9, 10, 11):
                slot["fields"]["state"] = state
                fields = field_applicability(game, "enemy", slot)
                for name in ("counter1", "visible_flags", "collision_mode", "z_fixed", "animation_pointer"):
                    self.assertIs(fields[name], True)
                self.assertEqual("speed" in fields, state != 8)
                self.assertNotIn("var30", fields)
                self.assertNotIn("speed_z", fields)

    def test_shared_water_tektite_audit_classifies_swim_and_rest(self):
        slot = native_object_slots(bytearray(0x8000))["enemy"][0]
        slot["occupied"] = True
        slot["fields"].update(id=0x3a, subid=0, state=8)
        for game in ("ages", "seasons"):
            for state in (8, 9):
                slot["fields"]["state"] = state
                fields = field_applicability(game, "enemy", slot)
                for name in ("counter1", "visible_flags", "collision_mode", "stun_counter", "animation_pointer"):
                    self.assertIs(fields[name], True)
                self.assertEqual("speed" in fields, state == 8)
                self.assertEqual("angle" in fields, state == 8)
                self.assertNotIn("var30", fields)
                self.assertNotIn("related_obj2", fields)

    def test_shared_tektite_audit_classifies_actual_motion_and_waits(self):
        slot = native_object_slots(bytearray(0x8000))["enemy"][0]
        slot["occupied"] = True
        slot["fields"].update(id=0x30, subid=0, state=8)
        for game in ("ages", "seasons"):
            for state in (8, 9, 10, 11):
                slot["fields"]["state"] = state
                fields = field_applicability(game, "enemy", slot)
                for name in ("state", "visible_flags", "animation_pointer", "collision_radius_y", "z_fixed"):
                    self.assertIs(fields[name], True)
                self.assertEqual("counter1" in fields, state == 8)
                self.assertEqual("counter2" in fields, state == 9)
                self.assertEqual("speed_z" in fields, state == 11)
                self.assertEqual("var30" in fields, state == 11)
                self.assertNotIn("related_obj2", fields)

    def test_seasons_imprisonment_draw_and_motion_are_source_scoped(self):
        slot = native_object_slots(bytearray(0x8000))["interaction"][0]
        slot["occupied"] = True
        for subid in range(6):
            slot["fields"].update(id=0x4f, subid=subid, state=1, substate=1)
            fields = field_applicability("seasons", "interaction", slot)
            for field in ("visible_flags", "x_fixed", "counter1"):
                self.assertIs(fields[field], True)
            self.assertEqual("animation_pointer" in fields, subid in (0, 3, 5))
            self.assertEqual("counter2" in fields, subid == 3)
            self.assertEqual("z_fixed" in fields, subid == 0)
            self.assertEqual("angle" in fields, subid in (3, 4))
            self.assertNotIn("stun_counter", fields)
            slot["fields"]["state"] = 0
            self.assertNotIn("visible_flags", field_applicability("seasons", "interaction", slot))

    def test_ages_floor_color_worker_uses_control_tile_and_counter(self):
        slot = native_object_slots(bytearray(0x8000))["interaction"][0]
        slot["occupied"] = True
        for subid in (0, 1):
            for state in (0, 1):
                slot["fields"].update(id=0x22, subid=subid, state=state)
                fields = field_applicability("ages", "interaction", slot)
                self.assertEqual("var03" in fields, subid == 1 or state == 1)
                self.assertEqual("var30" in fields, subid == 1 and state == 1)
                self.assertEqual("counter1" in fields, subid == 1 and state == 1)
                self.assertNotIn("visible_flags", fields)

    def test_ages_floor_toggle_is_logic_only(self):
        slot = native_object_slots(bytearray(0x8000))["interaction"][0]
        slot["occupied"] = True
        for subid in (0, 1):
            for state in (0, 1):
                slot["fields"].update(id=0x15, subid=subid, state=state)
                fields = field_applicability("ages", "interaction", slot)
                self.assertEqual("var30" in fields, state != subid)
                self.assertEqual("var03" in fields, subid == 1 and state == 0)
                self.assertNotIn("visible_flags", fields)

    def test_miniboss_portal_fields_follow_native_handler(self):
        for game in ("ages", "seasons"):
            slot = native_object_slots(bytearray(0x8000))["interaction"][0]
            slot["occupied"] = True
            for subid in (0, 1, 2):
                for state in range(4):
                    slot["fields"].update(id=0x7e, subid=subid, state=state)
                    fields = field_applicability(game, "interaction", slot)
                    self.assertEqual("counter1" in fields, subid == 0 and state == 3)
                    self.assertEqual("visible_flags" in fields, subid == 0 and state != 0)

    def test_seasons_dance_partner_is_page_only(self):
        slot = native_object_slots(bytearray(0x8000))["special"][0]
        slot["occupied"] = True
        for game in ("ages", "seasons"):
            for subid in (1, 2):
                for state, substate in ((0, 0), (1, 0), (1, 6), (1, 7)):
                    slot["fields"].update(id=8, subid=subid, state=state, substate=substate)
                    fields = field_applicability(game, "special", slot)
                    self.assertEqual("related_obj2_page" in fields, game == "seasons" and subid == 1 and state == 1 and substate <= 6)
                    self.assertNotIn("related_obj2", fields)

    def test_ages_fairy_and_companion_parent_logic_is_source_scoped(self):
        slot = native_object_slots(bytearray(0x8000))["interaction"][0]
        slot["occupied"] = True
        for state in (0, 1, 2, 3):
            slot["fields"].update(id=0x6c, subid=1, state=state)
            fields = field_applicability("ages", "interaction", slot)
            self.assertEqual("var38" in fields, state != 0)
            self.assertNotIn("visible_flags", fields)
            slot["fields"].update(id=0x71, subid=10, state=state)
            fields = field_applicability("ages", "interaction", slot)
            self.assertEqual("var39" in fields, state != 0)
            self.assertEqual("counter1" in fields, state != 0)
            self.assertNotIn("var39", field_applicability("seasons", "interaction", slot))

    def test_ages_flute_reward_render_state_only_when_owned_and_visible(self):
        slot = native_object_slots(bytearray(0x8000))["interaction"][0]
        slot["occupied"] = True
        for state in (1, 2, 3):
            # Native reward states 1/2 have not created their presentation;
            # a fabricated visible bit would itself admit the shared renderer.
            for flags in ((0, 0x80) if state == 3 else (0,)):
                slot["fields"].update(id=0x71, subid=10, state=state, visible_flags=flags, visible=bool(flags & 0x80))
                fields = field_applicability("ages", "interaction", slot)
                self.assertEqual("visible_flags" in fields, state == 3)
                self.assertEqual("oam_flags" in fields, state == 3 and flags != 0)

    def test_ages_discovered_fairy_state_owns_collision_and_draw_flags(self):
        slot = native_object_slots(bytearray(0x8000))["interaction"][0]
        slot["occupied"] = True
        for state in (0, 1):
            slot["fields"].update(id=0x49, subid=1, state=state)
            fields = field_applicability("ages", "interaction", slot)
            self.assertIs(fields["var03"], True)
            self.assertEqual("collision_radius_y" in fields, state == 1)
            self.assertEqual("visible_flags" in fields, state == 1)
            self.assertNotIn("var38", fields)

    def test_ages_fairy_flight_state_owns_motion_and_draw_flags(self):
        slot = native_object_slots(bytearray(0x8000))["interaction"][0]
        slot["occupied"] = True
        for subid in (0, 1, 3, 4, 5):
            for state in (0, 1, 2):
                slot["fields"].update(id=0x49, subid=subid, state=state)
                fields = field_applicability("ages", "interaction", slot)
                self.assertEqual("var38" in fields, subid in (0, 3, 4) and state != 0)
                self.assertEqual("visible_flags" in fields, (subid in (0, 3, 4) and state != 0) or (subid in (1, 5) and state == 1))
                self.assertNotIn("var38", field_applicability("seasons", "interaction", slot))

    def test_ages_patrolling_worker_uses_real_script_and_motion_fields(self):
        slot = native_object_slots(bytearray(0x8000))["interaction"][0]
        slot["occupied"] = True
        slot["fields"].update(id=0x58, subid=3, state=1)
        fields = field_applicability("ages", "interaction", slot)
        for field in ("var3f", "var3e", "var31", "counter1", "x_fixed", "var32", "anim_counter"):
            self.assertIs(fields[field], True)
        slot["fields"]["state"] = 0
        self.assertNotIn("var3f", field_applicability("ages", "interaction", slot))

    def test_ages_placed_forest_fairy_uses_its_native_text_and_render_state(self):
        slot = native_object_slots(bytearray(0x8000))["interaction"][0]
        slot["occupied"] = True
        for subid in range(5, 17):
            for state in (0, 1):
                slot["fields"].update(id=0x49, subid=subid, state=state)
                fields = field_applicability("ages", "interaction", slot)
                self.assertIs(fields["state"], True)
                self.assertEqual("oam_flags" in fields, state == 1)
                self.assertEqual("var32" in fields, state == 1 and subid != 11)
                self.assertNotIn("collision_radius_y", fields)
                self.assertNotIn("var32", field_applicability("seasons", "interaction", slot))

    def test_remote_maku_text_selector_is_used_but_neighbor_unused(self):
        slot = native_object_slots(bytearray(0x8000))["interaction"][0]
        slot["occupied"] = True
        slot["fields"].update(id=0x8a, subid=0, state=1)
        fields = field_applicability("ages", "interaction", slot)
        self.assertIs(fields["var3f"], True)
        self.assertIs(fields["var3e"], False)
        slot["fields"]["state"] = 0
        self.assertNotIn("var3f", field_applicability("ages", "interaction", slot))
        self.assertNotIn("var3f", field_applicability("seasons", "interaction", slot))

    def test_ages_ricky_controller_identity_is_source_scoped(self):
        slot = native_object_slots(bytearray(0x8000))["interaction"][0]
        slot["occupied"] = True
        for state in (0, 1):
            slot["fields"].update(id=0x71, subid=3, state=state)
            fields = field_applicability("ages", "interaction", slot)
            self.assertIs(fields["subid"], True)
            self.assertIs(fields["state"], True)
            self.assertNotIn("counter1", fields)
            self.assertNotIn("visible_flags", fields)
            self.assertNotIn("state", field_applicability("seasons", "interaction", slot))

    def test_shared_enemy_chest_state_is_source_scoped(self):
        for game in ("ages", "seasons"):
            slot = native_object_slots(bytearray(0x8000))["interaction"][0]
            slot["occupied"] = True
            for subid in (1, 2, 3):
                for state in range(3):
                    slot["fields"].update(id=0x12, subid=subid, state=state)
                    fields = field_applicability(game, "interaction", slot)
                    self.assertEqual("counter1" in fields, subid == 2 and state != 0)
                    self.assertEqual("collision_radius_y" in fields, subid == 2 and state == 2)
                    self.assertNotIn("visible_flags", fields)

    def test_common_moving_platform_motion_is_source_scoped(self):
        for game in ("ages", "seasons"):
            slot = native_object_slots(bytearray(0x8000))["interaction"][0]
            slot["occupied"] = True
            for state, substate in ((0, 0), (1, 0), (1, 1)):
                slot["fields"].update(id=0x79, subid=1, state=state, substate=substate)
                fields = field_applicability(game, "interaction", slot)
                self.assertIs(fields["state"], True)
                self.assertEqual("var32" in fields, state == 1)
                self.assertEqual("related_obj2" in fields, state == 1)
                self.assertEqual("angle" in fields, state == 1 and substate == 1)
                self.assertNotIn("anim_counter", fields)

    def test_common_orb_retains_actual_toggle_and_palette(self):
        for game in ("ages", "seasons"):
            slot = native_object_slots(bytearray(0x8000))["part"][0]
            slot["occupied"] = True
            slot["fields"].update(id=3, subid=1, state=0)
            fields = field_applicability(game, "part", slot)
            self.assertIs(fields["state"], True)
            self.assertNotIn("var03", fields)
            self.assertNotIn("oam_flags", fields)
            slot["fields"]["state"] = 1
            fields = field_applicability(game, "part", slot)
            for field in ("var03", "visible_flags", "oam_flags", "oam_flags_backup"):
                self.assertIs(fields[field], True)
            self.assertNotIn("speed", fields)

    def test_seasons_troupe_draw_and_motion_are_source_scoped(self):
        slot = native_object_slots(bytearray(0x8000))["interaction"][0]
        slot["occupied"] = True
        for subid in range(8):
            slot["fields"].update(id=0x4e, subid=subid, state=1, substate=3)
            fields = field_applicability("seasons", "interaction", slot)
            for field in ("visible_flags", "x_fixed", "animation_pointer"):
                self.assertIs(fields[field], True)
            self.assertEqual("counter1" in fields, subid != 5)
            self.assertEqual("collision_radius_x" in fields, subid != 7)
            self.assertEqual("angle" in fields, subid < 5)
            self.assertNotIn("stun_counter", fields)
            slot["fields"]["state"] = 0
            self.assertNotIn("visible_flags", field_applicability("seasons", "interaction", slot))

    def test_seasons_din_motion_is_source_scoped(self):
        slot = native_object_slots(bytearray(0x8000))["interaction"][0]
        slot["occupied"] = True
        for substate in range(7):
            slot["fields"].update(id=0x4e, subid=6, state=1, substate=substate)
            fields = field_applicability("seasons", "interaction", slot)
            self.assertEqual("angle" in fields, substate == 6)
            self.assertEqual("speed" in fields, substate == 6)

    def test_seasons_opening_link_countdown_is_specific_to_source_waits(self):
        slot = native_object_slots(bytearray(0x8000))["special"][0]
        slot["occupied"] = True
        for subid, waits, last in ((1, (1, 2, 3, 4, 5, 8, 9, 10, 12, 14, 17, 18, 19), 21), (2, (2,), 3)):
            for substate in range(last + 1):
                slot["fields"].update(id=8, subid=subid, state=1, substate=substate)
                fields = field_applicability("seasons", "special", slot)
                self.assertIs(fields["substate"], True)
                self.assertEqual("counter1" in fields, substate in waits)
                self.assertEqual("speed_z" in fields, subid == 1 and substate in (13, 16) or subid == 2 and substate == 1)
                self.assertEqual("angle" in fields, subid == 1 and substate in (13, 18, 20))
                self.assertEqual("speed" in fields, subid == 1 and substate in (13, 18, 20))
                for field in ("visible_flags", "oam_flags", "oam_flags_backup"):
                    self.assertIs(fields[field], True)
                self.assertNotIn("oam_tile_base", fields)
            slot["fields"]["state"] = 0
            fields = field_applicability("seasons", "special", slot)
            self.assertNotIn("counter1", fields)
            self.assertNotIn("oam_flags", fields)

    def test_ages_link_path_cursor_is_only_applicable_while_admitted(self):
        slot = native_object_slots(bytearray(0x8000))["special"][0]
        slot["occupied"] = True
        slot["fields"].update(id=8, subid=5, state=1)
        fields = field_applicability("ages", "special", slot)
        for field in ("var03", "var3d", "direction", "angle", "speed", "visible_flags", "oam_flags", "oam_flags_backup"):
            self.assertIs(fields[field], True)
        self.assertNotIn("counter1", fields)
        self.assertNotIn("var3d", field_applicability("seasons", "special", slot))
        slot["fields"]["state"] = 0
        self.assertNotIn("var3d", field_applicability("ages", "special", slot))

    def test_ages_cutscene_visual_init_is_specific_to_proven_admitted_subtypes(self):
        slot = native_object_slots(bytearray(0x8000))["special"][0]
        slot["occupied"] = True
        for subid in (1, 2, 3, 4, 5, 6, 7):
            slot["fields"].update(id=8, subid=subid, state=1)
            fields = field_applicability("ages", "special", slot)
            for name in ("visible_flags", "oam_flags", "oam_flags_backup"):
                self.assertIs(fields[name], True)
            self.assertNotIn("oam_tile_base", fields)
            slot["fields"]["state"] = 0
            self.assertNotIn("oam_flags", field_applicability("ages", "special", slot))
        slot["fields"].update(subid=7, state=1)
        self.assertIs(field_applicability("ages", "special", slot)["counter1"], True)
        self.assertNotIn("counter1", field_applicability("seasons", "special", slot))

    def test_bracelet_bomb_lift_animation_is_physical_parent_only(self):
        for game in ("ages", "seasons"):
            for identity in (3, 0x16):
                slots = native_object_slots(bytearray(0x8000))["special"]
                for i, slot in enumerate(slots):
                    slot["occupied"] = True
                    slot["fields"].update(id=identity, state=2)
                    fields = field_applicability(game, "special", slot)
                    for name in ("animation_pointer", "anim_counter", "anim_parameter", "var31"):
                        if i >= 2:
                            self.assertIs(fields[name], True)
                        else:
                            self.assertNotIn(name, fields)
                    slot["fields"]["state"] = 3
                    self.assertNotIn("animation_pointer", field_applicability(game, "special", slot))
                    if i >= 2:
                        slot["fields"].update(state=1, anim_parameter=0xff)
                        fields = field_applicability(game, "special", slot)
                        if identity == 0x16:
                            self.assertIs(fields["animation_pointer"], True)
                        else:
                            self.assertNotIn("animation_pointer", fields)
                        slot["fields"].update(state=5, anim_parameter=1)
                        if identity == 0x16:
                            self.assertIs(field_applicability(game, "special", slot)["anim_parameter"], True)
                        else:
                            self.assertNotIn("anim_parameter", field_applicability(game, "special", slot))
                        slot["fields"].update(state=4, anim_parameter=4)
                        self.assertIs(field_applicability(game, "special", slot)["animation_pointer"], True)
                        slot["fields"]["anim_parameter"] = 0xff
                        terminal = field_applicability(game, "special", slot)
                        self.assertIs(terminal["anim_parameter"], True)
                        self.assertIs(terminal["animation_pointer"], False)


    def test_walk_variant_follows_real_parent_priority_and_grab_gate(self):
        raw = bytearray(0x8000)
        raw[0x1000] = 3
        raw[0x1030] = 0x10
        raw[0x101a] = 0x80
        raw[0x103f] = 0x20
        raw[0x123f] = 0x20
        slots = native_object_slots(raw, compact=True)
        self.assertTrue(walk_variant_applicability("ages", slots, {"grab": 0}))
        self.assertIsNone(walk_variant_applicability("ages", slots, {"grab": 0x40}))
        self.assertFalse(walk_variant_applicability("seasons", slots, {"grab": 0x40}))
        raw[0x101a] = 0
        self.assertFalse(walk_variant_applicability("ages", native_object_slots(raw, compact=True), {"grab": 0}))
        raw[0x101a] = 0x80
        # Native early return reads even an empty physical parent page.
        raw[0x153f] = 0x40
        slots = native_object_slots(raw, compact=True)
        self.assertFalse(slots["special"][5]["occupied"])
        result = walk_variant_applicability("ages", slots, {"grab": 0})
        self.assertIs(result, False)
        self.assertIs(field_applicability("ages", "special", slots["special"][0], walk_variant=result)["var34"], False)
        self.assertNotIn("var34", field_applicability("ages", "special", slots["special"][0]))
        # Local coverage status must never turn an unused native field into a match.
        clone = copy.deepcopy(slots["special"][0]); clone["fields"].pop("var34")
        differences, missing, _ = slot_comparison(slots["special"][0], clone)
        counts, missing_fields, _ = classify("ages", "special", slots["special"][0], clone, missing, differences, walk_variant=result)
        self.assertEqual(counts["proven_inapplicable"], 2)
        self.assertNotIn("var34", missing_fields)

    def test_shadow_identity_and_rendering_not_unused_combat_or_animation_cursor(self):
        for game in ("ages", "seasons"):
            slot = native_object_slots(bytearray(0x8000))["part"][0]
            slot["occupied"] = True
            slot["fields"].update(id=7, subid=1, state=1)
            fields = field_applicability(game, "part", slot)
            for field in ("var30", "related_obj1", "subid", "var03", "z_fixed", "visible_flags", "sprite_tile_offset"):
                self.assertIs(fields[field], True)
            for field in ("health", "collision_type", "related_obj2", "animation_pointer", "anim_counter", "anim_parameter", "oam_tile_base"):
                self.assertIs(fields[field], False)
            slot["fields"]["state"] = 0
            self.assertNotIn("var30", field_applicability(game, "part", slot))
            self.assertNotIn("animation_pointer", field_applicability(game, "part", slot))
            slot["fields"].update(id=0x18, state=1)
            self.assertIs(field_applicability(game, "part", slot)["collision_type"], True)

    def test_impa_follower_cache_is_used_only_by_ages_possessed_follower(self):
        for game in ("ages", "seasons"):
            slot = native_object_slots(bytearray(0x8000))["interaction"][2]
            slot["occupied"] = True
            for subid in (0, 1):
                for substate in (0, 1, 2, 0x0d, 0x0e):
                    slot["fields"].update(id=0x31, subid=subid, state=1, substate=substate)
                    fields = field_applicability(game, "interaction", slot)
                    for name in ("direction", "var37", "var38", "var39"):
                        if game == "ages" and subid == 0 and substate in (1, 0x0d):
                            self.assertIs(fields[name], True)
                        else:
                            self.assertNotIn(name, fields)

    def test_keese_initialized_render_palette_is_applicable_in_both_roms(self):
        for game in ("ages", "seasons"):
            for state in (0, 8, 9, 10):
                for subid in (0, 1):
                    slot = native_object_slots(bytearray(0x8000))["enemy"][0]
                    slot["occupied"] = True
                    slot["fields"].update(id=0x32, subid=subid, state=state)
                    fields = field_applicability(game, "enemy", slot)
                    for name in ("oam_flags", "oam_flags_backup", "sprite_tile_offset"):
                        if state == 0:
                            self.assertNotIn(name, fields)
                        else:
                            self.assertIs(fields[name], True)
                    if state != 0:
                        self.assertIs(fields["oam_tile_base"], False)

    def test_stalfos_visibility_tracks_regular_source_render_and_jump_states(self):
        for game in ("ages", "seasons"):
            slot = native_object_slots(bytearray(0x8000))["enemy"][0]
            slot["occupied"] = True
            for state in (0, 3, 5, 8, 9, 11, 12, 13, 14, 15, 16):
                slot["fields"].update(id=0x31, subid=2, state=state)
                fields = field_applicability(game, "enemy", slot)
                if state >= 8:
                    self.assertIs(fields["visible_flags"], True)
                else:
                    self.assertNotIn("visible_flags", fields)

    def test_zol_retains_draw_flags_and_distinct_green_emergence_latch(self):
        for game in ("ages", "seasons"):
            slot = native_object_slots(bytearray(0x8000))["enemy"][0]
            slot["occupied"] = True
            for subid in (0, 1):
                slot["fields"].update(id=0x34, subid=subid, state=11)
                fields = field_applicability(game, "enemy", slot)
                self.assertIs(fields["visible_flags"], True)
                if subid == 0:
                    self.assertIs(fields["var30"], True)
                else:
                    self.assertNotIn("var30", fields)
                slot["fields"].update(state=0)
                self.assertNotIn("visible_flags", field_applicability(game, "enemy", slot))

    def test_wall_shooter_cooldown_and_identity_are_applicable_but_not_arrow_combat(self):
        for game in ("ages", "seasons"):
            slot = native_object_slots(bytearray(0x8000))["part"][0]
            slot["occupied"] = True
            slot["fields"].update(id=0x25, subid=2, state=1)
            fields = field_applicability(game, "part", slot)
            for field in ("subid", "state", "angle", "counter1", "x_fixed", "visible"):
                self.assertIs(fields[field], True)
            for field in ("collision_type", "damage", "anim_counter", "oam_tile_base"):
                self.assertIs(fields[field], False)
            slot["fields"].update(id=0x1a, subid=1)
            self.assertIs(field_applicability(game, "part", slot)["collision_type"], True)

    def test_kill_puff_terminal_does_not_consume_animation_counter(self):
        for game in ("ages", "seasons"):
            slot = native_object_slots(bytearray(0x8000))["interaction"][2]
            slot["occupied"] = True
            slot["fields"].update(id=8, subid=0, state=1, anim_parameter=0)
            self.assertIs(field_applicability(game, "interaction", slot)["anim_counter"], True)
            slot["fields"]["anim_parameter"] = 0xff
            result = field_applicability(game, "interaction", slot)
            self.assertIs(result["anim_counter"], False)
            self.assertIs(result["anim_parameter"], True)
            self.assertIs(result["collision_type"], False)
            self.assertNotIn("counter2", result)

    def test_seasons_opening_music_uses_retained_volume_not_sprite_fields(self):
        slot = native_object_slots(bytearray(0x8000))["interaction"][2]
        slot["occupied"] = True
        slot["fields"].update(id=0x85, subid=0, state=0)
        self.assertNotIn("var37", field_applicability("seasons", "interaction", slot))
        slot["fields"]["state"] = 1
        fields = field_applicability("seasons", "interaction", slot)
        self.assertIs(fields["var37"], True)
        self.assertIs(fields["state"], True)
        self.assertIs(fields["animation_pointer"], False)
        self.assertIs(fields["collision_type"], False)
        self.assertNotIn("var37", field_applicability("ages", "interaction", slot))

    def test_seasons_temple_explosion_consumes_scene_latch_and_real_animation(self):
        slot = native_object_slots(bytearray(0x8000))["interaction"][2]
        slot["occupied"] = True
        slot["fields"].update(id=0x86, subid=4, state=0)
        self.assertNotIn("var03", field_applicability("seasons", "interaction", slot))
        slot["fields"]["state"] = 1
        fields = field_applicability("seasons", "interaction", slot)
        for field in ("var03", "x_fixed", "y_fixed", "anim_counter", "anim_parameter", "animation_pointer"):
            self.assertIs(fields[field], True)
        self.assertIs(fields["speed"], False)
        self.assertIs(fields["collision_type"], False)
        self.assertNotIn("var03", field_applicability("ages", "interaction", slot))

    def test_seasons_temple_layers_use_coordinates_only_when_visible(self):
        slot = native_object_slots(bytearray(0x8000))["interaction"][2]
        slot["occupied"] = True
        slot["fields"].update(id=0x77, subid=1, state=1, visible_flags=0x83)
        fields = field_applicability("seasons", "interaction", slot)
        self.assertIs(fields["x_fixed"], True)
        self.assertIs(fields["y_fixed"], True)
        self.assertIs(fields["anim_counter"], False)
        slot["fields"]["visible_flags"] = 3
        self.assertIs(field_applicability("seasons", "interaction", slot)["x_fixed"], False)
        self.assertNotIn("x_fixed", field_applicability("ages", "interaction", slot))

    def test_seasons_lightning_uses_animation_only_in_applied_flash_row(self):
        slot = native_object_slots(bytearray(0x8000))["interaction"][2]
        slot["occupied"] = True
        slot["fields"].update(id=0x88, subid=1, state=1, substate=1, counter2=2, var30=1, visible_flags=0x82)
        fields = field_applicability("seasons", "interaction", slot)
        for field in ("var30", "counter2", "animation_pointer", "anim_counter", "x_fixed"):
            self.assertIs(fields[field], True)
        slot["fields"]["var30"] = 0
        self.assertIs(field_applicability("seasons", "interaction", slot)["anim_counter"], False)
        self.assertNotIn("var30", field_applicability("ages", "interaction", slot))

    def test_din_animation_control_is_specific_to_forest_script(self):
        slot = native_object_slots(bytearray(0x8000))["interaction"][2]
        slot["occupied"] = True
        slot["fields"].update(id=0xa5, subid=9, state=1, counter2=5, z_fixed=-256)
        fields = field_applicability("seasons", "interaction", slot)
        for field in ("var38", "counter1", "counter2", "angle", "speed_z"):
            self.assertIs(fields[field], True)
        slot["fields"].update(subid=6)
        fields = field_applicability("seasons", "interaction", slot)
        self.assertIs(fields["var38"], False)
        self.assertIs(fields["speed_z"], False)
        self.assertIs(fields["z_fixed"], True)
        self.assertNotIn("var38", field_applicability("ages", "interaction", slot))

    def test_ages_cube_light_sensor_tracks_the_actual_last_cube_position(self):
        slot = native_object_slots(bytearray(0x8000))["interaction"][2]
        slot["occupied"] = True
        slot["fields"].update(id=0x21, subid=3, state=0)
        self.assertNotIn("var03", field_applicability("ages", "interaction", slot))
        slot["fields"]["state"] = 1
        fields = field_applicability("ages", "interaction", slot)
        self.assertIs(fields["var03"], True)
        self.assertIs(fields["x_fixed"], True)
        self.assertIs(fields["anim_counter"], False)
        slot["fields"]["subid"] = 13
        self.assertNotIn("var03", field_applicability("ages", "interaction", slot))
        slot["fields"]["subid"] = 3
        self.assertNotIn("var03", field_applicability("seasons", "interaction", slot))

    def test_dungeon_script_wait_counters_and_crystal_event_are_source_owned(self):
        slot = native_object_slots(bytearray(0x8000))["interaction"][2]
        slot["occupied"] = True
        slot["fields"].update(id=0x20, subid=1, state=1)
        for game in ("ages", "seasons"):
            fields = field_applicability(game, "interaction", slot)
            self.assertIs(fields["counter1"], True)
            self.assertIs(fields["counter2"], True)
            self.assertNotIn("collision_radius_x", fields)
        slot["fields"].update(id=0x21, subid=0x0d)
        self.assertIs(field_applicability("ages", "interaction", slot)["counter2"], True)
        self.assertNotIn("counter2", field_applicability("seasons", "interaction", slot))

    def test_ages_king_moblin_uses_phase_specific_counters_and_relations(self):
        slot = native_object_slots(bytearray(0x8000))["enemy"][0]
        slot["occupied"] = True
        slot["fields"].update(id=0x7f, subid=0, state=9)
        fields = field_applicability("ages", "enemy", slot)
        for field in ("var30", "var31", "counter1", "animation_pointer"):
            self.assertIs(fields[field], True)
        self.assertNotIn("counter2", fields)
        slot["fields"]["state"] = 0x0c
        fields = field_applicability("ages", "enemy", slot)
        self.assertIs(fields["counter2"], True)
        self.assertIs(fields["related_obj2"], True)
        self.assertNotIn("counter1", fields)
        self.assertNotIn("var30", fields)
        slot["fields"]["state"] = 0x11
        self.assertIs(field_applicability("ages", "enemy", slot)["var32"], True)
        slot["fields"]["state"] = 0x14
        fields = field_applicability("ages", "enemy", slot)
        self.assertIs(fields["var33"], True)
        self.assertIs(fields["counter1"], True)
        self.assertNotIn("var32", fields)
        self.assertNotIn("var33", field_applicability("seasons", "enemy", slot))
        slot["fields"].update(state=0x0b, collision_type=0xff)
        self.assertIs(field_applicability("ages", "enemy", slot)["collision_radius_x"], True)
        slot["fields"].update(state=0x12, health=0)
        self.assertIs(field_applicability("ages", "enemy", slot)["speed"], False)
        slot["fields"]["health"] = 1
        self.assertIs(field_applicability("ages", "enemy", slot)["speed"], True)
        slot["fields"]["state"] = 0x0b
        slot["fields"]["collision_type"] = 0x7f
        self.assertNotIn("collision_radius_x", field_applicability("ages", "enemy", slot))
        slot["fields"].update(id=0x56, state=4, collision_type=0x56)
        fields = field_applicability("ages", "enemy", slot)
        for field in ("collision_radius_x", "collision_mode", "damage", "var3d", "var3e"):
            self.assertIs(fields[field], False)
        self.assertIs(fields["related_obj2"], True)
        self.assertIs(fields["oam_flags"], True)
        self.assertNotIn("collision_radius_x", field_applicability("seasons", "enemy", slot))

    def test_ages_king_bomb_latch_and_fuse_are_independent_part_owners(self):
        slot = native_object_slots(bytearray(0x8000))["part"][0]
        slot["occupied"] = True
        slot["fields"].update(id=0x3f, state=3)
        f = field_applicability("ages", "part", slot)
        for field in ("var31", "counter1", "counter2", "related_obj1", "speed_z"):
            self.assertIs(f[field], True)
        self.assertNotIn("var30", f)
        slot["fields"]["state"] = 5
        f = field_applicability("ages", "part", slot)
        self.assertIs(f["var30"], True)
        self.assertNotIn("var31", f)
        slot["fields"].update(id=0x47, state=3)
        f = field_applicability("ages", "part", slot)
        self.assertIs(f["collision_radius_x"], True)
        self.assertIs(f["related_obj1"], True)
        self.assertNotIn("var30", f)
        self.assertNotIn("var31", field_applicability("seasons", "part", slot))

    def test_ages_iron_mask_switch_hook_and_direction_owners(self):
        slot = native_object_slots(bytearray(0x8000))["enemy"][0]
        slot["occupied"] = True
        slot["fields"].update(id=0x1c, subid=0, state=8)
        f = field_applicability("ages", "enemy", slot)
        for field in ("state", "collision_mode", "counter1", "direction", "angle", "speed"):
            self.assertIs(f[field], True)
        self.assertNotIn("substate", f)
        slot["fields"].update(state=3, substate=2)
        f = field_applicability("ages", "enemy", slot)
        self.assertIs(f["substate"], True)
        self.assertIs(f["z_fixed"], True)
        self.assertNotIn("speed", f)
        slot["fields"].update(state=8, subid=1)
        self.assertIs(field_applicability("ages", "enemy", slot)["angle"], True)
        self.assertNotIn("direction", field_applicability("ages", "enemy", slot))
        self.assertNotIn("substate", field_applicability("seasons", "enemy", slot))

    def test_fire_keese_torch_target_and_scan_use_source_lifecycle(self):
        slot = native_object_slots(bytearray(0x8000))["enemy"][0]
        slot["occupied"] = True
        slot["fields"].update(id=0x39, subid=0, state=9, var33=2)
        f = field_applicability("ages", "enemy", slot)
        self.assertIs(f["var30"], False)
        self.assertIs(f["var31"], True)
        self.assertIs(f["var32"], True)
        self.assertIs(f["oam_flags_backup"], True)
        self.assertNotIn("var34", f)
        slot["fields"]["state"]=13
        self.assertIs(field_applicability("ages", "enemy", slot)["var34"],True)
        slot["fields"]["var33"]=0
        self.assertNotIn("var34", field_applicability("ages", "enemy", slot))

    def test_possession_target_and_parent_follow_source_state(self):
        slot = native_object_slots(bytearray(0x8000))["enemy"][0]
        slot["occupied"] = True
        slot["fields"].update(id=0x61, subid=0, state=10)
        fields = field_applicability("ages", "enemy", slot)
        self.assertIs(fields["var31"], True)
        self.assertIs(fields["var34"], True)
        self.assertNotIn("related_obj1", fields)
        slot["fields"].update(subid=2,state=8)
        fields = field_applicability("ages", "enemy", slot)
        self.assertIs(fields["related_obj1"], True)
        self.assertNotIn("var31", fields)
        self.assertNotIn("var34", fields)

    def test_partial_ratio_never_claims_full_coverage(self):
        result = summarize({"verified_applicable": 7, "applicable_missing": 2,
                            "proven_inapplicable": 3, "unclassified": 4,
                            "identity_blocked_unclassified": 5})
        self.assertAlmostEqual(result["percent_among_classified_applicable"], 700 / 9)
        self.assertEqual(result["native_occupied_field_observations"], 21)
        self.assertEqual(result["classified_applicable"], 9)
        self.assertEqual(summarize({})["percent_among_classified_applicable"], None)

    def test_equal_coordinates_do_not_resolve_missing_identity(self):
        native = native_object_slots(bytearray(0x8000))["enemy"][0]
        native["occupied"] = True
        native["fields"].update(id=0x59, subid=1, state=1)
        clone = copy.deepcopy(native)
        clone["fields"].pop("subid")
        differences, missing, _ = slot_comparison(native, clone)
        counts, missing_fields, blocked = classify("ages", "enemy", native, clone, missing, differences)
        self.assertEqual(blocked, len(FIELDS) - 3)
        self.assertGreater(counts["applicable_identity_blocked"], 0)
        self.assertEqual(missing_fields["x_fixed"], 1)
        self.assertEqual(missing_fields["y_fixed"], 1)
        self.assertEqual(counts["proven_inapplicable"], 35)
        self.assertEqual(counts["verified_applicable"], 2)  # enabled and ID

    def test_invisible_item_producer_not_scored_as_rendering_but_generic_state_unknown(self):
        native = native_object_slots(bytearray(0x8000))["enemy"][0]
        native["occupied"] = True
        native["fields"].update(id=0x59, subid=1, state=1)
        clone = copy.deepcopy(native)
        for field in ("oam_flags", "anim_counter", "health", "stun_counter", "z_fixed"):
            clone["fields"].pop(field)
        diff, missing, _ = slot_comparison(native, clone)
        counts, fields, _ = classify("seasons", "enemy", native, clone, missing, diff)
        self.assertEqual(counts["proven_inapplicable"], 35)
        self.assertNotIn("oam_flags", fields)
        self.assertNotIn("anim_counter", fields)
        applicable = field_applicability("seasons", "enemy", native)
        for field in ("health", "stun_counter", "var2a", "var3f", "speed_z", "collision_type"):
            self.assertNotIn(field, applicable)  # generic update still reads/writes these
        for field in ("var03", "var31", "var32", "var33", "var34", "var35", "var36", "var37",
                      "var38", "var39", "var3a", "speed_tmp", "var12", "var13"):
            self.assertIs(applicable[field], False)
        self.assertIs(applicable["z_fixed"], True)  # child position copy consumes height
        self.assertIs(applicable["oam_flags"], False)
        self.assertIs(applicable["anim_counter"], False)
        self.assertEqual(counts["applicable_missing"], 1)

    def test_script_pointer_alias_not_misclassified_as_unused_relation(self):
        for game, identity, subtype, state in (("ages", 0x66, 1, 1), ("ages", 0x8a, 0, 1), ("seasons", 0x1e, 9, 3)):
            native = native_object_slots(bytearray(0x8000))["interaction"][2]
            native["occupied"] = True
            native["fields"].update(id=identity, subid=subtype, state=state)
            fields = field_applicability(game, "interaction", native)
            self.assertIs(fields["related_obj2"], True)
            if identity == 0x1e:
                self.assertNotIn("var35", fields)
                self.assertNotIn("var36", fields)
                self.assertIs(fields["animation_pointer"], False)
                self.assertNotIn("visible_flags", fields)

    def test_retained_flipper_value_remains_applicable_without_write(self):
        native = native_object_slots(bytearray(0x8000))["special"][0]
        native["occupied"] = True
        native["fields"].update(id=0, state=8, var35=2)
        clone = copy.deepcopy(native)
        clone["fields"].pop("var35")
        differences, missing, _ = slot_comparison(native, clone)
        counts, missing_fields, blocked = classify("ages", "special", native, clone, missing, differences, flipper=True)
        self.assertEqual(missing_fields["var35"], 1)
        self.assertEqual(counts["applicable_missing"], 1)
        self.assertEqual(blocked, 0)
        clone["fields"]["var35"] = 2
        differences, missing, _ = slot_comparison(native, clone)
        verified, missing_fields, _ = classify("ages", "special", native, clone, missing, differences, flipper=True)
        self.assertEqual(verified["verified_applicable"], counts["verified_applicable"] + 1)
        self.assertEqual(missing_fields, {})

    def test_complete_replay_observations_count_even_when_unresolved_groups_empty(self):
        slots = native_object_slots(bytearray(0x8000))
        slot = slots["special"][0]
        slot["occupied"] = True
        slot["fields"].update(id=0, state=1)
        native = [{"update": i, "held": 0, "pressed": 0, "phase": "gameplay", "object_slots": slots} for i in range(2)]
        clone = [{"update": i, "held": 0, "pressed": 0, "state": {"object_slots": slots}} for i in range(2)]
        result = audit(native, clone, game="seasons")
        self.assertEqual(result["groups"], [])
        report = result["applicability"]
        self.assertEqual(report["native_occupied_field_observations"], len(FIELDS) * 2)
        self.assertGreater(report["verified_applicable"], 0)
        self.assertGreater(report["unclassified"], 0)
        self.assertEqual(report["percent_among_classified_applicable"], 100)
        self.assertEqual(len(report["groups"]), 1)

    def test_fixture_without_replay_occurrence_adds_no_observations(self):
        slots = native_object_slots(bytearray(0x8000))
        result = audit([{"update": 0, "held": 0, "pressed": 0, "phase": "gameplay", "object_slots": slots}],
                       [{"update": 0, "held": 0, "pressed": 0, "state": {"object_slots": slots}}],
                       game="ages")
        self.assertEqual(result["applicability"]["native_occupied_field_observations"], 0)
        self.assertIsNone(result["applicability"]["percent_among_classified_applicable"])

    def test_native_subtype_specific_inapplicable_is_not_generalized(self):
        native = native_object_slots(bytearray(0x8000))["enemy"][0]
        native["occupied"] = True
        native["fields"].update(id=0x32, subid=0, state=9)
        clone = copy.deepcopy(native)
        clone["fields"].pop("var30")
        clone["fields"].pop("counter2")
        differences, missing, _ = slot_comparison(native, clone)
        counts, fields, _ = classify("ages", "enemy", native, clone, missing, differences)
        self.assertEqual(counts["proven_inapplicable"], 4)
        self.assertNotIn("var30", fields)
        native["fields"]["subid"] = clone["fields"]["subid"] = 1
        differences, missing, _ = slot_comparison(native, clone)
        counts, fields, _ = classify("ages", "enemy", native, clone, missing, differences)
        self.assertEqual(counts["proven_inapplicable"], 2)
        self.assertEqual(fields["var30"], 1)
        self.assertEqual(fields["counter2"], 1)

    def test_native_held_relation_requires_live_child_and_grab_gate(self):
        slots = native_object_slots(bytearray(0x8000))
        link, parent = slots["special"][0], slots["special"][2]
        child = next(slot for slot in slots["item"] if slot["address"] == 0xd700)
        for slot in (link, parent, child):
            slot["occupied"] = True
        link["fields"].update(id=0, state=1, related_obj2=0xd700)
        parent["fields"].update(id=3, state=3)
        child["fields"].update(id=3, state=2)
        self.assertTrue(held_item_relation_applicable(slots, {"grab": 0xc3}))
        self.assertFalse(held_item_relation_applicable(slots, {"grab": 0}))
        cloned = copy.deepcopy(slots)
        cloned["special"][0]["fields"].pop("related_obj2")
        # Slot snapshots do not change while the global grab gate changes.
        native = [{"update": i, "held": 0, "pressed": 0, "phase": "gameplay",
                   "object_slots": slots, "link_motion": {"grab": grab}}
                  for i, grab in enumerate((0xc3, 0))]
        clone = [{"update": i, "held": 0, "pressed": 0, "state": {"object_slots": cloned}}
                 for i in range(2)]
        result = audit(native, clone, game="ages")
        link_group = next(g for g in result["applicability"]["groups"] if g["pool"] == "special" and g["id"] == 0)
        self.assertEqual(link_group["applicable_unverified_fields"]["related_obj2"], 1)
        child["fields"]["state"] = 3
        self.assertFalse(held_item_relation_applicable(slots, {"grab": 0xc3}))

    def test_native_held_actor_relation_distinguishes_carried_and_released(self):
        slots = native_object_slots(bytearray(0x8000))
        link, companion, parent = slots["special"][:3]
        for slot in (link, companion, parent):
            slot["occupied"] = True
        link["fields"].update(id=0, state=1, related_obj2=0xd100)
        parent["fields"].update(id=0x16, state=3)
        companion["fields"].update(id=0x0c, state=2, substate=1)
        self.assertTrue(held_item_relation_applicable(slots, {"grab": 0xc3}, "ages"))
        companion["fields"]["substate"] = 2
        self.assertFalse(held_item_relation_applicable(slots, {"grab": 0xc3}, "ages"))
        actor = slots["interaction"][2]
        actor["occupied"] = True
        actor["fields"].update(enabled=3, id=0x8c, state=2, substate=2)
        link["fields"]["related_obj2"] = actor["address"]
        self.assertFalse(held_item_relation_applicable(slots, {"grab": 0xc2}, "ages"))
        self.assertTrue(held_item_relation_applicable(slots, {"grab": 0xc2}, "seasons"))
        self.assertFalse(held_item_relation_applicable(slots, {"grab": 0}, "seasons"))

    def test_reaction_byte_applicability_requires_reviewed_handler_and_phase(self):
        slots = native_object_slots(bytearray(0x8000))
        slot = slots["enemy"][0]
        slot["occupied"] = True
        slot["fields"].update(id=0x32, subid=0, state=8, var3e=1)
        clone = copy.deepcopy(slot)
        clone["fields"].pop("var3e")
        differences, missing, _ = slot_comparison(slot, clone)
        _, fields, _ = classify("ages", "enemy", slot, clone, missing, differences)
        self.assertEqual(fields["var3e"], 1)
        slot["fields"]["state"] = clone["fields"]["state"] = 0
        differences, missing, _ = slot_comparison(slot, clone)
        _, fields, _ = classify("ages", "enemy", slot, clone, missing, differences)
        self.assertNotIn("var3e", fields)
        slot["fields"].update(id=0x59, state=1)
        clone["fields"].update(id=0x59, state=1)
        differences, missing, _ = slot_comparison(slot, clone)
        _, fields, _ = classify("ages", "enemy", slot, clone, missing, differences)
        self.assertNotIn("var3e", fields)

    def test_support_dancer_does_not_inherit_the_instructor_combat_or_jump_inventory(self):
        slot = native_object_slots(bytearray(0x8000))["interaction"][0]
        slot["occupied"] = True
        slot["fields"].update(id=0x66, subid=1, state=2, speed_z=0, health=7)
        clone = copy.deepcopy(slot)
        clone["fields"].pop("speed_z")
        clone["fields"].pop("health")
        differences, missing, _ = slot_comparison(slot, clone)
        _, fields, _ = classify("ages", "interaction", slot, clone, missing, differences)
        self.assertNotIn("speed_z", fields)
        self.assertNotIn("health", fields)
        slot["fields"]["subid"] = clone["fields"]["subid"] = 0
        differences, missing, _ = slot_comparison(slot, clone)
        _, fields, _ = classify("ages", "interaction", slot, clone, missing, differences)
        self.assertEqual(fields["speed_z"], 1)

    def test_floating_image_noncombat_payload_is_not_meaningful_coverage(self):
        slots = native_object_slots(bytearray(0x8000))
        slot = slots["interaction"][0]
        slot["occupied"] = True
        slot["fields"].update(id=0xa0, subid=1, state=1, health=7, oam_flags=3)
        clone = copy.deepcopy(slot)
        clone["fields"].pop("health")
        clone["fields"].pop("oam_flags")
        differences, missing, _ = slot_comparison(slot, clone)
        counts, fields, _ = classify("ages", "interaction", slot, clone, missing, differences)
        self.assertNotIn("health", fields)
        self.assertEqual(fields["oam_flags"], 1)
        self.assertGreater(counts["proven_inapplicable"], 0)
        clone["fields"]["health"] = 7
        differences, missing, _ = slot_comparison(slot, clone)
        counts_matched, _, _ = classify("ages", "interaction", slot, clone, missing, differences)
        self.assertEqual(counts["verified_applicable"], counts_matched["verified_applicable"])

    def test_blue_bead_motion_is_written_before_first_read(self):
        for game in ("ages", "seasons"):
            slot = native_object_slots(bytearray(0x8000))["part"][0]
            slot["occupied"] = True
            slot["fields"].update(id=0x53, subid=0, state=0)
            fields=field_applicability(game,"part",slot)
            for field in ("angle","speed"):
                self.assertIs(fields[field],False)
            for field in ("var03","counter1","var30","var31","var32"):
                self.assertIs(fields[field],True)
            slot["fields"]["state"]=1
            fields=field_applicability(game,"part",slot)
            for field in ("angle","speed"):
                self.assertIs(fields[field],True)

    def test_blue_bead_ignores_status_and_disabled_collision_in_both_roms(self):
        for game in ("ages", "seasons"):
            slot = native_object_slots(bytearray(0x8000))["part"][0]
            slot["occupied"] = True
            slot["fields"].update(id=0x53, subid=0, state=1)
            clone = copy.deepcopy(slot)
            for name in ("health", "hit_pending", "speed_z", "collision_radius_y", "related_obj1", "animation_pointer"):
                clone["fields"].pop(name)
            differences, missing, _ = slot_comparison(slot, clone)
            _, fields, _ = classify(game, "part", slot, clone, missing, differences)
            for name in ("health", "hit_pending", "speed_z", "collision_radius_y", "related_obj1"):
                self.assertNotIn(name, fields)
            self.assertEqual(fields["animation_pointer"], 1)

    def test_static_pupil_and_music_note_do_not_consume_saved_animation_cursor(self):
        for native_id, subtype in ((0xa0, 0), (0xa0, 1), (0xe2, 2), (0xe2, 4)):
            with self.subTest(native_id=native_id, subtype=subtype):
                slot = native_object_slots(bytearray(0x8000))["interaction"][0]
                slot["occupied"] = True
                slot["fields"].update(id=native_id, subid=subtype, state=1)
                clone = copy.deepcopy(slot)
                for name in ("animation_pointer", "anim_counter", "oam_tile_base", "sprite_tile_offset"):
                    clone["fields"].pop(name)
                differences, missing, _ = slot_comparison(slot, clone)
                _, fields, _ = classify("ages", "interaction", slot, clone, missing, differences)
                self.assertNotIn("animation_pointer", fields)
                self.assertNotIn("anim_counter", fields)
                dynamic = native_id == 0xe2 or subtype == 0
                self.assertEqual(fields["sprite_tile_offset" if dynamic else "oam_tile_base"], 1)
                self.assertNotIn("oam_tile_base" if dynamic else "sprite_tile_offset", fields)

    def test_mermaid_impulse_uses_native_mode_not_any_retained_byte(self):
        slots = native_object_slots(bytearray(0x8000))
        slot = slots["special"][0]
        slot["occupied"] = True
        slot["fields"].update(id=0, state=1, var36=0x98, var3e=4)
        clone = copy.deepcopy(slot)
        clone["fields"].pop("var3e")
        differences, missing, _ = slot_comparison(slot, clone)
        _, fields, _ = classify("ages", "special", slot, clone, missing, differences)
        self.assertEqual(fields["var3e"], 1)
        _, fields, _ = classify("seasons", "special", slot, clone, missing, differences)
        self.assertNotIn("var3e", fields)
        slot["fields"]["var36"] = clone["fields"]["var36"] = 0
        differences, missing, _ = slot_comparison(slot, clone)
        _, fields, _ = classify("ages", "special", slot, clone, missing, differences)
        self.assertNotIn("var3e", fields)

    def test_smasher_live_ball_relation_requires_reserved_grabbed_slot(self):
        slots = native_object_slots(bytearray(0x8000))
        link, parent = slots["special"][0], slots["special"][2]
        ball = slots["enemy"][4]
        for slot in (link, parent, ball):
            slot["occupied"] = True
        link["fields"].update(id=0, state=1, related_obj2=ball["address"])
        parent["fields"].update(id=0x16, state=3)
        ball["fields"].update(id=0x74, subid=0, state=2, substate=1, enabled=3)
        self.assertTrue(held_item_relation_applicable(slots, {"grab": 0xc3}, "ages"))
        self.assertFalse(held_item_relation_applicable(slots, {"grab": 0xc3}, "seasons"))
        self.assertFalse(held_item_relation_applicable(slots, {"grab": 0}, "ages"))
        ball["fields"]["substate"] = 2
        self.assertFalse(held_item_relation_applicable(slots, {"grab": 0xc3}, "ages"))
        ball["fields"].update(substate=1, enabled=1)
        self.assertFalse(held_item_relation_applicable(slots, {"grab": 0xc3}, "ages"))
        ball["fields"].update(enabled=3, subid=1)
        self.assertFalse(held_item_relation_applicable(slots, {"grab": 0xc3}, "ages"))

    def test_flipper_context_excludes_dry_and_mermaid_only(self):
        slots = native_object_slots(bytearray(0x8000))
        link = slots["special"][0]
        link["occupied"] = True
        link["fields"].update(id=0, state=1, var35=2, var30=0x10)
        self.assertFalse(flipper_applicability("ages", link, {"swimming": 0}))
        self.assertTrue(flipper_applicability("ages", link, {"swimming": 2}))
        self.assertIsNone(flipper_applicability("ages", link, {"swimming": 0x41}))
        link["raw"] = link["raw"][:0x2f * 2] + "40" + link["raw"][0x30 * 2:]
        self.assertFalse(flipper_applicability("ages", link, {"swimming": 2}))
        self.assertTrue(flipper_applicability("seasons", link, {"swimming": 2}))
        link["fields"]["var30"] = 0x0a
        self.assertIsNone(flipper_applicability("seasons", link, {"swimming": 3}))

    def test_portal_collision_values_are_owned_only_after_initialization(self):
        for identity in (0xE1, 0xDE):
            native = native_object_slots(bytearray(0x8000))["interaction"][2]
            native["occupied"] = True
            native["fields"].update(id=identity, subid=0, state=0)
            clone = copy.deepcopy(native)
            for field in ("collision_radius_x", "collision_radius_y", "var03"):
                clone["fields"].pop(field)
            for state in (0, 1, 2):
                native["fields"]["state"] = clone["fields"]["state"] = state
                differences, missing, _ = slot_comparison(native, clone)
                counts, fields, _ = classify("ages", "interaction", native, clone, missing, differences)
                expected = 0 if state == 0 else 1
                self.assertEqual(fields["collision_radius_x"], expected)
                self.assertEqual(fields["collision_radius_y"], expected)
                self.assertEqual(fields["var03"], expected if identity == 0xDE else 0)
                if state == 0:
                    self.assertEqual(counts["proven_inapplicable"], 4 if identity == 0xDE else 3)
                else:
                    self.assertGreaterEqual(counts["proven_inapplicable"], 33)

    def test_portal_meaningful_fields_are_not_generic_combat_or_motion(self):
        for game in ("ages", "seasons"):
            for identity in (0xE1, 0xDE):
                for state in (0, 1, 2, 3):
                    slot = native_object_slots(bytearray(0x8000))["interaction"][2]
                    slot["occupied"] = True
                    slot["fields"].update(id=identity, subid=0, state=state)
                    fields = field_applicability(game, "interaction", slot)
                    initialized = game == "ages" and state in ((1, 2, 3) if identity == 0xE1 else (1, 2))
                    collision_active = initialized and (identity == 0xDE or state == 3)
                    for name in ("health", "counter1", "direction", "speed", "related_obj2", "var3e"):
                        if initialized:
                            self.assertIs(fields[name], False)
                        else:
                            self.assertNotIn(name, fields)
                    if collision_active:
                        for name in ("z_fixed", "collision_radius_x", "oam_flags"):
                            self.assertIs(fields[name], True)
                        self.assertIs(fields["sprite_tile_offset" if identity == 0xE1 else "oam_tile_base"], True)
                        if identity == 0xE1:
                            self.assertIs(fields["oam_tile_base"], False)
                    if initialized:
                        self.assertIs(fields["var03"], identity == 0xDE)

    def test_stationary_reserved_dust_uses_cloud_lanes_not_enemy_damage(self):
        for game in ("ages", "seasons"):
            native = native_object_slots(bytearray(0x8000))["item"][-1]
            native["occupied"] = True
            native["fields"].update(id=0x1a, subid=0, state=0, substate=2)
            clone = copy.deepcopy(native)
            for field in ("health", "speed_z", "oam_flags_backup", "var30", "oam_flags"):
                clone["fields"].pop(field)
            differences, missing, _ = slot_comparison(native, clone)
            counts, fields, _ = classify(game, "item", native, clone, missing, differences)
            self.assertNotIn("health", fields)
            self.assertNotIn("speed_z", fields)
            self.assertNotIn("oam_flags_backup", fields)
            self.assertEqual(fields["var30"], 1)
            self.assertEqual(fields["oam_flags"], 1)
            self.assertGreater(counts["proven_inapplicable"], 0)
            native["fields"]["id"] = clone["fields"]["id"] = 0x20
            differences, missing, _ = slot_comparison(native, clone)
            counts, fields, _ = classify(game, "item", native, clone, missing, differences)
            self.assertEqual(counts["proven_inapplicable"], int(game == "seasons"))

    def test_reserved_dust_only_consumes_active_cloud_lanes_and_visible_position(self):
        for game in ("ages", "seasons"):
            slot = native_object_slots(bytearray(0x8000))["item"][-1]
            slot["occupied"] = True
            slot["fields"].update(id=0x1a, state=0, substate=2, var30=0x81, var34=0, visible_flags=0x80)
            fields = field_applicability(game, "item", slot)
            for name in ("var30", "var31", "var32", "var33", "var34", "x_fixed", "y_fixed", "z_fixed", "anim_parameter"):
                self.assertIs(fields[name], True)
            for name in ("var35", "var36", "var37", "anim_counter", "animation_pointer", "var3a", "var3e", "var3f", "var38"):
                self.assertIs(fields[name], False)
            slot["fields"].update(var30=0, var34=0x80, visible_flags=0)
            fields = field_applicability(game, "item", slot)
            for name in ("var31", "var32", "var33", "x_fixed", "y_fixed", "anim_parameter"):
                self.assertIs(fields[name], False)
            for name in ("var30", "var34", "var35", "var36", "var37", "z_fixed"):
                self.assertIs(fields[name], True)
            slot["fields"]["substate"] = 1
            fields = field_applicability(game, "item", slot)
            self.assertIs(fields["animation_pointer"], True)
            self.assertIs(fields["anim_counter"], True)

    def test_palace_rescue_script_motion_is_scoped_to_live_ages_actor(self):
        for game in ("ages", "seasons"):
            for subid in (0, 1, 2, 3, 4):
                for state in (0, 1, 2):
                    native = native_object_slots(bytearray(0x8000))["interaction"][2]
                    native["occupied"] = True
                    native["fields"].update(id=0x6e, subid=subid, state=state)
                    clone = copy.deepcopy(native)
                    for field in ("counter2", "angle", "speed"):
                        clone["fields"].pop(field)
                    differences, missing, _ = slot_comparison(native, clone)
                    _, fields, _ = classify(game, "interaction", native, clone, missing, differences)
                    expected = int(game == "ages" and state == 1 and subid in (0, 1, 3, 4))
                    for field in ("counter2", "angle", "speed"):
                        self.assertEqual(fields[field], expected)

    def test_minecart_shutter_radii_apply_after_opening_or_closing_admission(self):
        for game in ("ages", "seasons"):
            for subid in (0, 0x0c, 0x0d, 0x0e, 0x0f):
                for state in (0, 2, 3):
                    native = native_object_slots(bytearray(0x8000))["interaction"][2]
                    native["occupied"] = True
                    native["fields"].update(id=0x1e, subid=subid, state=state)
                    clone = copy.deepcopy(native)
                    for field in ("collision_radius_y", "collision_radius_x"):
                        clone["fields"].pop(field)
                    differences, missing, _ = slot_comparison(native, clone)
                    _, fields, _ = classify(game, "interaction", native, clone, missing, differences)
                    expected = int(subid != 0 and state != 0)
                    self.assertEqual(fields["collision_radius_y"], expected)
                    self.assertEqual(fields["collision_radius_x"], expected)

    def test_terminal_sparkle_does_not_consume_countdown_or_collision_fields(self):
        for game in ("ages", "seasons"):
            for subid in (1, 2, 3, 4, 6):
                native = native_object_slots(bytearray(0x8000))["interaction"][2]
                native["occupied"] = True
                native["fields"].update(id=0x84, subid=subid, state=1)
                clone = copy.deepcopy(native)
                for field in ("counter1", "collision_radius_y", "related_obj1", "speed", "var12", "oam_flags"):
                    clone["fields"].pop(field)
                differences, missing, _ = slot_comparison(native, clone)
                counts, fields, _ = classify(game, "interaction", native, clone, missing, differences)
                if subid in (1, 2, 3):
                    self.assertGreaterEqual(counts["proven_inapplicable"], 19)
                    self.assertEqual(fields["oam_flags"], 1)
                    self.assertEqual(fields["speed"], int(subid != 1))
                    self.assertEqual(fields["var12"], int(subid != 1))
                else:
                    self.assertEqual(counts["proven_inapplicable"], 1)

    def test_item_producer_collision_payload_not_used_but_child_height_is(self):
        for game in ("ages", "seasons"):
            native = native_object_slots(bytearray(0x8000))["enemy"][0]
            native["occupied"] = True
            native["fields"].update(id=0x59, subid=1, state=1)
            clone = copy.deepcopy(native)
            for field in ("collision_radius_y", "collision_radius_x", "collision_mode", "damage", "var3e", "var3d", "z_fixed"):
                clone["fields"].pop(field)
            differences, missing, _ = slot_comparison(native, clone)
            counts, fields, _ = classify(game, "enemy", native, clone, missing, differences)
            for field in ("collision_radius_y", "collision_radius_x", "collision_mode", "damage", "var3e", "var3d"):
                self.assertEqual(fields[field], 0)
            self.assertEqual(fields["z_fixed"], 1)
            self.assertGreaterEqual(counts["proven_inapplicable"], 6)
