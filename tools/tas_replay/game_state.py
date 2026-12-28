"""Canonical gameplay fields sampled at the ROM's main-thread entry."""

GAME_STATE, CUTSCENE_INDEX, TEXT_ACTIVE = 0xC2EE, 0xC2EF, 0xCBA0
TEXT_DISPLAY_MODE, OPENED_MENU_TYPE = 0xCBA1, 0xCBCB
TEXTBOX_POSITION = 0xCBAC
RNG1, RNG2 = 0xFF94, 0xFF95
RNG_FIELDS = ("h_rng1", "h_rng2")
INVENTORY_MENU, RING_MENU, INVENTORY_TEXT_MODE = 1, 4, 2
STANDARD_GAMEPLAY = 2
PREGAME_INTRO = 0x0D
LINK_DIRECTION, LINK_Y, LINK_X = 0xD008, 0xD00A, 0xD00C
# w1Link.animCounter, animMode and the currently published body graphic (var31).
LINK_ANIM_COUNTER, LINK_ANIM_MODE, LINK_ANIM_GRAPHIC = 0xD020, 0xD030, 0xD031

# Clean US symbol addresses: wActiveGroup, wActiveRoom, wInventoryB,
# wLinkHealth, wNumRupees and wSwordLevel, in that order.
RAM_LAYOUT = {
    "ages": (0xCC2D, 0xCC30, 0xC688, 0xC6AA, 0xC6AD, 0xC6B2),
    "seasons": (0xCC49, 0xCC4C, 0xC680, 0xC6A2, 0xC6A5, 0xC6AC),
}
INTEGER_FIELDS = ("group", "room", "x_fixed", "y_fixed", "facing",
                  "link_anim_mode", "link_anim_graphic", "link_anim_counter",
                  "health_quarters", "max_health_quarters", "rupees",
                  "equipped_a", "equipped_b", "sword_level")
FIELDS = (*INTEGER_FIELDS, "dialogue_open", "dialogue_position")


def decode_bcd(value):
    return (value >> 4) * 10 + (value & 15)


def native_prologue_dialogue(read, phase):
    # Both games dispatch the pregame cutscene from standardGameState.
    # Its Link object and textbox belong to the prologue, not the room.
    if (phase == "gameplay" and read(GAME_STATE) == STANDARD_GAMEPLAY
            and read(CUTSCENE_INDEX) == PREGAME_INTRO):
        return bool(read(TEXT_ACTIVE))
    return None


def native_room_dialogue(read):
    # showItemText2 uses inventory text mode for item descriptions and
    # the ring list's title line. These are drawn by the menu, not by
    # DialogueBox. Both menus still use standard mode for real textboxes.
    return bool(read(TEXT_ACTIVE)) and not (
        read(OPENED_MENU_TYPE) in (INVENTORY_MENU, RING_MENU) and
        read(TEXT_DISPLAY_MODE) == INVENTORY_TEXT_MODE)


def native_dialogue_position(read, is_open):
    # wTextboxPosition is the resolved native tilemap placement, not a text ID.
    return read(TEXTBOX_POSITION) if is_open else None


def validate_dialogue_position(row, side, index, prefix=""):
    key = prefix + "dialogue_position"
    opened = row.get(prefix + "dialogue_open")
    value = row.get(key)
    valid = (type(value) is int and 0 <= value <= 6) if opened else value is None
    if key not in row or not valid:
        raise ValueError(f"{side}: missing or invalid {key} at update {index}; record both captures again")


def native_rng(read):
    return dict(h_rng1=read(RNG1), h_rng2=read(RNG2))


def validate_rng(snapshot, side, index):
    rng = snapshot.get("rng")
    if not isinstance(rng, dict):
        raise ValueError(f"{side}: missing RNG at update {index}; record both captures again")
    for field in RNG_FIELDS:
        if type(rng.get(field)) is not int or not 0 <= rng[field] <= 0xff:
            raise ValueError(f"{side}: missing or invalid RNG field {field} at update {index}")
    return rng


def rng_differences(original, clone, index):
    a = validate_rng(original, "ROM", index)
    b = validate_rng(clone, "clone", index)
    return {field: {"native": a[field], "clone": b[field]}
            for field in RNG_FIELDS if a[field] != b[field]}


def native_graphics_residency(read, game):
    # Diagnostic only: the native object graphics table retains unused headers.
    cursor = 0xcc06 if game == "ages" else 0xcc05
    return dict(cursor=read(cursor), slots=[[read(cursor + 2 + slot * 2),
        read(cursor + 3 + slot * 2)] for slot in range(8)],
        scroll_mode=read(0xcd00), native_cutscene=read(CUTSCENE_INDEX),
        extra_enemy=read(cursor + 0x17), extra_interaction=read(cursor + 0x18))


def native_gameplay(read, game, phase):
    if (phase != "gameplay" or read(GAME_STATE) != STANDARD_GAMEPLAY
            or read(CUTSCENE_INDEX) == PREGAME_INTRO):
        return None
    group, room, slot_b, health, rupees, sword = RAM_LAYOUT[game]
    dialogue_open = native_room_dialogue(read)
    return dict(group=read(group), room=read(room),
                x_fixed=read(LINK_X) | read(LINK_X + 1) << 8,
                y_fixed=read(LINK_Y) | read(LINK_Y + 1) << 8,
                facing=read(LINK_DIRECTION), link_anim_mode=read(LINK_ANIM_MODE),
                link_anim_graphic=read(LINK_ANIM_GRAPHIC), link_anim_counter=read(LINK_ANIM_COUNTER),
                health_quarters=read(health),
                max_health_quarters=read(health + 1),
                rupees=decode_bcd(read(rupees)) + 100 * decode_bcd(read(rupees + 1)),
                equipped_a=read(slot_b + 1), equipped_b=read(slot_b),
                sword_level=read(sword), dialogue_open=dialogue_open,
                dialogue_position=native_dialogue_position(read, dialogue_open))


def validate_snapshot(state, side, index):
    if not isinstance(state, dict):
        raise ValueError(f"{side}: missing or invalid gameplay field {INTEGER_FIELDS[0]} at update {index}")
    for field in INTEGER_FIELDS:
        if type(state.get(field)) is not int:
            raise ValueError(f"{side}: missing or invalid gameplay field {field} at update {index}")
    if type(state.get("dialogue_open")) is not bool:
        raise ValueError(f"{side}: missing or invalid gameplay field dialogue_open at update {index}")
    validate_dialogue_position(state, side, index)


def differences(original, clone, index):
    if original is not None:
        validate_snapshot(original, "ROM", index)
    if clone is not None:
        validate_snapshot(clone, "clone", index)
    if original is None or clone is None:
        if original is None and clone is None:
            return {}
        return {"gameplay_active": {"native": original is not None, "clone": clone is not None}}
    # Both snapshots have already passed the full type/schema validation.
    if original == clone:
        return {}
    return {f: {"native": original[f], "clone": clone[f]}
            for f in FIELDS if original[f] != clone[f]}
