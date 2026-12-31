#!/usr/bin/env python3
"""Report independent gameplay and visual divergences in Oracle captures."""
import argparse
import gzip
import json
from itertools import zip_longest
from pathlib import Path
import zlib

from timeline import read_updates
from ui_state import HUD_FIELDS, ui_differences
from game_state import FIELDS, RNG_FIELDS, differences, rng_differences, validate_dialogue_position
from slot_state import SLOT_COUNT, FIELDS as SLOT_FIELDS, compare_slots, SlotComparisonCache

WIDTH, HEIGHT = 160, 144
FRAME_BYTES = WIDTH * HEIGHT * 3
SAMPLES_PER_LCD_PERIOD = 35112
RGB5 = bytes((value * 31 + 127) // 255 for value in range(256))


def read_trace(directory, name):
    with (directory / f"{name}.jsonl").open(encoding="utf-8") as trace:
        for index, line in enumerate(trace):
            row = json.loads(line)
            if row["frame"] != index:
                raise ValueError(f"{name}: expected frame {index}, got {row['frame']}")
            for key in ("held", "pressed"):
                if type(row[key]) is not int or not 0 <= row[key] <= 255:
                    raise ValueError(f"{name}: invalid {key} at frame {index}")
            yield row


def frame(stream, name, index):
    pixels = stream.read(FRAME_BYTES)
    if len(pixels) != FRAME_BYTES:
        raise ValueError(f"{name}: missing or partial RGB data at frame {index}")
    return pixels


def pixel_metrics(original, clone):
    count, min_x, min_y, max_x, max_y = 0, WIDTH, HEIGHT, -1, -1
    diff = bytearray(FRAME_BYTES)
    for i in range(0, FRAME_BYTES, 3):
        if original[i:i+3] != clone[i:i+3]:
            count += 1
            x, y = (i // 3) % WIDTH, (i // 3) // WIDTH
            min_x, min_y = min(min_x, x), min(min_y, y)
            max_x, max_y = max(max_x, x), max(max_y, y)
            diff[i:i+3] = bytes(abs(original[i+j] - clone[i+j]) for j in range(3))
    return count, [min_x, min_y, max_x, max_y] if count else None, diff


def png(path, pixels, width=WIDTH, height=HEIGHT):
    def chunk(tag, data):
        return (len(data).to_bytes(4, "big") + tag + data
                + zlib.crc32(tag + data).to_bytes(4, "big"))
    header = width.to_bytes(4, "big") + height.to_bytes(4, "big") + bytes((8, 2, 0, 0, 0))
    data = b"".join(b"\0" + pixels[i:i+width*3] for i in range(0, len(pixels), width*3))
    path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header)
                     + chunk(b"IDAT", zlib.compress(data)) + chunk(b"IEND", b""))


def write_comparison(out, original, clone, diff, prefix=""):
    png(out / f"{prefix}original.png", original)
    png(out / f"{prefix}clone.png", clone)
    png(out / f"{prefix}difference.png", diff)
    stride = WIDTH * 3
    panes = b"".join(original[i:i+stride] + clone[i:i+stride] + diff[i:i+stride]
                     for i in range(0, FRAME_BYTES, stride))
    png(out / f"{prefix}comparison.png", panes, width=WIDTH * 3)


