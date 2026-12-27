#!/usr/bin/env python3
"""CI regression gate for a complete state-only capture with an explicit coverage floor."""
import argparse
import json
from pathlib import Path
import shutil
import sys

from compare import state_result
from coverage_mask import check_masks
from native import ROM_HASHES, read_movie
from native_cache import digest
from run import bundled_movie
from slot_state import SLOT_COUNT, FIELDS


DIFFERENCES = ("first_input_difference", "first_gameplay_difference", "first_prologue_difference",
               "first_rng_difference", "first_hud_difference", "first_text_content_difference",
               "first_object_slot_difference")
COUNTS = ("native_updates", "clone_updates", "rng_updates_compared", "hud_updates_compared",
          "text_content_updates_compared", "object_slot_updates_compared")
MISMATCH_COUNTS = ("gameplay_mismatch_updates", "rng_mismatch_updates", "hud_mismatch_updates",
                   "text_content_mismatch_updates", "object_slot_mismatch_updates")


def complete_report(report, game, updates, runner_exit):
    if (report.get("clock") != "updates" or report.get("gate") != "state"
            or report.get("object_slot_gate") != "required" or report.get("visual_capture") is not False
            or report.get("capture_complete", True) is not True):
        raise ValueError("not a completed strict headless state report")
    ref = report["reference"]
    if (ref["game"] != game or type(ref["frames"]) is not int or ref["frames"] <= 0
            or type(ref["updates"]) is not int or ref["updates"] != updates
            or type(ref["last_painted_update_count"]) is not int
            or not 0 <= ref["last_painted_update_count"] <= updates or ref["whole_log"] is not False
            or ref["boot"] != "game-boy-player-agb-bios"
            or ref["rom_sha256"] not in ROM_HASHES[game]
            or ref["movie_sha256"] != read_movie(bundled_movie(game))[1]):
        raise ValueError("native reference does not match the requested ROM/movie/update horizon")
    logic = report["logic"]
    if any(type(logic[key]) is not int or logic[key] != updates for key in COUNTS):
        raise ValueError("native or clone update/comparison coverage is incomplete")
    if any(logic[key] is not None for key in DIFFERENCES) or any(logic[key] != 0 for key in MISMATCH_COUNTS):
        first = next((key for key in DIFFERENCES if logic[key] is not None), None)
        raise ValueError(f"TAS state mismatch: {first or 'nonzero mismatch count'}")
    slots = logic["object_slot_counts"]
    if (logic["object_slots_per_update"] != SLOT_COUNT or tuple(logic["object_slot_fields"]) != FIELDS
            or set(slots) != {"match", "difference", "unknown"}
            or any(type(value) is not int or value < 0 for value in slots.values())
            or sum(slots.values()) != updates * SLOT_COUNT or slots["difference"] != 0
            or not logic["object_slot_fields_compared"] or not logic["gameplay_updates_compared"]):
        raise ValueError("object slots or gameplay comparison are incomplete or not representative")
    strict = state_result(logic)
    if runner_exit != strict or strict not in (0, 2):
        raise ValueError(f"strict runner exit {runner_exit} is inconsistent with complete comparison ({strict})")
    if strict == 2 and logic["object_slot_coverage"] != "incomplete":
        raise ValueError("strict incomplete result is not solely known slot coverage")
    return ref, logic


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--game", choices=ROM_HASHES, required=True)
    parser.add_argument("--updates", type=int, required=True)
    parser.add_argument("--runner-exit", type=int, required=True)
    parser.add_argument("--bios", type=Path, required=True)
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--baseline", type=Path, help="reviewed coverage floor")
    mode.add_argument("--propose-baseline", type=Path, help="write a proposed baseline, not a regression pass")
    args = parser.parse_args()
    try:
        report = json.loads((args.out / "diff/report.json").read_text(encoding="utf-8"))
        reference, logic = complete_report(report, args.game, args.updates, args.runner_exit)
        path = args.out / "coverage.mask.gz"
        occupancy, payload = check_masks(path, args.baseline, reference=reference, bios_sha256=digest(args.bios),
                                         plan_sha256=digest(args.out / "update-inputs.tsv"))
        expected_occupancy = args.updates * SLOT_COUNT - logic["object_slot_unknown_fields"].get("occupied", 0)
        if occupancy != expected_occupancy or payload != logic["object_slot_fields_compared"]:
            raise ValueError("coverage masks disagree with strict comparison totals")
        unknown = logic["object_slot_counts"]["unknown"]
        if args.propose_baseline:
            with args.propose_baseline.open("xb") as target, path.open("rb") as source:
                shutil.copyfileobj(source, target)
            print(f"BASELINE PROPOSAL (not a regression pass): {args.game}, {reference['frames']} LCD frames, "
                  f"{args.updates} updates; {unknown} unknown slot observations.")
        else:
            print(f"TAS REGRESSION PASS: {args.game}, {reference['frames']} LCD frames, {args.updates} updates; "
                  f"zero compared mismatches; no baseline coverage lost; {unknown} unknown slot observations. "
                  "This is not a full native-state equivalence certificate.")
        return 0
    except (OSError, EOFError, ValueError, KeyError, TypeError) as error:
        print(f"TAS CI gate failed: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
