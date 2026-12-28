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