def logical_comparison(original_dir, clone_dir, *, verify_state=False, verify_slots=None, clone_rows=None, coverage_sink=None):
    if verify_slots is None:
        verify_slots = verify_state
    result = {"native_updates": 0, "clone_updates": 0, "capcom_updates_compared": 0,
              "first_input_difference": None, "first_capcom_logic_difference": None}
    native = read_updates(original_dir / "updates.jsonl")
    clone = read_updates(clone_dir / "clone-updates.jsonl") if clone_rows is None else clone_rows
    if verify_state:
        result.update(gameplay_fields=FIELDS, gameplay_updates_compared=0,
                      gameplay_mismatch_updates=0, first_gameplay_difference=None,
                      prologue_updates_compared=0, first_prologue_difference=None,
                      first_difference_by_field={}, rng_fields=RNG_FIELDS,
                      rng_updates_compared=0, rng_mismatch_updates=0, first_rng_difference=None,
                      hud_fields=HUD_FIELDS, hud_updates_compared=0, hud_mismatch_updates=0,
                      first_hud_difference=None, text_content_updates_compared=0,
                      text_content_mismatch_updates=0, first_text_content_difference=None)
    if coverage_sink is not None and not verify_slots:
        raise ValueError("coverage masks require the strict object-slot comparison")
    slot_cache = SlotComparisonCache(capture_coverage=coverage_sink is not None) if verify_slots else None
    if verify_slots:
        result.update(object_slots_per_update=SLOT_COUNT, object_slot_fields=SLOT_FIELDS,
                      object_slot_raw_bytes_compared=False, object_slot_updates_compared=0,
                      object_slot_counts={"match": 0, "difference": 0, "unknown": 0},
                      object_slot_fields_compared=0, object_slot_unknown_fields={},
                      object_slot_occupancy_unavailable_updates=0,
                      first_object_slot_difference=None, first_object_slot_uncovered=None,
                      first_difference_by_slot={}, object_slot_mismatch_updates=0)
    previous_unknown = None
    repeated_unknown = 0

    def accumulate_unknown():
        if previous_unknown is None:
            return
        aggregate = result["object_slot_unknown_fields"]
        for field, count in previous_unknown.items():
            aggregate[field] = aggregate.get(field, 0) + count * repeated_unknown

    for index, (a, b) in enumerate(zip_longest(native, clone)):
        result["native_updates"] += a is not None
        result["clone_updates"] += b is not None
        if a is None or b is None or (a["held"], a["pressed"]) != (b["held"], b["pressed"]):
            if result["first_input_difference"] is None:
                result["first_input_difference"] = {"update": index, "native": a, "clone": b}
        if verify_slots and a is not None and b is not None:
            slots = compare_slots(a, b["state"], index, cache=slot_cache)
            if coverage_sink is not None:
                coverage_sink(index, slots["coverage_masks"])
            result["object_slot_updates_compared"] += 1
            result["object_slot_occupancy_unavailable_updates"] += not slots["occupancy_complete"]
            for status, count in slots["slots"].items():
                result["object_slot_counts"][status] += count
            result["object_slot_fields_compared"] += slots["fields_compared"]
            # Coverage frequently stays identical even as positions and counters
            # change. Sum the exact per-update counts in runs, not by resampling.
            unknown = slots["unknown_fields"]
            if previous_unknown == unknown:
                repeated_unknown += 1
            else:
                accumulate_unknown()
                previous_unknown, repeated_unknown = unknown, 1
            result["object_slot_mismatch_updates"] += bool(slots["differences"])
            for difference in slots["differences"]:
                address = f"{difference['address']:04X}"
                result["first_difference_by_slot"].setdefault(address, {
                    "update": index, "samples": a["samples"],
                    "room": {key: (a.get("gameplay") or {}).get(key) for key in ("group", "room")},
                    "clone_palette_timing": b["state"].get("palette_timing"), **difference})
            if slots["differences"] and result["first_object_slot_difference"] is None:
                result["first_object_slot_difference"] = {
                    "update": index, "samples": a["samples"], "slots": slots["differences"]}
            if slots["first_uncovered"] is not None and result["first_object_slot_uncovered"] is None:
                result["first_object_slot_uncovered"] = {
                    "update": index, "samples": a["samples"], **slots["first_uncovered"]}
        if verify_state and a is not None and b is not None:
            if "gameplay" not in a or "gameplay" not in b["state"]:
                raise ValueError(f"Gameplay snapshot missing at update {index}; record both captures again")
            for side, row in (("ROM", a), ("clone", b["state"])):
                key = "prologue_dialogue_open"
                if key not in row or not (row[key] is None or type(row[key]) is bool):
                    raise ValueError(f"{side}: missing or invalid {key} at update {index}; record both captures again")
                validate_dialogue_position(row, side, index, "prologue_")
            native_prologue = a["prologue_dialogue_open"]
            clone_prologue = b["state"]["prologue_dialogue_open"]
            result["prologue_updates_compared"] += native_prologue is not None and clone_prologue is not None
            prologue_delta = {field: {"native": a["prologue_" + field],
                                      "clone": b["state"]["prologue_" + field]}
                              for field in ("dialogue_open", "dialogue_position")
                              if a["prologue_" + field] != b["state"]["prologue_" + field]}
            if prologue_delta and result["first_prologue_difference"] is None:
                result["first_prologue_difference"] = {
                    "update": index, "samples": a["samples"], **prologue_delta}
            rng_delta = rng_differences(a, b["state"], index)
            result["rng_updates_compared"] += 1
            result["rng_mismatch_updates"] += bool(rng_delta)
            if rng_delta and result["first_rng_difference"] is None:
                result["first_rng_difference"] = {
                    "update": index, "samples": a["samples"], "fields": rng_delta}
            for field, values in rng_delta.items():
                result["first_difference_by_field"].setdefault(
                    field, {"update": index, "samples": a["samples"], **values})
            hud_delta, text_delta = ui_differences(a, b["state"], index)
            for name, changes in (("hud", hud_delta), ("text_content", text_delta)):
                result[name + "_updates_compared"] += 1
                result[name + "_mismatch_updates"] += bool(changes)
                first = "first_" + name + "_difference"
                if changes and result[first] is None:
                    result[first] = {"update": index, "samples": a["samples"], "fields": changes}
            original, port = a["gameplay"], b["state"]["gameplay"]
            delta = differences(original, port, index)
            result["gameplay_updates_compared"] += original is not None and port is not None
            result["gameplay_mismatch_updates"] += bool(delta)
            for field, values in delta.items():
                result["first_difference_by_field"].setdefault(
                    field, {"update": index, "samples": a["samples"], **values})
            if delta and result["first_gameplay_difference"] is None:
                result["first_gameplay_difference"] = {
                    "update": index, "samples": a["samples"], "fields": delta}
        if a is None or b is None or a["phase"] != "intro" or a["intro_stage"] != 1:
            continue
        result["capcom_updates_compared"] += 1
        state = b["state"]
        same = (state["frontend"] == "Capcom" and a["intro_state"] == state["frontend_state"]
                and (a["fade_mode"] == 0 or min(a["fade_offset"], 31) == state["white_fade_offset"])
                and (a["intro_state"] != 1 or a["capcom_timer"] == state["frontend_counter"]))
        if not same and result["first_capcom_logic_difference"] is None:
            result["first_capcom_logic_difference"] = {"update": index, "native": a, "clone": b}
    if verify_slots:
        accumulate_unknown()
        result["object_slot_coverage"] = (
            "incomplete" if result["object_slot_updates_compared"] != result["native_updates"]
            or result["native_updates"] != result["clone_updates"]
            or result["object_slot_counts"]["unknown"] or result["object_slot_unknown_fields"] else "complete")
    return result


