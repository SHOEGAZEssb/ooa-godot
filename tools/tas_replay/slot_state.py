"""Strict, address-ordered comparison of all physical gameplay object slots.

Only the published live fields are compared; raw WRAM mirror bytes are a
diagnostic, not evidence that the managed runtime owns the same field.
"""

# Physical bank 1: four 0x40-byte regions in each $dXxx page
# (oracles-disasm include/wram.s and include/structs.s). The special
# region includes the four parent-item overlays $d200-$d500.
POOLS = {
    "special": range(0xD000, 0xD600, 0x100),
    "item": range(0xD600, 0xE000, 0x100),
    "interaction": range(0xD040, 0xE000, 0x100),
    "enemy": range(0xD080, 0xE000, 0x100),
    "part": range(0xD0C0, 0xE000, 0x100),
}
SLOT_COUNT = sum(map(len, POOLS.values()))
# Compare coordinates once, as complete 8.8 words, rather than counting their
# low and high byte aliases as additional independent state.
FIELDS = (
    "enabled", "id", "subid", "var03", "state", "substate", "counter1", "counter2",
    "direction", "angle", "x_fixed", "y_fixed", "z_fixed", "speed", "visible",
    "visible_flags", "anim_counter", "anim_parameter", "health", "hit_pending",
    "invincibility_counter", "knockback_angle", "knockback_counter", "stun_counter",
    "var30", "var33",
)


FIELD_NAMES = frozenset(FIELDS)
COVERAGE_FIELDS = ("occupied", *FIELDS)
COVERAGE_BITS = {field: 1 << index for index, field in enumerate(COVERAGE_FIELDS)}
COVERAGE_ALL = (1 << len(COVERAGE_FIELDS)) - 1

OBJECT_FIELDS = (
    "enabled", "id", "subid", "var03", "state", "substate", "counter1", "counter2",
    "direction", "angle", "y", "yh", "x", "xh", "z", "zh",
)


def decode_native_fields(raw):
    fields = dict(zip(OBJECT_FIELDS, raw))
    fields.update(
        visible=bool(raw[0x1A] & 0x80), visible_flags=raw[0x1A],
        x_fixed=int.from_bytes(raw[0x0C:0x0E], "little"),
        y_fixed=int.from_bytes(raw[0x0A:0x0C], "little"),
        z_fixed=int.from_bytes(raw[0x0E:0x10], "little", signed=True),
        speed=raw[0x10], anim_counter=raw[0x20], anim_parameter=raw[0x21],
        health=raw[0x29], hit_pending=bool(raw[0x2A] & 0x80), invincibility_counter=raw[0x2B],
        knockback_angle=raw[0x2C], knockback_counter=raw[0x2D],
        stun_counter=raw[0x2E], var30=raw[0x30], var33=raw[0x33],
    )
    return fields


def inventory(snapshot, side, index, previous=None):
    if snapshot is None or "object_slots" not in snapshot:
        raise ValueError(f"{side}: missing object_slots at update {index}; record both captures with object slots")
    data = snapshot["object_slots"]
    if data is None:
        if side == "native":
            raise ValueError(f"native: unavailable object_slots at update {index}")
        return None  # The clone explicitly has no mapped object state for this phase.
    if data is previous:
        return data
    if not isinstance(data, dict) or set(data) != set(POOLS):
        raise ValueError(f"{side}: incomplete object slot pools at update {index}")
    for pool, addresses in POOLS.items():
        slots = data[pool]
        prior = previous[pool] if previous is not None else None
        if slots is prior:
            continue
        if not isinstance(slots, list) or len(slots) != len(addresses):
            raise ValueError(f"{side}: incomplete {pool} slot pool at update {index}")
        for offset, (slot, address) in enumerate(zip(slots, addresses)):
            if prior is not None and slot is prior[offset]:
                continue
            if (not isinstance(slot, dict) or slot.get("address") != address
                    or "occupied" not in slot
                    or not (type(slot["occupied"]) is bool or side == "clone" and slot["occupied"] is None)
                    or not isinstance(slot.get("fields"), dict)):
                raise ValueError(f"{side}: invalid {pool} slot 0x{address:04x} at update {index}")
            if side == "native" and slot["occupied"] and not FIELD_NAMES.issubset(slot["fields"]):
                raise ValueError(f"native: incomplete occupied slot 0x{address:04x} at update {index}")
    return data


