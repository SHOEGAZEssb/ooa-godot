"""Map each picture to the logical snapshots used by the comparison gate."""

import hashlib
from itertools import chain

from compare import read_trace
from game_state import RNG_FIELDS, validate_snapshot, validate_dialogue_position, validate_rng
from timeline import read_updates
from slot_state import compare_slots


class PictureUpdates:
    """Track update-entry snapshots by each picture's consumed update count."""

    def __init__(self, pictures, updates, side, *, initial_count=0):
        self.pictures = iter(pictures)
        self.updates = iter(updates)
        self.side = side
        self.count = initial_count
        self.snapshot = None

    def next(self, frame):
        row = next(self.pictures, None)
        if row is None:
            raise ValueError(f"{self.side}: missing picture trace for frame {frame}")
        count = row.get("update_count")
        if type(count) is not int or count < self.count:
            raise ValueError(f"{self.side}: invalid logical update count at frame {frame}; use the updates clock")
        while self.count < count:
            update = next(self.updates, None)
            if update is None:
                raise ValueError(f"{self.side}: missing logical update {self.count} for frame {frame}")
            self.snapshot = update if self.side == "native" else update["state"]
            if "gameplay" not in self.snapshot:
                raise ValueError(f"{self.side}: missing gameplay snapshot at update {self.count}; recapture the run")
            if self.snapshot["gameplay"] is not None:
                validate_snapshot(self.snapshot["gameplay"], self.side, self.count)
            validate_dialogue_position(self.snapshot, self.side, self.count, "prologue_")
            validate_rng(self.snapshot, self.side, self.count)
            self.count += 1
        # A count is the number of entries consumed, not the index of the last entry.
        return count, self.snapshot

    def check_end(self):
        if next(self.pictures, None) is not None:
            raise ValueError(f"{self.side}: picture trace has more frames than the RGB capture")


def window_source(directory, side, update_name):
    pictures = iter(read_trace(directory, side))
    first = next(pictures, None)
    if first is None:
        return PictureUpdates((), (), side)
    count = first.get("update_count")
    if type(count) is not int or count < 0:
        raise ValueError(f"{side}: invalid first picture update count; use the updates clock")
    # Only the last consumed update is displayed on the first picture.
    # Skip unseen prefix lines without decoding their large object payloads.
    # The strict comparison gate still calls read_updates from index zero.
    start = max(0, count - 1)
    return PictureUpdates(chain((first,), pictures),
                          read_updates(directory / update_name, start_index=start),
                          side, initial_count=start)


def state_sources(native, clone):
    return (
        window_source(native, "native", "updates.jsonl"),
        window_source(clone, "clone", "clone-updates.jsonl"),
    )


def hex_byte(value):
    return f"{value:02X}"


def facing(value):
    return {0: "UP", 1: "RIGHT", 2: "DOWN", 3: "LEFT"}.get(value, hex_byte(value))


def text_open(value):
    return "OPEN" if value else "CLOSED"


def textbox_position(value):
    return ("0 TOP", "1 MID", "2 BTM", "3 LOW", "4 MENU", "5 MID", "6 HIGH")[value]


def room(value):
    group, number = value
    return f"{group:02X}:{number:02X}"


