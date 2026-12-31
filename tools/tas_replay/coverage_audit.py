#!/usr/bin/env python3
"""Rank unresolved native slot observations by phase, object identity and field.

This is diagnostic only: it uses the strict comparator's exact identity gate,
never marks unknown values as matching, and publishes counts rather than raw
ROM data. The ordinary regression gate remains independent.
"""
import argparse
from collections import Counter, deque
from itertools import zip_longest
import json
from pathlib import Path

from slot_state import POOLS, inventory, slot_comparison
from applicability_audit import ApplicabilityAudit, classify, GAMES, held_item_relation_applicable, flipper_applicability, walk_variant_applicability
from timeline import read_updates


def nearby_link_contacts(native, clone):
    """Bounded first-difference evidence, not a per-update state capture."""
    link = native['special'][0]['fields']
    def wrapped_distance(a, b):
        return abs(((a - b + 0x8000) & 0xffff) - 0x8000)
    result = []
    for pool, addresses in POOLS.items():
        for i, address in enumerate(addresses):
            if address == 0xd000 or not native[pool][i]['occupied']:
                continue
            fields = native[pool][i]['fields']
            if max(wrapped_distance(fields[key], link[key]) for key in ('x_fixed', 'y_fixed')) > 24 * 256:
                continue
            port = clone[pool][i] if clone is not None else None
            result.append({'address': f'{address:04X}', 'pool': pool,
                           'id': fields['id'], 'subid': fields['subid'],
                           'state': fields['state'], 'hit_pending': fields['hit_pending'],
                           'clone_owner': port.get('owner') if port else None})
    return result


def observed_link_motion_gates(motion):
    """Overlapping observed native gates, not a reconstruction of dispatch."""
    if not motion:
        return ("unavailable",)
    gates = tuple(name for name, key, mask in (
        ("palette", "palette", 0xff), ("scroll", "scroll", 0x0e),
        ("death", "death", 0xff), ("forced_state", "forced_state", 0xff),
        ("text", "text", 0xff), ("link_disabled", "disabled", 0x81),
        ("ride_owner", "object_index", 1), ("instrument", "instrument", 0xff),
        ("immobilized", "immobilized", 0xff), ("airborne", "in_air", 0xff),
        ("swimming", "swimming", 0xff), ("grabbing", "grab", 7),
    ) if type(motion.get(key)) is int and motion[key] & mask)
    return gates or ("none_observed",)