def equal(left, right):
    return type(left) is type(right) and left == right


def slot_comparison(left, right):
    """Single physical slot; reused by the strict gate and video."""
    delta, missing = {}, []
    covered = 0
    if left is None or right is None or right["occupied"] is None:
        return delta, ["occupied"], 0
    if left["occupied"] != right["occupied"]:
        delta["occupied"] = {"native": left["occupied"], "clone": right["occupied"]}
    elif left["occupied"]:
        lfields, rfields = left["fields"], right["fields"]
        # D000 is the fixed Link owner even while its native ID changes.
        # Other physical slots can hold different species or subtypes; do
        # not score their payload unless the two identities are confirmed.
        identity_differs = any(field in rfields and rfields[field] is not None
                               and not equal(lfields[field], rfields[field])
                               for field in ("id", "subid"))
        identity_known = left["address"] == 0xD000 or all(
            field in rfields and rfields[field] is not None for field in ("id", "subid"))
        for field in FIELDS:
            value = rfields.get(field)
            if value is None or ((identity_differs or not identity_known) and field not in ("id", "subid", "enabled")):
                missing.append(field)
                continue
            covered += 1
            original = lfields[field]
            if type(original) is not type(value) or original != value:
                delta[field] = {"native": original, "clone": value}
    return delta, missing, covered


class SlotComparisonCache:
    """Reuse exact immutable observations decoded from lossless delta rows.

    The cache is scoped to one pair of sequential traces. Unchanged pools
    keep their already-validated result; within a changed pool, unchanged
    immutable slot pairs retain their exact field result and coverage mask.
    Full observations and the ordinary single-row comparison remain valid.
    """
    def __init__(self, *, capture_coverage=False):
        self.capture_coverage = capture_coverage
        self.native = self.clone = None
        self.pools = {}
        self.slots = {pool: [None] * len(addresses) for pool, addresses in POOLS.items()}
        self.summary = None


def _pool_comparison(pool, addresses, a, b, capture_coverage=False, slot_cache=None):
    matches = mismatched = unknown_slots = native_active = clone_active = 0
    covered_fields = 0
    occupancy_complete = True
    unknown_fields = {}
    mismatches = []
    first_uncovered = None
    masks = [] if capture_coverage else None
    for offset, address in enumerate(addresses):
        left = a[offset]
        native_active += left["occupied"]
        right = b[offset] if b is not None else None
        if right is None or right["occupied"] is None:
            occupancy_complete = False
        elif right["occupied"]:
            clone_active += 1
        if right is not None and left["occupied"] is False and right["occupied"] is False:
            matches += 1
            if masks is not None:
                masks.append(COVERAGE_BITS["occupied"])
            continue
        prior = slot_cache[offset] if slot_cache is not None else None
        if prior is not None and left is prior[0] and right is prior[1]:
            delta, missing, covered, mask = prior[2]
        else:
            delta, missing, covered = slot_comparison(left, right)
            mask = None
            if masks is not None:
                if "occupied" in missing:
                    mask = 0
                elif left["occupied"] and right["occupied"]:
                    mask = COVERAGE_ALL ^ sum(COVERAGE_BITS[field] for field in missing)
                else:
                    mask = COVERAGE_BITS["occupied"]
            if slot_cache is not None:
                slot_cache[offset] = left, right, (delta, missing, covered, mask)
        if masks is not None:
            masks.append(mask)
        covered_fields += covered
        if missing:
            for field in missing:
                unknown_fields[field] = unknown_fields.get(field, 0) + 1
            if first_uncovered is None:
                first_uncovered = {"pool": pool, "address": address, "fields": missing}
        if delta:
            mismatched += 1
        elif missing:
            unknown_slots += 1
        else:
            matches += 1
        if delta:
            mismatches.append({"pool": pool, "address": address,
                               "native_owner": left.get("owner"),
                               "clone_owner": right.get("owner"), "fields": delta})
    return (matches, mismatched, unknown_slots, native_active, clone_active, covered_fields,
            occupancy_complete, unknown_fields, first_uncovered, mismatches, masks)


