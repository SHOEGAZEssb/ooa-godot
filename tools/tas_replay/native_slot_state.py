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
    "var30", "var33", "speed_z", "collision_radius_y", "collision_radius_x", "collision_type", "collision_mode", "damage", "related_obj1", "related_obj2", "animation_pointer",
    "var31", "var32", "var34", "var35", "var36", "var37",
    "oam_flags", "oam_tile_base",
    "var3d", "oam_flags_backup", "speed_tmp", "var12", "var13", "var3e", "var3f", "var2a", "var3a", "var38", "var39",
    # Used where only the related object page is read, never alongside the full word.
    "related_obj2_page",
    # Independently consumed tile-position and tile-value registers in
    # non-pointer interaction handlers; not compared with pointer aliases.
    "var18", "var19",
    # Dynamic object graphics retain their asset-relative tile offset when
    # the physical VRAM block moves. Keep the existing absolute OAM base
    # field and its strict bits for fixed graphics unchanged.
    "sprite_tile_offset",
    # Ages seeds use their child subid only as a Boolean shooter/Satchel
    # origin. The exact nonzero byte is incidental parent CPU register C.
    "ages_seed_shooter_origin",
)


FIELD_NAMES = frozenset(FIELDS)
COVERAGE_FIELDS = ("occupied", *FIELDS)
COVERAGE_BITS = {field: 1 << index for index, field in enumerate(COVERAGE_FIELDS)}
COVERAGE_ALL = (1 << len(COVERAGE_FIELDS)) - 1

OBJECT_FIELDS = (
    "enabled", "id", "subid", "var03", "state", "substate", "counter1", "counter2",
    "direction", "angle", "y", "yh", "x", "xh", "z", "zh",
)


def decode_native_fields(raw, address=None):
    fields = dict(zip(OBJECT_FIELDS, raw))
    fields.update(
        visible=bool(raw[0x1A] & 0x80), visible_flags=raw[0x1A],
        oam_flags_backup=raw[0x1B], oam_flags=raw[0x1C], oam_tile_base=raw[0x1D],
        sprite_tile_offset=raw[0x1D] & 0x1F,
        ages_seed_shooter_origin=bool(raw[2]) if address in POOLS["item"] and 0x20 <= raw[1] <= 0x24 else False,
        x_fixed=int.from_bytes(raw[0x0C:0x0E], "little"),
        y_fixed=int.from_bytes(raw[0x0A:0x0C], "little"),
        z_fixed=int.from_bytes(raw[0x0E:0x10], "little", signed=True),
        # $11-$13 are target speed and convergence registers for Link;
        # other object handlers may reuse the same physical bytes.
        speed=raw[0x10], speed_tmp=raw[0x11], var12=raw[0x12], var13=raw[0x13], speed_z=int.from_bytes(raw[0x14:0x16], "little", signed=True),
        related_obj1=int.from_bytes(raw[0x16:0x18], "little"),
        related_obj2=int.from_bytes(raw[0x18:0x1A], "little"), related_obj2_page=raw[0x19], var18=raw[0x18], var19=raw[0x19],
        anim_counter=raw[0x20], anim_parameter=raw[0x21],
        animation_pointer=int.from_bytes(raw[0x22:0x24], "little"),
        collision_radius_y=raw[0x26], collision_radius_x=raw[0x27],
        # $25 is the collision-mode byte on ENEMY/PART; on SPECIAL Link
        # it is damageToApply. Keep the existing single physical bit.
        collision_type=raw[0x24], collision_mode=raw[0x25], damage=raw[0x28],
        # D000 checks the complete contact byte (including $01); the
        # generic ENEMY/PART status contract checks bit 7 instead.
        health=raw[0x29], hit_pending=bool(raw[0x2A] if address == 0xD000 else raw[0x2A] & 0x80),
        invincibility_counter=raw[0x2B],
        knockback_angle=raw[0x2C], knockback_counter=raw[0x2D],
        stun_counter=raw[0x2E], var30=raw[0x30], var31=raw[0x31], var32=raw[0x32], var33=raw[0x33],
        var34=raw[0x34], var35=raw[0x35], var36=raw[0x36], var37=raw[0x37], var3d=raw[0x3D], var3e=raw[0x3E], var3f=raw[0x3F], var2a=raw[0x2A], var3a=raw[0x3A], var38=raw[0x38], var39=raw[0x39],
    )
    return fields
