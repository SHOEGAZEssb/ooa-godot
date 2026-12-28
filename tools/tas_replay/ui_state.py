"""Full validation and comparison of the native capture schema."""
from native_ui_state import (
    HUD_FIELDS, HUD_ABSENT, TEXT_MASK_BYTES, EMPTY_TEXT,
    native_hud, native_text_content
)


HUD_FIELD_NAMES = frozenset(HUD_FIELDS)


def validate_ui(snapshot, side, index):
    hud = snapshot.get("hud")
    if (not isinstance(hud, dict) or hud.keys() != HUD_FIELD_NAMES
            or hud["mode"] not in ("absent", "visible", "hidden")):
        raise ValueError(f"{side}: missing or invalid HUD state at update {index}; record both captures again")
    if hud["mode"] == "absent":
        if hud != HUD_ABSENT:
            raise ValueError(f"{side}: absent HUD has live values at update {index}")
    else:
        if type(hud["updates_enabled"]) is not bool:
            raise ValueError(f"{side}: invalid HUD update gate at update {index}")
        for key in ("displayed_health", "displayed_money"):
            if type(hud[key]) is not int or hud[key] < 0:
                raise ValueError(f"{side}: invalid HUD {key} at update {index}")
        for key in ("money_selector", "key_count", "item_a", "item_b"):
            if hud[key] is not None and type(hud[key]) is not int:
                raise ValueError(f"{side}: invalid HUD {key} at update {index}")
        for key in ("item_a_tiles", "item_b_tiles"):
            value = hud[key]
            if value is not None and (not isinstance(value, str) or len(value) != 4):
                raise ValueError(f"{side}: invalid HUD item overlay at update {index}")
        if hud["layout"] not in (None, "normal", "extra_hearts", "biggoron"):
            raise ValueError(f"{side}: invalid HUD layout at update {index}")
    if "text_content" not in snapshot:
        raise ValueError(f"{side}: missing textbox content at update {index}; record both captures again")
    text = snapshot["text_content"]
    opened = snapshot.get("prologue_dialogue_open") is True or (snapshot.get("gameplay") or {}).get("dialogue_open") is True
    if opened and text is None:
        raise ValueError(f"{side}: open textbox has no glyph plane at update {index}")
    if text is not None:
        if not isinstance(text, str) or len(text) != TEXT_MASK_BYTES * 2:
            raise ValueError(f"{side}: invalid textbox glyph plane at update {index}")
        try:
            if len(bytes.fromhex(text)) != TEXT_MASK_BYTES:
                raise ValueError("wrong glyph plane size")
        except ValueError as exc:
            raise ValueError(f"{side}: invalid textbox glyph plane at update {index}") from exc
    return hud, text


def ui_differences(a, b, index):
    ah, at = validate_ui(a, "ROM", index)
    bh, bt = validate_ui(b, "clone", index)
    # The exact HUD schema and every value have already been validated.
    return ({} if ah == bh else {field: {"native": ah[field], "clone": bh[field]}
             for field in HUD_FIELDS if ah[field] != bh[field]},
            {} if at == bt else {"text_content": {"native": at, "clone": bt}})