def audit(native_rows, clone_rows, *, game=None):
    applicability = ApplicabilityAudit(game)
    groups = {}
    link_difference_rooms = {}
    link_uncovered_states = {}
    link_applicable_gap_rooms = {}
    sword_contact_differences = {}
    animation_difference_rooms = {}
    bomb_difference_rooms = {}
    prior_native = prior_clone = None
    prior_native_motion = prior_clone_motion = None
    # Delta decoding preserves immutable slot objects. Repeated observations
    # use the same classification, but each update still contributes a count.
    previous = {pool: [None] * len(addresses) for pool, addresses in POOLS.items()}
    updates = 0
    register_history = deque(maxlen=12)
    last_registers = None
    for index, (native, clone) in enumerate(zip_longest(native_rows, clone_rows)):
        if native is None or clone is None or native['update'] != index or clone['update'] != index:
            raise ValueError(f'incomplete or unaligned trace at update {index}')
        if any(native[key] != clone[key] for key in ('held', 'pressed')):
            raise ValueError(f'input differs at update {index}')
        phase = native['phase']
        a = inventory(native, 'native', index, prior_native)
        b = inventory(clone['state'], 'clone', index, prior_clone)
        native_link, clone_link = a['special'][0], b['special'][0] if b else None
        held_relation = held_item_relation_applicable(a, native.get("link_motion"), game)
        flipper = flipper_applicability(game, native_link, native.get("link_motion"))
        walk_variant = walk_variant_applicability(game, a, native.get("link_motion"))
        def registers(slot):
            if slot is None:
                return None
            raw = slot.get('raw', '')
            return tuple(slot['fields'].get(k) for k in ('id', 'state', 'substate')) + (
                raw[2:12] if isinstance(raw, str) else None,)
        current_registers = (registers(native_link), registers(clone_link))
        if current_registers != last_registers:
            location = native.get('gameplay') or {}
            register_history.append({'update': index, 'group': location.get('group'), 'room': location.get('room'),
                                     'native': current_registers[0], 'clone': current_registers[1]})
            last_registers = current_registers
        for pool, addresses in POOLS.items():
            left_pool, right_pool = a[pool], b[pool] if b is not None else None
            for i, address in enumerate(addresses):
                left = left_pool[i]
                right = right_pool[i] if right_pool is not None else None
                if right is not None and left['occupied'] is False and right['occupied'] is False:
                    continue
                entry = previous[pool][i]
                relation = address == 0xd000 and held_relation
                stroke = flipper if address == 0xd000 else None
                variant = walk_variant if address == 0xd000 else None
                if (entry is not None and entry[0] is left and entry[1] is right and
                        entry[2] == phase and entry[3] == relation and entry[4] == stroke and entry[5] == variant):
                    group, missing, differences, classified = entry[6:]
                else:
                    delta, missing, _ = slot_comparison(left, right)
                    differences = delta
                    # No identity is asserted for an empty native slot.
                    identity = (left['fields']['id'], left['fields']['subid']) if left['occupied'] else (None, None)
                    owner = right.get('owner') if right is not None and right['occupied'] else None
                    group = (phase, pool, *identity, owner)
                    missing = tuple(missing)
                    classified = classify(game, pool, left, right, missing, differences, held_relation=relation, flipper=stroke, walk_variant=variant)
                    previous[pool][i] = (left, right, phase, relation, stroke, variant, group, missing, differences, classified)
                applicability.add(group[:4], classified)
                # Link is one physical slot but many distinct game handlers.
                # Aggregate counts by original state, not by presentation or
                # by raw frame dumps; retain only the first location for triage.
                if address == 0xd000 and left['occupied'] and (missing or differences):
                    nf = left['fields']
                    state_key = (phase, nf['id'], nf['subid'], nf['state'], nf['substate'], nf['var30'])
                    state_row = link_uncovered_states.get(state_key)
                    if state_row is None:
                        location = native.get('gameplay') or {}
                        state_row = {'first_update': index, 'first_group': location.get('group'),
                                     'first_room': location.get('room'), 'updates_with_gaps': 0,
                                     'unknown_fields': Counter(), 'applicable_unverified_fields': Counter(),
                                     'applicable_unverified_by_observed_gate': {}}
                        link_uncovered_states[state_key] = state_row
                    state_row['updates_with_gaps'] += 1
                    state_row['unknown_fields'].update(missing)
                    if classified is not None:
                        state_row['applicable_unverified_fields'].update(classified[1])
                        if classified[1]:
                            # Rank real remaining gaps by native handler and room.
                            # The state-level first location can be an unrelated
                            # unclassified field, so keep this applicable-only view.
                            location = native.get('gameplay') or {}
                            room_key = (*state_key[:5], location.get('group'), location.get('room'))
                            room_row = link_applicable_gap_rooms.get(room_key)
                            if room_row is None:
                                room_row = {'first_update': index, 'last_update': index,
                                            'updates_with_applicable_gaps': 0, 'fields': Counter(),
                                            'first_update_by_field': {}, 'first_context_by_field': {}}
                                link_applicable_gap_rooms[room_key] = room_row
                            room_row['last_update'] = index
                            room_row['updates_with_applicable_gaps'] += 1
                            room_row['fields'].update(classified[1])
                            for field in classified[1]:
                                if field in room_row['first_update_by_field']:
                                    continue
                                room_row['first_update_by_field'][field] = index
                                # Bounded source/clone context for this exact
                                # room/handler/field, not a raw trace or a
                                # reason to exclude a strict comparison.
                                def context_slot(slot):
                                    return None if slot is None else {
                                        key: slot['fields'].get(key) for key in ('id', 'state', 'substate', field)}
                                room_row['first_context_by_field'][field] = {
                                    'native': context_slot(native_link), 'clone': context_slot(clone_link),
                                    'previous_native': context_slot(prior_native['special'][0]) if prior_native else None,
                                    'previous_clone': context_slot(prior_clone['special'][0]) if prior_clone else None,
                                    'native_gates': native.get('link_motion'),
                                    'clone_gates': clone['state'].get('link_motion'),
                                    'previous_native_gates': prior_native_motion,
                                    'previous_clone_gates': prior_clone_motion,
                                    'clone_palette_timing': clone['state'].get('palette_timing')}
                        if classified[1] and nf['id'] == 0 and nf['state'] in (1, 8):
                            # These are overlapping flag observations, never
                            # proof that a return occurred or an unused field.
                            for gate in observed_link_motion_gates(native.get('link_motion')):
                                gate_row = state_row['applicable_unverified_by_observed_gate'].get(gate)
                                if gate_row is None:
                                    location = native.get('gameplay') or {}
                                    gate_row = {'first_update': index, 'first_group': location.get('group'),
                                                'first_room': location.get('room'), 'fields': Counter()}
                                    state_row['applicable_unverified_by_observed_gate'][gate] = gate_row
                                gate_row['fields'].update(classified[1])
                if not missing and not differences:
                    continue
                row = groups.get(group)
                if row is None:
                    row = {'first_update': index, 'last_update': index, 'first_address': f'{address:04X}',
                           'unknown_slots': 0, 'differing_slots': 0, 'unknown_fields': Counter(),
                           'differing_fields': Counter(), 'first_difference_by_field': {},
                           'first_applicable_unverified_by_field': {}}
                    groups[group] = row
                row['last_update'] = index
                if missing:
                    row['unknown_slots'] += 1
                    row['unknown_fields'].update(missing)
                if classified is not None and classified[1]:
                    # Keep one bounded diagnostic per genuinely applicable
                    # unverified field. Group-first may be a different field
                    # or producer; the preceding physical identity helps
                    # distinguish allocation from in-place replacement.
                    first_gaps = row['first_applicable_unverified_by_field']
                    for field in classified[1]:
                        if field in first_gaps:
                            continue
                        location = native.get('gameplay') or {}
                        fields = left['fields']
                        previous_slot = prior_native[pool][i] if prior_native else None
                        previous_clone_slot = prior_clone[pool][i] if prior_clone else None
                        entry = {'update': index, 'address': f'{address:04X}',
                                 'group': location.get('group'), 'room': location.get('room'),
                                 'state': fields.get('state'), 'substate': fields.get('substate')}
                        if previous_slot is not None and previous_slot['occupied']:
                            entry['previous_native_identity'] = {
                                key: previous_slot['fields'].get(key) for key in ('id', 'subid', 'state')}
                        if previous_clone_slot is not None and previous_clone_slot['occupied']:
                            entry['previous_clone_owner'] = previous_clone_slot.get('owner')
                        first_gaps[field] = entry
                if differences:
                    row['differing_slots'] += 1
                    row['differing_fields'].update(differences.keys())
                    for field, values in differences.items():
                        if field not in row['first_difference_by_field']:
                            row['first_difference_by_field'][field] = {
                                'update': index, 'address': f'{address:04X}',
                                'room': {key: (native.get('gameplay') or {}).get(key) for key in ('group', 'room')},
                                **values}
                            if group[4] == 'BlackTowerPatrollingWorkerRoomEntity' and field == 'counter1':
                                # Only relevant interpreter aliases and gate values, not a raw-slot dump.
                                raw = bytes.fromhex(left['raw'])
                                row['first_difference_by_field'][field]['patrol_context'] = {
                                    'native_script_ptr': raw[0x18] | raw[0x19] << 8,
                                    'native_patrol_counter': raw[0x3c],
                                    'clone_script': right.get('patrol_trace'),
                                    'native_motion_gate': {key: (native.get('link_motion') or {}).get(key) for key in ('disabled', 'scroll', 'palette')},
                                    'clone_motion_gate': {key: (clone['state'].get('link_motion') or {}).get(key) for key in ('disabled', 'scroll', 'palette')},
                                    'clone_palette_timing': clone['state'].get('palette_timing'),
                                }
                            if group[4] == 'MovingSideScrollPlatformRoomEntity' and field in ('x_fixed', 'y_fixed'):
                                # Bounded first-divergence state and previous visit,
                                # to distinguish a motion write from scroll admission.
                                def platform_fields(slot):
                                    return None if slot is None else {key: slot['fields'].get(key) for key in
                                        ('enabled', 'state', 'angle', 'speed', 'x_fixed', 'y_fixed', 'counter1', 'var32', 'var33', 'var34')}
                                row['first_difference_by_field'][field]['platform_context'] = {
                                    'native': platform_fields(left), 'clone': platform_fields(right),
                                    'prior_native': platform_fields(prior_native[pool][i]) if prior_native else None,
                                    'prior_clone': platform_fields(prior_clone[pool][i]) if prior_clone else None,
                                    'native_motion_gate': native.get('link_motion'),
                                    'clone_motion_gate': clone['state'].get('link_motion'),
                                    'prior_native_motion_gate': prior_native_motion,
                                    'prior_clone_motion_gate': prior_clone_motion,
                                }
                            if address == 0xd000 and field in ('hit_pending', 'knockback_angle', 'invincibility_counter', 'collision_mode'):
                                row['first_difference_by_field'][field]['nearby_contacts'] = nearby_link_contacts(a, b)
                        if (field in ('anim_counter', 'anim_parameter', 'speed_z', 'collision_radius_y', 'collision_radius_x', 'collision_type', 'collision_mode', 'damage', 'related_obj1', 'related_obj2') and address != 0xd000
                                or group[4] in ('DeathPuffRoomEntity', 'OctogonRoomEntity')):
                            location = native.get('gameplay') or {}
                            key = (pool, address, group[2], group[3], group[4], field,
                                   location.get('group'), location.get('room'))
                            entry = animation_difference_rooms.setdefault(key, {
                                'pool': pool, 'address': f'{address:04X}', 'id': group[2],
                                'subid': group[3], 'clone_owner': group[4], 'field': field,
                                'group': key[6], 'room': key[7], 'first_update': index,
                                'last_update': -2, 'count': 0, 'runs': 0, 'contexts': [],
                                'value_counts': Counter()})
                            if index != entry['last_update'] + 1:
                                entry['runs'] += 1
                                if len(entry['contexts']) < 6:
                                    fields = ('state', 'substate', 'angle', 'invincibility_counter',
                                              'anim_counter', 'anim_parameter', 'x_fixed', 'y_fixed', 'z_fixed',
                                              'enabled', 'visible', 'visible_flags', 'speed_z', 'collision_radius_y', 'collision_radius_x', 'collision_type', 'collision_mode', 'damage', 'related_obj1', 'related_obj2', 'health', 'hit_pending', 'knockback_angle', 'knockback_counter')
                                    def select(slot):
                                        if not slot: return None
                                        result = {name: slot['fields'].get(name) for name in fields}
                                        raw = slot.get('raw')
                                        if isinstance(raw, str) and len(raw) >= 0x5e:
                                            result['contact_byte'] = int(raw[0x54:0x56], 16)
                                            result['related_obj1'] = int.from_bytes(bytes.fromhex(raw[0x2c:0x30]), 'little')
                                        return result
                                    entry['contexts'].append({
                                        'update': index, 'held': native['held'], 'pressed': native['pressed'],
                                        'native': select(left), 'clone': select(right),
                                        'prior_native': select(prior_native[pool][i]) if prior_native else None,
                                        'prior_clone': select(prior_clone[pool][i]) if prior_clone else None,
                                        'link': {k: location.get(k) for k in ('x_fixed', 'y_fixed', 'dialogue_open')}})
                                    if group[4] == 'OctogonRoomEntity':
                                        def contacts(original, port, target):
                                            if original is None or target is None: return []
                                            point = target['fields']
                                            if point.get('x_fixed') is None or point.get('y_fixed') is None: return []
                                            rows = []
                                            for target_pool in ('special', 'item', 'enemy'):
                                                for j, candidate in enumerate(original[target_pool]):
                                                    if not candidate['occupied'] or candidate['address'] == target['address']: continue
                                                    f = candidate['fields']
                                                    if f.get('x_fixed') is None or f.get('y_fixed') is None: continue
                                                    dx = ((f['x_fixed'] - point['x_fixed'] + 0x8000) & 0xffff) - 0x8000
                                                    dy = ((f['y_fixed'] - point['y_fixed'] + 0x8000) & 0xffff) - 0x8000
                                                    if max(abs(dx), abs(dy)) > 32*256 and not (target_pool == 'enemy' and f.get('id') == 0x7d): continue
                                                    other = port[target_pool][j] if port else None
                                                    rows.append({'address': f"{candidate['address']:04X}", 'id': f.get('id'), 'subid': f.get('subid'),
                                                                 'clone_owner': other.get('owner') if other else None,
                                                                 'native': select(candidate), 'clone': select(other)})
                                            return rows
                                        entry['contexts'][-1]['nearby_current'] = contacts(a, b, left)
                                        entry['contexts'][-1]['nearby_prior'] = contacts(prior_native, prior_clone, prior_native[pool][i] if prior_native else None)

                            entry['last_update'] = index
                            entry['count'] += 1
                            entry['value_counts'][f"{values['native']}/{values['clone']}"] += 1
                        if group[4] == 'BombRoomEntity':
                            location = native.get('gameplay') or {}
                            key = (address, field, location.get('group'), location.get('room'))
                            entry = bomb_difference_rooms.setdefault(key, {
                                'address': f'{address:04X}', 'field': field, 'group': key[2], 'room': key[3],
                                'first_update': index, 'last_update': -2, 'count': 0, 'runs': 0,
                                'value_counts': Counter(), 'contexts': []})
                            if index != entry['last_update'] + 1:
                                entry['runs'] += 1
                                if len(entry['contexts']) < 6:
                                    fields = ('state', 'substate', 'enabled', 'angle', 'speed', 'speed_z',
                                              'throw_direction', 'anim_counter', 'anim_parameter', 'x_fixed', 'y_fixed',
                                              'z_fixed', 'visible')
                                    def select(slot, original=False):
                                        if not slot or not slot['occupied']:
                                            return None
                                        fields_out = {name: slot['fields'].get(name) for name in fields}
                                        if fields_out['speed_z'] is None:
                                            fields_out['speed_z'] = slot['fields'].get('diagnostic_speed_z')
                                        if original and slot.get('raw'):
                                            raw = bytes.fromhex(slot['raw'])
                                            fields_out['speed_z'] = int.from_bytes(raw[0x14:0x16], 'little', signed=True)
                                            fields_out['var37'] = raw[0x37]
                                            fields_out['var3b'] = raw[0x3b]
                                        return fields_out
                                    entry['contexts'].append({'update': index, 'held': native['held'],
                                        'pressed': native['pressed'], 'native': select(left, True), 'clone': select(right),
                                        'prior_native': select(prior_native[pool][i], True) if prior_native else None,
                                        'prior_clone': select(prior_clone[pool][i]) if prior_clone else None,
                                        'native_link': select(a['special'][0], True), 'clone_link': select(b['special'][0]) if b else None,
                                        'native_parent': select(a['special'][2], True), 'clone_parent': select(b['special'][2]) if b else None})
                            entry['last_update'] = index
                            entry['count'] += 1
                            entry['value_counts'][f"{values['native']}/{values['clone']}"] += 1
                        if address == 0xd600 and group[2] == 5 and field in ('var2a', 'knockback_counter', 'knockback_angle', 'counter1'):
                            nf = left['fields']; cf = right['fields'] if right else {}
                            parent = a['special'][2]['fields']; location = native.get('gameplay') or {}
                            key = (field, nf['state'], parent['state'], location.get('group'), location.get('room'))
                            data = sword_contact_differences.get(key)
                            if data is None:
                                data = {'field': field, 'native_child_state': key[1], 'native_parent_state': key[2],
                                        'group': key[3], 'room': key[4], 'first_update': index, 'count': 0,
                                        'first_values': values, 'nearby_contacts': nearby_link_contacts(a, b),
                                        'clone_child_state': cf.get('state'),
                                        'clone_parent_state': b['special'][2]['fields'].get('state') if b else None,
                                        'value_counts': Counter()}
                                sword_contact_differences[key] = data
                            data['count'] += 1
                            data['value_counts'][f"{values['native']}/{values['clone']}"] += 1
                        if address == 0xd000:
                            location = native.get('gameplay') or {}
                            key = (field, location.get('group'), location.get('room'))
                            entry = link_difference_rooms.get(key)
                            if entry is None:
                                entry = {'field': field, 'group': key[1], 'room': key[2],
                                         'first_update': index, 'count': 0, 'first_values': values,
                                         'clone_palette_timing': clone['state'].get('palette_timing'),
                                         'clone_protection_writer': clone['state'].get('link_protection_writer'),
                                         'nearby_contacts': nearby_link_contacts(a, b) if left['occupied'] else []}
                                if field in ('angle', 'speed', 'speed_z', 'var33', 'visible_flags', 'subid', 'var03', 'substate'):
                                    entry['first_motion_context'] = {
                                        'held': native['held'], 'pressed': native['pressed'],
                                        'native': {k: left['fields'].get(k) for k in ('id', 'subid', 'var03', 'state', 'substate', 'angle', 'speed', 'speed_z', 'x_fixed', 'y_fixed', 'z_fixed', 'var33', 'visible_flags')},
                                        'clone': {k: right['fields'].get(k) for k in ('id', 'subid', 'var03', 'state', 'substate', 'angle', 'speed', 'speed_z', 'x_fixed', 'y_fixed', 'z_fixed', 'var33', 'visible_flags')},
                                        'prior_native': {k: prior_native['special'][0]['fields'].get(k) for k in ('id','subid','var03','state','substate','angle','speed','speed_z','x_fixed','y_fixed','z_fixed','var33','visible_flags')} if prior_native else None,
                                        'prior_clone': {k: prior_clone['special'][0]['fields'].get(k) for k in ('id','subid','var03','state','substate','angle','speed','speed_z','x_fixed','y_fixed','z_fixed','var33','visible_flags')} if prior_clone else None,
                                        'owner': clone['state'].get('link_motion'),
                                        'native_gates': native.get('link_motion'),
                                        'previous_native_gates': prior_native_motion,
                                        'previous_clone_gates': prior_clone_motion
                                    }
                                if field in ('animation_pointer', 'var30', 'var31', 'var34'):
                                    # The cursor and base graphic are independent
                                    # native animation registers. Inspect the
                                    # first source animation state before/after.
                                    def animation(slot):
                                        if not slot: return None
                                        fields = slot['fields']
                                        raw = slot.get('raw')
                                        return {**{k: fields.get(k) for k in ('id','state','substate','anim_counter',
                                            'anim_parameter','animation_pointer','var30','var31','var34')},
                                            'mode': int(raw[0x60:0x62],16) if isinstance(raw,str) and len(raw)>=0x64 else None,
                                            'graphic': int(raw[0x62:0x64],16) if isinstance(raw,str) and len(raw)>=0x64 else None}
                                    entry['first_animation_context'] = {
                                        'native': animation(left), 'clone': animation(right),
                                        'prior_native': animation(prior_native['special'][0]) if prior_native else None,
                                        'prior_clone': animation(prior_clone['special'][0]) if prior_clone else None,
                                        'held': native['held'], 'pressed': native['pressed'],
                                        'native_gates': native.get('link_motion'),
                                        'owner': clone['state'].get('link_motion')}
                                if field == 'collision_mode':
                                    # D000 $25 is the pending damage register, not
                                    # an enemy collision mode. Retain the first
                                    # pre/post-dispatch context for real mismatches.
                                    contact_fields = ('id','state','substate','health','collision_mode','hit_pending',
                                                      'invincibility_counter','knockback_angle','knockback_counter')
                                    def contact(slot): return {k: slot['fields'].get(k) for k in contact_fields} if slot else None
                                    entry['first_contact_context'] = {
                                        'native': contact(left), 'clone': contact(right),
                                        'prior_native': contact(prior_native['special'][0]) if prior_native else None,
                                        'prior_clone': contact(prior_clone['special'][0]) if prior_clone else None,
                                        'held': native['held'], 'pressed': native['pressed'],
                                        'native_gates': native.get('link_motion'),
                                        'owner': clone['state'].get('link_motion')}
                                if field in ('subid', 'var03', 'substate'):
                                    entry['register_history'] = list(register_history)
                                link_difference_rooms[key] = entry
                            if field in ('angle','speed','speed_z','var33','visible_flags','subid','var03','substate','collision_mode','animation_pointer','var30','var31','var34'):
                                if 'value_counts' not in entry: entry['value_counts'] = Counter()
                                entry['value_counts'][f"{values['native']}/{values['clone']}"] += 1
                            entry['last_update'] = index
                            entry['count'] += 1
        prior_native, prior_clone = a, b
        prior_native_motion, prior_clone_motion = native.get('link_motion'), clone['state'].get('link_motion')
        updates = index + 1
    if not updates:
        raise ValueError('no aligned updates')
    results = [dict(zip(('phase', 'pool', 'id', 'subid', 'clone_owner'), key), **value)
               for key, value in groups.items()]
    results.sort(key=lambda row: (-sum(row['unknown_fields'].values()),
                                  -row['differing_slots'], row['first_update'], row['first_address']))
    return {'updates': updates, 'groups': results,
            'applicability': applicability.report(),
            'link_uncovered_states': sorted(
                (dict(zip(('phase', 'id', 'subid', 'state', 'substate', 'animation_mode'), key), **value)
                 for key, value in link_uncovered_states.items()),
                key=lambda row: (-sum(row['applicable_unverified_fields'].values()),
                                 -row['updates_with_gaps'], row['first_update'])),
            'link_applicable_gap_rooms': sorted(
                (dict(zip(('phase', 'id', 'subid', 'state', 'substate', 'group', 'room'), key), **value)
                 for key, value in link_applicable_gap_rooms.items()),
                key=lambda row: (-sum(row['fields'].values()), row['first_update'])),
            'link_difference_rooms': sorted(link_difference_rooms.values(), key=lambda row: (row['first_update'], row['field'])),
            'sword_contact_differences': sorted(sword_contact_differences.values(), key=lambda row: (row['first_update'], row['field'])),
            'animation_difference_rooms': sorted(animation_difference_rooms.values(),
                                                 key=lambda row: (row['first_update'], row['address'])),
            'bomb_difference_rooms': sorted(bomb_difference_rooms.values(),
                                            key=lambda row: (row['first_update'], row['address']))}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('capture', type=Path)
    parser.add_argument('--out', type=Path, required=True)
    parser.add_argument('--game', choices=sorted(GAMES), help='original game; defaults to capture metadata')
    args = parser.parse_args()
    game = args.game
    if game is None:
        metadata = args.capture / 'native/native.meta.json'
        if metadata.is_file():
            game = json.loads(metadata.read_text(encoding='utf-8')).get('game')
    if game is not None and game not in GAMES:
        parser.error('unknown native game in capture metadata')
    result = audit(read_updates(args.capture / 'native/updates.jsonl'),
                   read_updates(args.capture / 'clone/clone-updates.jsonl'), game=game)
    args.out.write_text(json.dumps(result, indent=2) + '\n', encoding='utf-8')
    print(f"Coverage audit: {result['updates']} updates; {len(result['groups'])} unresolved groups")
    for group in result['groups'][:20]:
        ident = '?' if group['id'] is None else f"{group['id']:02x}:{group['subid']:02x}"
        fields = ', '.join(f'{key}={count}' for key, count in group['unknown_fields'].most_common(5))
        differing = ', '.join(f'{key}={count}' for key, count in group['differing_fields'].most_common())
        print(f"{group['phase']} {group['pool']} {ident} {group['clone_owner']}: "
              f"unknown slots={group['unknown_slots']}, differing={group['differing_slots']}, "
              f"first={group['first_update']}@{group['first_address']}; {fields}; differences: {differing}")


if __name__ == '__main__':
    main()