def state_result(logic):
    if logic["native_updates"] != logic["clone_updates"]:
        return 2
    if any(logic[key] is not None for key in
           ("first_input_difference", "first_gameplay_difference", "first_prologue_difference", "first_rng_difference", "first_hud_difference", "first_text_content_difference")):
        return 1
    if logic.get("first_object_slot_difference") is not None:
        return 1
    if logic.get("object_slot_coverage") == "incomplete":
        return 2
    return 0 if logic["gameplay_updates_compared"] else 2


def compare(original_dir, clone_dir, out, clock="video", verify_capcom=False, *,
            gate="pixels", state_only=False, verify_slots=None, precomputed_logic=None):
    verify_state = gate == "state" and not verify_capcom
    if verify_slots is None:
        verify_slots = verify_state
    if verify_state and clock != "updates":
        raise ValueError("the game-state comparison needs the native update clock")
    if verify_slots and not verify_state:
        raise ValueError("the object slot gate requires logical state comparison")
    if state_only and not verify_state:
        raise ValueError("state-only capture requires the game-state criterion")
    out.mkdir(parents=True, exist_ok=False)
    results = {"clock": clock, "gate": "capcom" if verify_capcom else gate,
               "object_slot_gate": "required" if verify_slots else "not_compared",
               "compared_frames": 0, "native_frames": 0, "clone_frames": 0,
               "first_divergence": None, "first_rgb5_divergence": None, "first_rgb5_divergence_after_intro_return": None,
               "first_lcd_gap": None,
               "first_input_divergence": None, "first_input_projection_loss": None,
               "first_unpolled_lcd_off_frame": None, "lcd_off_frames": 0,
               "unpolled_frames": 0, "clone_held_frames": 0, "exact_pixel_frames": 0,
               "first_image_change": {"native": None, "clone": None},
               "capcom_display": {"compared_frames": 0, "observed_fade_out": False, "exited": False,
                                  "first_rgb5_difference": None}}
    metadata = original_dir / "native.meta.json"
    if metadata.is_file():
        results["reference"] = json.loads(metadata.read_text(encoding="utf-8"))
    if clock == "updates":
        results["logic"] = (logical_comparison(original_dir, clone_dir, verify_state=verify_state, verify_slots=verify_slots)
                            if precomputed_logic is None else precomputed_logic)
    if state_only:
        results["visual_capture"] = False
        (out / "report.json").write_text(json.dumps(results, indent=2) + "\n", encoding="utf-8")
        print(json.dumps(results))
        return state_result(results["logic"])
    last_samples = None
    first_image = {}
    with gzip.open(original_dir / "native.rgb.gz", "rb") as native, \
         gzip.open(clone_dir / "clone.rgb.gz", "rb") as clone:
        for index, (a, b) in enumerate(zip_longest(read_trace(original_dir, "native"),
                                                   read_trace(clone_dir, "clone"))):
            if a is not None:
                original = frame(native, "native", index)
                results["native_frames"] += 1
                first_image.setdefault("native", original)
                if results["first_image_change"]["native"] is None and original != first_image["native"]:
                    results["first_image_change"]["native"] = index
                if a.get("input_projection_loss") and results["first_input_projection_loss"] is None:
                    results["first_input_projection_loss"] = a
                if a.get("input_sampled") is False:
                    results["unpolled_frames"] += 1
                if a.get("lcdc", 0x80) & 0x80 == 0:
                    results["lcd_off_frames"] += 1
                    if a.get("input_sampled") is False and results["first_unpolled_lcd_off_frame"] is None:
                        results["first_unpolled_lcd_off_frame"] = {"frame": index, "native": a, "clone": b}
                samples = a.get("samples")
                if samples is not None and last_samples is not None:
                    elapsed = samples - last_samples
                    if elapsed <= 0:
                        raise ValueError(f"Native LCD timestamps did not increase at frame {index}")
                    # Distinguish a missing LCD interval from a small phase change.
                    if elapsed >= SAMPLES_PER_LCD_PERIOD * 1.5 and results["first_lcd_gap"] is None:
                        results["first_lcd_gap"] = {
                            "frame": index, "elapsed_samples": elapsed, "native": a}
                last_samples = samples
            if b is not None:
                port = frame(clone, "clone", index)
                results["clone_frames"] += 1
                first_image.setdefault("clone", port)
                if results["first_image_change"]["clone"] is None and port != first_image["clone"]:
                    results["first_image_change"]["clone"] = index
                if b.get("advanced") is False:
                    results["clone_held_frames"] += 1
            if a is None or b is None:
                if results["first_divergence"] is None:
                    results["first_divergence"] = {
                        "frame": index, "kind": "length", "native": a, "clone": b}
                continue
            results["compared_frames"] += 1
            # With the scheduler clock, LCD rows have no input of their own.
            # Compare the cumulative schedule here, and the actual masks in the logical trace.
            input_equal = (a["update_count"] == b["update_count"]) if clock == "updates" else (
                (a["held"], a["pressed"]) == (b["held"], b["pressed"]))
            if not input_equal and results["first_input_divergence"] is None:
                results["first_input_divergence"] = {"frame": index, "native": a, "clone": b}
            if original == port:
                results["exact_pixel_frames"] += 1
            capcom = results["capcom_display"]
            if a.get("intro_stage") != 1 and capcom["compared_frames"] > 0:
                capcom["exited"] = True
            in_capcom = (a.get("intro_stage") == 1 and a.get("lcdc", 0x80) & 0x80
                         and not capcom["exited"])
            if in_capcom:
                capcom["compared_frames"] += 1
                capcom["observed_fade_out"] |= a.get("intro_state") == 2
            first_rgb5 = results["first_rgb5_divergence"]
            after_intro_return = (first_rgb5 is not None
                                  and first_rgb5["native"].get("intro_in_flight") is True
                                  and a.get("intro_in_flight") is False
                                  and a.get("last_intro_return_sample") is not None
                                  and a["last_intro_return_sample"] >= first_rgb5["native"]["samples"]
                                  and a.get("lcdc", 0x80) & 0x80
                                  and results["first_rgb5_divergence_after_intro_return"] is None)
            need_rgb5 = (first_rgb5 is None or after_intro_return
                         or (in_capcom and capcom["first_rgb5_difference"] is None))
            if need_rgb5 and original != port:
                native_rgb5, clone_rgb5 = original.translate(RGB5), port.translate(RGB5)
                if native_rgb5 != clone_rgb5:
                    if in_capcom and capcom["first_rgb5_difference"] is None:
                        capcom["first_rgb5_difference"] = {"frame": index, "native": a, "clone": b}
                    if first_rgb5 is None or after_intro_return:
                        key, prefix = ("first_rgb5_divergence_after_intro_return", "post-return-rgb5-") \
                            if after_intro_return else ("first_rgb5_divergence", "rgb5-")
                        count, box, diff = pixel_metrics(native_rgb5, clone_rgb5)
                        results[key] = {"frame": index, "different_pixels": count, "pixel_bounds": box,
                                        "native": a, "clone": b}
                        # Scale the five-bit channel difference for the PNG's eight-bit display.
                        visible_diff = bytes((value * 255 + 15) // 31 for value in diff)
                        write_comparison(out, original, port, visible_diff, prefix=prefix)
            if results["first_divergence"] is not None:
                continue
            if input_equal and original == port:
                continue
            count, box, diff = pixel_metrics(original, port)
            results["first_divergence"] = {
                "frame": index, "kind": "pixels" if input_equal else "input",
                "different_pixels": count, "pixel_bounds": box, "native": a, "clone": b}
            write_comparison(out, original, port, diff)
        if native.read(1) or clone.read(1):
            raise ValueError("RGB capture contains data not represented in its frame trace")
    if results["compared_frames"] == 0:
        raise ValueError("No common frames were captured")
    report = out / "report.json"
    report.write_text(json.dumps(results, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(results))
    if verify_capcom:
        if clock != "updates":
            raise ValueError("the Capcom regression needs the native update clock")
        capcom = results["capcom_display"]
        logic = results["logic"]
        return int(not capcom["observed_fade_out"] or not capcom["exited"]
                   or capcom["first_rgb5_difference"] is not None
                   or logic["first_capcom_logic_difference"] is not None
                   or logic["first_input_difference"] is not None
                   or results["first_input_divergence"] is not None)
    if clock != "updates" and results["first_input_projection_loss"] is not None:
        return 2
    logic = results.get("logic", {})
    if verify_state:
        if results["native_frames"] != results["clone_frames"]:
            return 2
        if results["first_input_divergence"] is not None:
            return 1
        return state_result(logic)
    return int(results["first_divergence"] is not None or
               logic.get("first_input_difference") is not None or
               logic.get("first_capcom_logic_difference") is not None)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("original", type=Path)
    parser.add_argument("clone", type=Path)
    parser.add_argument("out", type=Path)
    parser.add_argument("--clock", choices=("video", "polled", "updates"), default="updates")
    parser.add_argument("--compare", choices=("state", "pixels"), default="state", help="pass/fail criterion")
    parser.add_argument("--state-only", action="store_true", help="compare update traces without RGB captures")
    parser.add_argument("--verify-capcom", action="store_true", help="gate on the complete Capcom logo in RGB5")
    parser.add_argument("--gameplay-only", action="store_true",
                        help="diagnostic legacy state comparison without the required object-slot gate")
    args = parser.parse_args()
    try:
        return compare(args.original, args.clone, args.out, args.clock, args.verify_capcom,
                       gate=args.compare, state_only=args.state_only,
                       verify_slots=args.compare == "state" and not args.verify_capcom and not args.gameplay_only)
    except (OSError, EOFError, ValueError, KeyError) as error:
        parser.exit(2, f"TAS capture error: {error}\n")


if __name__ == "__main__":
    raise SystemExit(main())
