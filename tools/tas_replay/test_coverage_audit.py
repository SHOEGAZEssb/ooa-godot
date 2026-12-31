import copy
import unittest

from coverage_audit import audit
from native import native_object_slots
from native_slot_state import FIELDS


class CoverageAuditTests(unittest.TestCase):
    def test_patrol_wait_context_does_not_change_coverage(self):
        native = native_object_slots(bytearray(0x8000))
        slot = native['interaction'][0]
        slot['occupied'] = True
        slot['fields'].update(id=0x58, subid=3, counter1=4)
        raw = bytearray.fromhex(slot['raw'])
        raw[0x18], raw[0x19], raw[0x3c] = 0x34, 0x56, 0x40
        slot['raw'] = raw.hex()
        clone = copy.deepcopy(native)
        actor = clone['interaction'][0]
        actor['owner'] = 'BlackTowerPatrollingWorkerRoomEntity'
        actor['fields']['counter1'] = 0
        actor['patrol_trace'] = {'command': 9, 'active_counter': 0, 'patrol_counter': 64, 'native_counter1': 0}
        result = audit([{'update': 0, 'held': 0, 'pressed': 0, 'phase': 'gameplay',
                         'object_slots': native}],
                       [{'update': 0, 'held': 0, 'pressed': 0, 'state': {'object_slots': clone}}])
        group = next(row for row in result['groups'] if row['clone_owner'] == actor['owner'])
        self.assertEqual(group['differing_fields'], {'counter1': 1})
        context = group['first_difference_by_field']['counter1']['patrol_context']
        self.assertEqual(context['native_script_ptr'], 0x5634)
        self.assertEqual(context['native_patrol_counter'], 0x40)
        self.assertEqual(context['clone_script'], actor['patrol_trace'])
        self.assertNotIn('raw', context)

    def test_exact_identity_gate_repeated_observations_and_unavailable_phase(self):
        native = native_object_slots(bytearray(0x8000))
        slot = native['enemy'][0]
        slot['occupied'] = True
        slot['fields']['id'] = 7
        slot['fields']['subid'] = 1
        clone = copy.deepcopy(native)
        clone_slot = clone['enemy'][0]
        clone_slot['owner'] = 'TestEnemy'
        clone_slot['fields'] = {'id': 7, 'x_fixed': 0}
        def entry(index, slots, phase):
            return {'update': index, 'held': 0, 'pressed': 0, 'phase': phase, 'object_slots': slots}
        def port(index, slots):
            return {'update': index, 'held': 0, 'pressed': 0, 'state': {'object_slots': slots}}
        result = audit([entry(0, native, 'intro'), entry(1, native, 'gameplay'), entry(2, native, 'gameplay')],
                       [port(0, None), port(1, clone), port(2, clone)])
        self.assertEqual(result['updates'], 3)
        group = next(row for row in result['groups'] if row['clone_owner'] == 'TestEnemy')
        self.assertEqual(group['unknown_slots'], 2)
        self.assertEqual(group['unknown_fields'], dict.fromkeys(set(FIELDS) - {'id'}, 2))
        self.assertEqual(group['differing_slots'], 0)
        self.assertEqual(group['first_update'], 1)
        self.assertEqual(group['last_update'], 2)
        intro = [row for row in result['groups'] if row['phase'] == 'intro']
        self.assertEqual(sum(row['unknown_fields']['occupied'] for row in intro), 64)

    def test_first_difference_by_field_is_not_first_group_observation(self):
        native = native_object_slots(bytearray(0x8000))
        slot = native['special'][0]
        slot['occupied'] = True
        clone = copy.deepcopy(native)
        clone['special'][0]['owner'] = 'Player'
        clone['special'][0]['fields']['health'] = slot['fields']['health']
        changed = copy.deepcopy(clone)
        changed['special'][0]['fields']['health'] = 1
        rows = [{'update': i, 'held': 0, 'pressed': 0, 'phase': 'gameplay',
                 'gameplay': {'group': 0, 'room': 57}, 'object_slots': native}
                for i in range(3)]
        clones = [{'update': i, 'held': 0, 'pressed': 0, 'state': {'object_slots': slots, 'link_protection_writer': 'TestProtection'}}
                  for i, slots in enumerate((clone, changed, changed))]
        result = audit(rows, clones)
        group = next(row for row in result['groups'] if row['clone_owner'] == 'Player')
        self.assertEqual(group['differing_fields']['health'], 2)
        self.assertEqual(group['first_difference_by_field']['health'],
                         {'update': 1, 'address': 'D000', 'room': {'group': 0, 'room': 57},
                          'native': 0, 'clone': 1})
        room = result['link_difference_rooms'][0]
        self.assertEqual(room['clone_protection_writer'], 'TestProtection')
        self.assertEqual((room['field'], room['group'], room['room'], room['count'],
                          room['first_update'], room['last_update']), ('health', 0, 57, 2, 1, 2))

    def test_first_link_contact_has_bounded_nearby_identities(self):
        native = native_object_slots(bytearray(0x8000))
        link = native['special'][0]
        link['occupied'] = True
        link['fields']['hit_pending'] = True
        near, far = native['enemy'][:2]
        for slot, x in ((near, 8 * 256), (far, 80 * 256)):
            slot['occupied'] = True
            slot['fields']['x_fixed'] = x
            slot['fields']['id'] = 7
        clone = copy.deepcopy(native)
        clone['special'][0]['owner'] = 'Player'
        clone['special'][0]['fields']['hit_pending'] = False
        clone['enemy'][0]['owner'] = 'NearbyEnemy'
        result = audit([{'update': 0, 'held': 0, 'pressed': 0, 'phase': 'gameplay',
                         'object_slots': native}],
                       [{'update': 0, 'held': 0, 'pressed': 0, 'state': {'object_slots': clone}}])
        group = next(row for row in result['groups'] if row['clone_owner'] == 'Player')
        context = group['first_difference_by_field']['hit_pending']['nearby_contacts']
        self.assertEqual(len(context), 1)
        self.assertEqual(context[0]['clone_owner'], 'NearbyEnemy')
        self.assertEqual(context[0]['id'], 7)

    def test_link_gaps_are_counted_by_original_handler_and_applicability(self):
        n = native_object_slots(bytearray(0x8000))
        n['special'][0]['occupied'] = True
        n['special'][0]['fields'].update(id=0, state=1, substate=0, var30=0x10)
        n2 = copy.deepcopy(n)
        n2['special'][0]['fields']['state'] = 8
        c = copy.deepcopy(n)
        c2 = copy.deepcopy(n2)
        for slots in (c, c2):
            slots['special'][0]['fields'].pop('angle')
            slots['special'][0]['fields'].pop('damage')
        result = audit([{'update': i, 'held': 0, 'pressed': 0, 'phase': 'gameplay', 'object_slots': slots,
                         'gameplay': {'group': 0, 'room': 0x39 if i < 2 else 0x38},
                         'link_motion': ({'palette': 1, 'disabled': 0x81} if i == 0 else
                                         {'scroll': 0x04} if i == 1 else None)}
                        for i, slots in enumerate((n, n, n2))],
                       [{'update': i, 'held': 0, 'pressed': 0, 'state': {'object_slots': slots,
                         'link_motion': {'owner_context': {'control': 'ForcedState08', 'planar_angle': 0, 'planar_speed': 0, 'stationary_arrival': i == 1}}}}
                        for i, slots in enumerate((c, c, c2))], game='ages')
        rows = result['link_uncovered_states']
        self.assertEqual([(r['state'], r['updates_with_gaps']) for r in rows], [(1, 2), (8, 1)])
        self.assertEqual(rows[0]['unknown_fields']['damage'], 2)
        self.assertNotIn('damage', rows[0]['applicable_unverified_fields'])
        self.assertEqual(rows[0]['applicable_unverified_fields']['angle'], 2)
        gates = rows[0]['applicable_unverified_by_observed_gate']
        self.assertEqual(gates['palette']['fields']['angle'], 1)
        self.assertEqual(gates['link_disabled']['fields']['angle'], 1)
        self.assertEqual(gates['scroll']['first_update'], 1)
        self.assertEqual(gates['scroll']['fields']['angle'], 1)
        self.assertEqual(rows[1]['applicable_unverified_by_observed_gate']['unavailable']['fields']['angle'], 1)
        self.assertNotIn('damage', gates['palette']['fields'])
        rooms = result['link_applicable_gap_rooms']
        self.assertEqual([(r['room'], r['state'], r['fields']['angle']) for r in rooms],
                         [(0x39, 1, 2), (0x38, 8, 1)])
        self.assertEqual(rooms[0]['first_update_by_field'], {'angle': 0})
        first=rooms[0]['first_context_by_field']['angle']
        self.assertEqual(first['native']['state'],1)
        self.assertIsNone(first['clone']['angle'])
        self.assertIsNone(first['previous_native'])
        self.assertEqual(first['native_gates'],{'palette':1,'disabled':0x81})
        next_room=rooms[1]['first_context_by_field']['angle']
        self.assertEqual(next_room['previous_native']['state'],1)
        self.assertEqual(next_room['previous_native_gates'],{'scroll':0x04})
        self.assertEqual(next_room['previous_clone_gates']['owner_context']['control'],'ForcedState08')
        self.assertTrue(next_room['previous_clone_gates']['owner_context']['stationary_arrival'])
        self.assertFalse(next_room['clone_gates']['owner_context']['stationary_arrival'])
        self.assertEqual(rooms[0]['last_update'], 1)
        self.assertNotIn('damage', rooms[0]['fields'])

    def test_first_applicable_gap_records_actual_preceding_slot_not_group_first(self):
        before = native_object_slots(bytearray(0x8000))
        slot = before['part'][0]
        slot['occupied'] = True
        slot['fields'].update(id=2, subid=0x1d, state=1)
        after = copy.deepcopy(before)
        after['part'][0]['fields'].update(id=1, subid=7, state=0)
        first = copy.deepcopy(before)
        first['part'][0]['owner'] = 'DeathPuffRoomEntity'
        second = copy.deepcopy(after)
        second['part'][0]['owner'] = 'ItemDropRoomEntity'
        second['part'][0]['fields'].pop('enabled')
        third = copy.deepcopy(second)
        result = audit(
            [{'update': i, 'held': 0, 'pressed': 0, 'phase': 'gameplay',
              'object_slots': slots, 'gameplay': {'group': 5, 'room': 0x43 + i}}
             for i, slots in enumerate((before, after, after))],
            [{'update': i, 'held': 0, 'pressed': 0, 'state': {'object_slots': slots}}
             for i, slots in enumerate((first, second, third))],
            game='ages')
        group = next(row for row in result['groups'] if row['clone_owner'] == 'ItemDropRoomEntity')
        first_gap = group['first_applicable_unverified_by_field']['enabled']
        self.assertEqual(first_gap['update'], 1)
        self.assertEqual(first_gap['address'], 'D0C0')
        self.assertEqual(first_gap['room'], 0x44)
        self.assertEqual(first_gap['previous_native_identity'], {'id': 2, 'subid': 0x1d, 'state': 1})
        self.assertEqual(first_gap['previous_clone_owner'], 'DeathPuffRoomEntity')
        self.assertEqual(group['unknown_fields']['enabled'], 2)

    def test_missing_and_misaligned_updates_fail(self):
        native = {'update': 0, 'held': 0, 'pressed': 0, 'phase': 'gameplay',
                  'object_slots': native_object_slots(bytearray(0x8000))}
        with self.assertRaisesRegex(ValueError, 'incomplete or unaligned'):
            audit([native], [])
        with self.assertRaisesRegex(ValueError, 'input differs'):
            audit([native], [{'update': 0, 'held': 1, 'pressed': 0, 'state': {}}])