def compare_slots(native, clone, index, *, cache=None):
    """Summarize every slot and return exact differing and uncovered fields."""
    a = inventory(native, "native", index, cache.native if cache else None)
    b = inventory(clone, "clone", index, cache.clone if cache else None)
    if cache is not None and cache.summary is not None and a is cache.native and b is cache.clone:
        return cache.summary
    matches = mismatched = unknown_slots = native_active = clone_active = 0
    covered_fields = 0
    occupancy_complete = True
    unknown_fields = {}
    mismatches = []
    first_uncovered = None
    masks = [] if cache is not None and cache.capture_coverage else None
    for pool, addresses in POOLS.items():
        left, right = a[pool], b[pool] if b is not None else None
        prior = cache.pools.get(pool) if cache else None
        if prior is not None and left is prior[0] and right is prior[1]:
            result = prior[2]
        else:
            result = _pool_comparison(pool, addresses, left, right, masks is not None,
                                      cache.slots[pool] if cache else None)
            if cache is not None:
                cache.pools[pool] = left, right, result
        pm, pd, pu, na, ca, fields, complete, unknown, uncovered, differences, pool_masks = result
        if masks is not None:
            masks.extend(pool_masks)
        matches += pm
        mismatched += pd
        unknown_slots += pu
        native_active += na
        clone_active += ca
        covered_fields += fields
        occupancy_complete &= complete
        for field, count in unknown.items():
            unknown_fields[field] = unknown_fields.get(field, 0) + count
        if first_uncovered is None:
            first_uncovered = uncovered
        mismatches.extend(differences)
    summary = {"slots": {"match": matches, "difference": mismatched, "unknown": unknown_slots},
               "active": {"native": native_active, "clone": clone_active},
               "coverage_available": b is not None, "occupancy_complete": occupancy_complete,
               "fields_compared": covered_fields, "unknown_fields": unknown_fields,
               "first_uncovered": first_uncovered, "differences": mismatches}
    if masks is not None:
        summary["coverage_masks"] = tuple(masks)
    if cache is not None:
        cache.native, cache.clone, cache.summary = a, b, summary
    return summary


def slot_table(native, clone, aligned, index):
    """Address-ordered rows with the same per-field statuses as the strict gate.

    Legacy video or an unrepresented phase still displays the known side, but
    it cannot generate green comparisons. Empty slots have no live payload.
    """
    def optional(snapshot, side):
        if snapshot is None or "object_slots" not in snapshot:
            return None
        return inventory(snapshot, side, index)

    def values(slot):
        if slot is None:
            return {}
        return {"occupied": slot["occupied"], **(slot["fields"] if slot["occupied"] else {})}

    a, b = optional(native, "native"), optional(clone, "clone")
    rows = []
    for pool, addresses in POOLS.items():
        for offset, address in enumerate(addresses):
            left = a[pool][offset] if a is not None else None
            right = b[pool][offset] if b is not None else None
            delta, missing, _ = slot_comparison(left, right) if aligned else ({}, ["occupied"], 0)
            status = "difference" if delta else "unknown" if missing else "match"
            both_occupied = left is not None and right is not None and left["occupied"] and right["occupied"]
            fields = {}
            for field in ("occupied", *FIELDS):
                if not aligned or field in missing or (field != "occupied" and not both_occupied):
                    fields[field] = "unknown"
                else:
                    fields[field] = "difference" if field in delta else "match"
            rows.append({"address": address, "pool": pool, "status": status, "fields": fields,
                         "native": values(left), "clone": values(right)})
    return sorted(rows, key=lambda row: row["address"])
