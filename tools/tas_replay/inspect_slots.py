#!/usr/bin/env python3
"""Compare original and clone object slots without modifying either capture."""

import argparse
import json
from itertools import islice
from pathlib import Path

from timeline import read_updates
from slot_state import FIELDS, SEED_ORIGIN_FIELD, decode_native_fields, slot_field_statuses
from view_state import state_sources


def hex_address(value):
    return value if type(value) is int else int(str(value).lstrip("$"), 16)


def slot_rows(data):
    def rows(pool, group):
        entries = group.items() if isinstance(group, dict) else enumerate(group)
        for key, slot in entries:
            if not isinstance(slot, dict):
                raise ValueError(f"{pool}: expected an object slot record")
            yield slot.get("pool", pool), hex_address(slot.get("address", key)), {
                k: v for k, v in slot.items() if k not in {"address", "pool", "slot"}
            }

    if isinstance(data, list):
        yield from rows("unknown", data)
    elif isinstance(data, dict):
        for key, group in data.items():
            try:
                address = hex_address(key)
            except ValueError:
                yield from rows(key, group)
            else:
                yield from rows("unknown", {address: group})
    else:
        raise ValueError("object_slots must be an inventory, not a scalar")


def flatten(value, prefix=""):
    if isinstance(value, dict):
        for key, child in value.items():
            yield from flatten(child, f"{prefix}.{key}" if prefix else key)
    elif isinstance(value, list):
        for i, child in enumerate(value):
            yield from flatten(child, f"{prefix}[{i:02X}]")
    else:
        yield prefix, value


def slot_data(snapshot):
    return snapshot is not None and snapshot.get("object_slots") is not None


def inventory(snapshot, side):
    if not slot_data(snapshot):
        return {}
    slots = {}
    for pool, address, fields in slot_rows(snapshot["object_slots"]):
        if address in slots:
            raise ValueError(f"{side}: duplicate object slot at 0x{address:04X}")
        raw = fields.pop("raw", None)
        if raw is not None:
            if not isinstance(raw, str) or len(raw) != 128:
                raise ValueError(f"{side}: expected 64 raw bytes at 0x{address:04X}")
            raw_bytes = bytes.fromhex(raw)
            if side == "native" and fields.get("occupied") is False and fields.get("fields") == {}:
                fields["fields"] = decode_native_fields(raw_bytes, address)
            fields["raw"] = list(raw_bytes)
        slots[address] = pool, dict(flatten(fields))
    return slots


def compare_slots(native, clone, aligned=True):
    if not slot_data(native) and not slot_data(clone):
        raise ValueError("neither side captured object_slots at this update")
    left, right = inventory(native, "native"), inventory(clone, "clone")
    for address in sorted(left.keys() | right.keys()):
        lpool, a = left.get(address, (None, {}))
        rpool, b = right.get(address, (None, {}))
        # A standalone inventory may be partial, unlike the validated
        # strict capture. Missing native values are unavailable even if
        # the clone published them. Project canonical field observations
        # into the same comparator the strict gate and video use.
        def slot(values):
            occupied = values.get("occupied")
            return {"address": address, "occupied": occupied, "owner": values.get("owner"),
                    "fields": {field: values.get("fields." + field) for field in FIELDS}} \
                if type(occupied) is bool else None

        original, candidate = slot(a), slot(b)
        if original is not None and candidate is not None:
            for key in FIELDS:
                if original["fields"][key] is None:
                    candidate["fields"].pop(key, None)
            # The semantic seed identity is only available when the
            # original seed really has a known numeric ID.
            if type(original["fields"]["id"]) is not int:
                candidate["fields"].pop(SEED_ORIGIN_FIELD, None)
        _, statuses = slot_field_statuses(original, candidate, aligned)
        fields = {}
        for key in sorted(a.keys() | b.keys()):
            x, y = a.get(key), b.get(key)
            field = key.removeprefix("fields.") if key.startswith("fields.") else key if key == "occupied" else None
            # Owners, raw bytes and non-gate aliases remain inspectable
            # but are never scored as native live field comparisons.
            status = statuses.get(field, "unknown")
            fields[key] = {"native": x, "clone": y, "status": status}
        yield {"address": f"{address:04X}", "pool": lpool or rpool,
               "native_present": address in left, "clone_present": address in right, "fields": fields}


