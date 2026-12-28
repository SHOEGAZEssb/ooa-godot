"""Full validation and comparison of the native capture schema."""
from native_game_state import (
    GAME_STATE, CUTSCENE_INDEX, TEXT_ACTIVE, TEXT_DISPLAY_MODE,
    OPENED_MENU_TYPE, TEXTBOX_POSITION, RNG1, RNG2,
    RNG_FIELDS, INVENTORY_MENU, RING_MENU, INVENTORY_TEXT_MODE,
    STANDARD_GAMEPLAY, PREGAME_INTRO, LINK_DIRECTION, LINK_Y,
    LINK_X, LINK_ANIM_COUNTER, LINK_ANIM_MODE, LINK_ANIM_GRAPHIC,
    RAM_LAYOUT, INTEGER_FIELDS, FIELDS, decode_bcd,
    native_prologue_dialogue, native_room_dialogue, native_dialogue_position, native_rng,
    native_graphics_residency, native_gameplay
)


def validate_dialogue_position(row, side, index, prefix=""):
    key = prefix + "dialogue_position"
    opened = row.get(prefix + "dialogue_open")
    value = row.get(key)
    valid = (type(value) is int and 0 <= value <= 6) if opened else value is None
    if key not in row or not valid:
        raise ValueError(f"{side}: missing or invalid {key} at update {index}; record both captures again")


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
