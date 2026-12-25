"""Strict, address-ordered comparison of all physical gameplay object slots.

Only the published live fields are compared; raw WRAM mirror bytes are a
diagnostic, not evidence that the managed runtime owns the same field.
"""
from collections import Counter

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


def inventory(snapshot, side, index):
    if snapshot is None or "object_slots" not in snapshot:
        raise ValueError(f"{side}: missing object_slots at update {index}; record both captures with object slots")
    data = snapshot["object_slots"]
    if data is None:
        if side == "native":
            raise ValueError(f"native: unavailable object_slots at update {index}")
        return None  # The clone explicitly has no mapped object state for this phase.
    if not isinstance(data, dict) or set(data) != set(POOLS):
        raise ValueError(f"{side}: incomplete object slot pools at update {index}")
    for pool, addresses in POOLS.items():
        slots = data[pool]
        if not isinstance(slots, list) or len(slots) != len(addresses):
            raise ValueError(f"{side}: incomplete {pool} slot pool at update {index}")
        for slot, address in zip(slots, addresses):
            if (not isinstance(slot, dict) or slot.get("address") != address
                    or "occupied" not in slot
                    or not (type(slot["occupied"]) is bool or side == "clone" and slot["occupied"] is None)
                    or not isinstance(slot.get("fields"), dict)):
                raise ValueError(f"{side}: invalid {pool} slot 0x{address:04x} at update {index}")
            if side == "native" and slot["occupied"] and any(field not in slot["fields"] for field in FIELDS):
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
            if not equal(lfields[field], value):
                delta[field] = {"native": lfields[field], "clone": value}
    return delta, missing, covered


def compare_slots(native, clone, index):
    """Summarize every slot and return exact differing and uncovered fields."""
    a, b = inventory(native, "native", index), inventory(clone, "clone", index)
    counts = Counter(match=0, difference=0, unknown=0)
    active = Counter(native=0, clone=0)
    covered_fields = 0
    occupancy_complete = True
    unknown_fields = Counter()
    mismatches = []
    first_uncovered = None
    for pool, addresses in POOLS.items():
        for offset, address in enumerate(addresses):
            left = a[pool][offset]
            active["native"] += left["occupied"]
            right = b[pool][offset] if b is not None else None
            if right is None or right["occupied"] is None:
                occupancy_complete = False
            elif right["occupied"]:
                active["clone"] += 1
            if right is not None and left["occupied"] is False and right["occupied"] is False:
                counts["match"] += 1
                continue
            delta, missing, covered = slot_comparison(left, right)
            covered_fields += covered
            if missing:
                unknown_fields.update(missing)
                if first_uncovered is None:
                    first_uncovered = {"pool": pool, "address": address, "fields": missing}
            counts["difference" if delta else "unknown" if missing else "match"] += 1
            if delta:
                mismatches.append({"pool": pool, "address": address,
                                   "native_owner": left.get("owner"),
                                   "clone_owner": right.get("owner"), "fields": delta})
    return {"slots": dict(counts), "active": dict(active), "coverage_available": b is not None,
            "occupancy_complete": occupancy_complete,
            "fields_compared": covered_fields, "unknown_fields": dict(unknown_fields),
            "first_uncovered": first_uncovered, "differences": mismatches}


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