def read_update(directory, name, index):
    with_updates = read_updates(directory / name)
    try:
        row = next(islice(with_updates, index, index + 1), None)
    finally:
        with_updates.close()
    if row is None:
        raise ValueError(f"{directory / name}: missing update {index}")
    return row


def at_frame(native, clone, frame):
    left, right = state_sources(native, clone)
    for index in range(frame + 1):
        a, b = left.next(index), right.next(index)
    return (a[0] - 1, a[1]), (b[0] - 1, b[1])


def readable(value):
    if value is None:
        return "?"
    if type(value) is int:
        return f"0x{value:02X}" if value >= 0 else str(value)
    return str(value)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("native_dir", type=Path)
    parser.add_argument("clone_dir", type=Path)
    index = parser.add_mutually_exclusive_group(required=True)
    index.add_argument("--update", type=int, help="zero-based logical update index")
    index.add_argument("--frame", type=int, help="zero-based display frame; uses the viewer's update mapping")
    parser.add_argument("--address", type=hex_address, help="one physical slot address in hex")
    parser.add_argument("--differences-only", action="store_true", help="show only comparable unequal fields")
    parser.add_argument("--raw", action="store_true", help="show decoded raw bytes in text output")
    parser.add_argument("--json", action="store_true", help="emit structured JSON")
    args = parser.parse_args()
    if (args.update if args.update is not None else args.frame) < 0:
        parser.error("indices must be nonnegative")
    try:
        if args.frame is not None:
            (li, left), (ri, right) = at_frame(args.native_dir, args.clone_dir, args.frame)
        else:
            li = ri = args.update
            left = read_update(args.native_dir, "updates.jsonl", li)
            right = read_update(args.clone_dir, "clone-updates.jsonl", ri)["state"]
        slots = list(compare_slots(left, right, li == ri))
        rng = {"native": (left or {}).get("rng"), "clone": (right or {}).get("rng")}
        available = {"native": slot_data(left), "clone": slot_data(right)}
        if args.address is not None:
            slots = [slot for slot in slots if int(slot["address"], 16) == args.address]
            if not slots:
                raise ValueError(f"no slot record for 0x{args.address:04X}")
        totals = {status: sum(field["status"] == status for slot in slots for field in slot["fields"].values())
                  for status in ("match", "difference", "unknown")}
        if args.differences_only:
            for slot in slots:
                slot["fields"] = {key: field for key, field in slot["fields"].items()
                                  if field["status"] == "difference"}
            slots = [slot for slot in slots if slot["fields"]]
    except (OSError, KeyError, TypeError, ValueError) as error:
        parser.exit(1, f"error: {error}\n")
    if args.json:
        print(json.dumps({"frame": args.frame, "native_update": li, "clone_update": ri,
                          "aligned": li == ri, "available": available, "counts": totals, "rng": rng, "slots": slots}, indent=2))
    else:
        alignment = "" if li == ri else " (unaligned; fields not compared)"
        print(f"Native update {li}, clone update {ri}{alignment}: "
              + ", ".join(f"{n} {status}" for status, n in totals.items()))
        for side, present in available.items():
            if not present:
                print(f"{side}: no object-slot snapshot at this update")
        if rng["native"] is not None or rng["clone"] is not None:
            print(f"RNG native={rng['native']} clone={rng['clone']}")
        for slot in slots:
            fields = ", ".join(
                f"{key}={readable(field['native'])}/{readable(field['clone'])}"
                + (" !" if field["status"] == "difference" else "")
                for key, field in slot["fields"].items()
                if (args.raw or not key.startswith("raw[") or field["status"] == "difference")
                and (args.address is not None or field["status"] == "difference"
                     or key in {"occupied", "owner", "fields.id", "fields.state", "fields.subid"}
                     or args.raw and key.startswith("raw[")))
            print(f"0x{slot['address']} {slot['pool']}: {fields or '(no recorded fields)'}")


if __name__ == "__main__":
    main()
