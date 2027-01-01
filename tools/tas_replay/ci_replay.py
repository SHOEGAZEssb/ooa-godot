#!/usr/bin/env python3
"""Run the trusted CI capture and gate; proposal mode is only for initial baseline collection."""
import argparse
import json
from pathlib import Path
import subprocess
import sys

from run import TOOLS
from compare import read_trace


def suggested_prefix(out):
    """Report the candidate native prefix before the first failed update."""
    report_path = out / "diff/report.json"
    if not report_path.is_file():
        return
    report = json.loads(report_path.read_text(encoding="utf-8"))
    logic = report.get("logic", {})
    failures = [value["update"] for key, value in logic.items()
                if key.startswith("first_") and key.endswith("_difference")
                and isinstance(value, dict) and type(value.get("update")) is int
                and key != "first_capcom_logic_difference"]
    if not failures:
        return
    first = min(failures)
    prefix = 0
    for row in read_trace(out / "native", "native"):
        if row["update_count"] > first:
            break
        prefix = row["frame"] + 1
    print(f"First failed native update: {first}. Candidate prefix: {first} updates "
          f"({prefix} LCD frames). Must be rerun before accepting a coverage floor.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game", choices=("ages", "seasons"), required=True)
    parser.add_argument("--updates", type=int, required=True, help="native logical update count")
    for arg in ("rom", "core", "bios", "godot", "out", "native-cache"):
        parser.add_argument("--" + arg, type=Path, required=True)
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--baseline", type=Path)
    mode.add_argument("--propose-baseline", type=Path)
    args = parser.parse_args()
    if args.updates <= 0:
        parser.error("CI needs a positive native logical update count")
    cmd = [sys.executable, str(TOOLS / "run.py"), "--game", args.game, "--updates", str(args.updates),
           "--state-only", "--coverage-mask", "--native-cache", str(args.native_cache)]
    if args.baseline is not None:
        # The strict CI gate uploads only the report and known-field mask.
        # Full raw diagnostics remain the default for local capture and proposals.
        cmd.append("--projection-only-slots")
    for key in ("rom", "core", "bios", "godot", "out"):
        cmd += ["--" + key, str(getattr(args, key))]
    result = subprocess.run(cmd).returncode
    gate = [sys.executable, str(TOOLS / "ci_gate.py"), "--out", str(args.out), "--game", args.game,
            "--updates", str(args.updates), "--runner-exit", str(result),
            "--bios", str(args.bios)]
    gate += (["--baseline", str(args.baseline)] if args.baseline is not None
             else ["--propose-baseline", str(args.propose_baseline)])
    checked = subprocess.run(gate).returncode
    if checked:
        suggested_prefix(args.out)
    return checked


if __name__ == "__main__":
    raise SystemExit(main())
