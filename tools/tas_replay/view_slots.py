"""Two compact, address-ordered columns per side; all slot gate fields."""
from slot_state import FIELDS, SLOT_COUNT, slot_table

COLUMN_WIDTH = 242
PANEL_WIDTH = COLUMN_WIDTH * 2 + 4
ROWS_PER_COLUMN = SLOT_COUNT // 2
ROW_HEIGHT = 17
TABLE_TOP = 39
PANEL_HEIGHT = TABLE_TOP + ROWS_PER_COLUMN * ROW_HEIGHT + 3

POOL_LETTER = {"special": "S", "item": "I", "interaction": "N", "enemy": "E", "part": "P"}
# Field key, compact heading, hex digit width. 8.8 words occupy four digits.
FIRST_LINE = (
    ("address", "ADDR", 4), ("pool", "P", 1), ("occupied", "O", 1),
    ("enabled", "EN", 2), ("id", "ID", 2), ("subid", "SI", 2),
    ("var03", "03", 2), ("state", "ST", 2), ("substate", "SS", 2),
    ("x_fixed", "X", 4), ("y_fixed", "Y", 4), ("z_fixed", "Z", 4),
)
SECOND_LINE = (
    ("counter1", "C1", 2), ("counter2", "C2", 2),
    ("direction", "DR", 2), ("angle", "AN", 2), ("speed", "SP", 2),
    ("visible", "VI", 2), ("visible_flags", "VF", 2),
    ("anim_counter", "AC", 2), ("anim_parameter", "AP", 2),
    ("health", "HP", 2), ("hit_pending", "HT", 2),
    ("invincibility_counter", "IV", 2), ("knockback_angle", "KA", 2),
    ("knockback_counter", "KC", 2), ("stun_counter", "SC", 2),
    ("var30", "30", 2), ("var33", "33", 2),
)
assert set(field for field, _, _ in (*FIRST_LINE, *SECOND_LINE)) == {"address", "pool", "occupied", *FIELDS}
assert all(sum(width * 6 + 2 for _, _, width in line) + 4 <= COLUMN_WIDTH
           for line in (FIRST_LINE, SECOND_LINE))


def hex_value(value, digits, field):
    if value is None:
        return "-" * digits
    if type(value) is bool:
        value = int(value)
    mask = (1 << (digits * 4)) - 1
    if type(value) is not int or value > mask or value < (-(mask + 1) // 2 if field == "z_fixed" else 0):
        return "!" * digits
    return f"{value & mask:0{digits}X}"


def draw_slot_panel(rows, side, draw_text, colors, neutral):
    """Return one panel, never resize the gameplay image."""
    background = bytes((18, 24, 34)) if side == "native" else bytes((23, 30, 43))
    alternating = bytes((25, 32, 44)) if side == "native" else bytes((30, 38, 51))
    panel = bytearray(background * (PANEL_WIDTH * PANEL_HEIGHT))
    text = lambda value, x, y, color=neutral: draw_text(panel, value, x, y, color, canvas_width=PANEL_WIDTH)
    text(("ORIGINAL ROM" if side == "native" else "GODOT CLONE") + " 64 OBJECT SLOTS", 3, 3)
    text("S SPECIAL  I ITEM  N INTERACTION  E ENEMY  P PART", 3, 13)
    for col in range(2):
        origin = 3 + col * (COLUMN_WIDTH + 4)
        for line, y in ((FIRST_LINE, 22), (SECOND_LINE, 31)):
            x = origin
            for field, heading, digits in line:
                text(heading, x, y)
                x += digits * 6 + 2
        for offset in range(ROWS_PER_COLUMN):
            row = rows[col * ROWS_PER_COLUMN + offset]
            y = TABLE_TOP + offset * ROW_HEIGHT
            if offset & 1:
                for scan in range(ROW_HEIGHT):
                    pos = ((y + scan) * PANEL_WIDTH + origin - 1) * 3
                    panel[pos: pos + (COLUMN_WIDTH - 4) * 3] = alternating * (COLUMN_WIDTH - 4)
            occupied = row[side].get("occupied")
            for line, dy in ((FIRST_LINE, 0), (SECOND_LINE, 8)):
                x = origin
                for field, _, digits in line:
                    if occupied is not True and field not in ("address", "pool", "occupied"):
                        # Empty and unrepresented slots still have a row, but
                        # printing 26 dashes for each one hides the live data.
                        if field == "enabled":
                            text("EMPTY" if occupied is False else "N/A", x, y,
                                 colors[row["fields"]["occupied"]] if row["fields"]["occupied"] == "difference"
                                 else colors["unknown"])
                        break
                    if field == "address":
                        value, status = f"{row['address']:04X}", row["status"]
                    elif field == "pool":
                        value, status = POOL_LETTER[row["pool"]], None
                    else:
                        value = hex_value(row[side].get(field), digits, field)
                        status = row["fields"][field]
                    text(value, x, y + dy, colors[status] if status else neutral)
                    x += digits * 6 + 2
    return panel


LEGEND = (
    "OBJECT SLOT FIELD KEY",
    "P POOL  O OCCUPIED  EN ENABLED",
    "ID/SI ID/SUBID  ST/SS STATE/SUBSTATE",
    "03/30/33 NATIVE VARIABLE BYTES",
    "X/Y/Z 8.8 HEX COORDINATES",
    "C1/C2 COUNTERS  DR DIRECTION  AN ANGLE",
    "SP SPEED  VI VISIBLE  VF VISIBLE FLAGS",
    "AC/AP ANIMATION COUNTER/PARAMETER",
    "HP HEALTH  HT HIT PENDING  IV INVINCIBILITY",
    "KA/KC KNOCKBACK ANGLE/COUNTER  SC STUN",
    "EMPTY SLOTS HAVE NO LIVE PAYLOAD",
    "RAW WRAM BYTES ARE NOT SCORED",
)