# Each entry fits one cell of a two-column, 160px-wide pane.
FIELDS_BY_ROW = (
    (("ROOM", ("group", "room"), room), ("FACE", ("facing",), facing)),
    (("X8.8", ("x_fixed",), lambda v: f"{v:04X}"), ("Y8.8", ("y_fixed",), lambda v: f"{v:04X}")),
    (("ANIM", ("link_anim_mode",), hex_byte), ("GFX", ("link_anim_graphic",), hex_byte)),
    (("TIMER", ("link_anim_counter",), hex_byte), ("TEXT", ("dialogue_open",), text_open)),
    (("HP/4", ("health_quarters",), str), ("MAX/4", ("max_health_quarters",), str)),
    (("RUPEES", ("rupees",), str), ("SWORD", ("sword_level",), str)),
    (("ITEM A", ("equipped_a",), hex_byte), ("ITEM B", ("equipped_b",), hex_byte)),
    (("BOX", ("dialogue_position",), textbox_position),),
    (("HUD", ("hud_mode",), lambda v: {"visible":"SHOW","hidden":"HIDE","absent":"OFF"}[v]), ("TICK", ("hud_updates_enabled",), lambda v: "ON" if v else "OFF")),
    (("DHP", ("hud_displayed_health",), str), ("MONEY", ("hud_displayed_money",), str)),
    (("KEYS", ("hud_key_count",), str), ("GLYPH", ("text_content",), lambda v: hashlib.sha256(bytes.fromhex(v)).hexdigest()[:6].upper())),
    (("RNG1", ("h_rng1",), hex_byte), ("RNG2", ("h_rng2",), hex_byte)),
)


def field_value(snapshot, keys):
    if snapshot is None:
        return None, None
    if len(keys) == 1 and keys[0].startswith("hud_"):
        value = (snapshot.get("hud") or {}).get(keys[0][4:])
        return ("hud", value) if value is not None else (None, None)
    if keys == ("text_content",):
        value = snapshot.get("text_content")
        return ("text", value) if value is not None else (None, None)
    if len(keys) == 1 and keys[0] in RNG_FIELDS:
        rng = snapshot.get("rng")
        return ("rng", rng[keys[0]]) if rng is not None else (None, None)
    state = snapshot["gameplay"]
    if state is not None:
        values = tuple(state[key] for key in keys)
        if keys == ("dialogue_position",) and values[0] is None:
            return None, None
        return ("gameplay", values if len(keys) > 1 else values[0])
    if keys in (("dialogue_open",), ("dialogue_position",)):
        value = snapshot.get("prologue_" + keys[0])
        if value is not None:
            return "prologue", value
    return None, None


def state_rows(left, right, aligned):
    """Return left/right cell labels and comparison status for each row."""
    for row in FIELDS_BY_ROW:
        cells = []
        for label, keys, formatter in row:
            a_mode, a_value = field_value(left, keys)
            b_mode, b_value = field_value(right, keys)
            if not aligned or a_mode is None or a_mode != b_mode:
                status = "unknown"
            else:
                status = "match" if a_value == b_value else "difference"
            cells.append((label, formatter(a_value) if a_mode else "--",
                          formatter(b_value) if b_mode else "--", status))
        yield cells


SLOT_ROWS = 3


def slot_rows(left, right, aligned, index):
    """Use exactly the same slot check as the validation gate."""
    if not aligned or left is None or right is None or "object_slots" not in left or "object_slots" not in right:
        for labels in (("MATCH", "DIFF"), ("N/A", "LIVE"), ("FIRST", "MISS")):
            yield [(label, "--", "--", "unknown") for label in labels]
        return
    summary = compare_slots(left, right, index)
    counts, active = summary["slots"], summary["active"]
    ok = counts["match"]
    diff = counts["difference"]
    unknown = counts["unknown"]
    yield [("MATCH", str(ok), str(ok), "match" if ok else "unknown"),
           ("DIFF", str(diff), str(diff), "difference" if diff else ("match" if not unknown else "unknown"))]
    yield [("N/A", str(unknown), str(unknown), "unknown" if unknown else "match"),
           ("LIVE", str(active["native"]), str(active["clone"]) if summary["occupancy_complete"] else "--",
            "unknown" if not summary["occupancy_complete"] else "match" if active["native"] == active["clone"] else "difference")]
    first = f"{summary['differences'][0]['address']:04X}" if diff else "--"
    field_count = str(sum(summary["unknown_fields"].values()))
    yield [("FIRST", first, first, "difference" if diff else "unknown"),
           ("MISS", field_count, field_count, "unknown" if summary["unknown_fields"] else "match")]
