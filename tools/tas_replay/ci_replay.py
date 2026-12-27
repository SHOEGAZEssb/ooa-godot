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
    """Report a candidate complete LCD prefix before the first failed update."""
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
    updates = 0
    for row in read_trace(out / "native", "native"):
        if row["update_count"] > first:
            break
        prefix, updates = row["frame"] + 1, row["update_count"]
    print(f"First failed native update: {first}. Candidate prefix: {prefix} LCD frames, "
          f"{updates} updates. Must be rerun before accepting a coverage floor.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game", choices=("ages", "seasons"), required=True)
    parser.add_argument("--frames", type=int, required=True)
    parser.add_argument("--updates", type=int, help="required for a regression gate; proposal may use observed count")
    for arg in ("rom", "core", "bios", "godot", "out", "native-cache"):
        parser.add_argument("--" + arg, type=Path, required=True)
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--baseline", type=Path)
    mode.add_argument("--propose-baseline", type=Path)
    args = parser.parse_args()
    if args.frames <= 0 or (args.baseline is not None and (args.updates is None or args.updates <= 0)):
        parser.error("CI needs a positive explicit LCD horizon and a pinned native update count for baseline checks")
    cmd = [sys.executable, str(TOOLS / "run.py"), "--game", args.game, "--frames", str(args.frames),
           "--state-only", "--coverage-mask", "--native-cache", str(args.native_cache)]
    for key in ("rom", "core", "bios", "godot", "out"):
        cmd += ["--" + key, str(getattr(args, key))]
    result = subprocess.run(cmd).returncode
    if args.updates is None:
        try:
            reference = json.loads((args.out / "native/native.meta.json").read_text(encoding="utf-8"))
            args.updates = reference["updates"]
        except (OSError, KeyError, ValueError):
            return 1
    gate = [sys.executable, str(TOOLS / "ci_gate.py"), "--out", str(args.out), "--game", args.game,
            "--frames", str(args.frames), "--updates", str(args.updates), "--runner-exit", str(result),
            "--bios", str(args.bios)]
    gate += (["--baseline", str(args.baseline)] if args.baseline is not None
             else ["--propose-baseline", str(args.propose_baseline)])
    checked = subprocess.run(gate).returncode
    if checked:
        suggested_prefix(args.out)
    return checked


if __name__ == "__main__":
    raise SystemExit(main())
