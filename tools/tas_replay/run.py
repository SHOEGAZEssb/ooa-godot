#!/usr/bin/env python3
"""Capture one console-verified movie, replay it in Godot, and compare the frames."""
import argparse
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile

from compare import read_trace
from timeline import Timeline, read_updates, write_capture_plan

TOOLS = Path(__file__).resolve().parent
PROJECT = TOOLS.parents[1]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game", choices=("ages", "seasons"), required=True)
    parser.add_argument("--rom", type=Path, required=True)
    parser.add_argument("--movie", type=Path, required=True)
    parser.add_argument("--core", type=Path, required=True)
    bios = parser.add_mutually_exclusive_group(required=True)
    bios.add_argument("--bios", type=Path)
    bios.add_argument("--experimental-no-bios", action="store_true")
    parser.add_argument("--godot", required=True, help="Godot .NET executable")
    parser.add_argument("--frames", type=int, default=1800, help="0 captures through the end of the movie log")
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--clock", choices=("updates", "video", "polled"), default="updates",
                        help="updates uses the ROM scheduler; video and polled are diagnostic alternatives")
    parser.add_argument("--verify-capcom", action="store_true", help="gate on the complete Capcom screen in RGB5")
    parser.add_argument("--compare", choices=("state", "pixels"), default="state", help="pass/fail criterion")
    parser.add_argument("--state-only", action="store_true", help="run headless without capturing video")
    parser.add_argument("--xvfb", action="store_true", help="Render on a virtual X11 display")
    args = parser.parse_args()
    if args.verify_capcom and args.clock != "updates":
        parser.error("--verify-capcom requires --clock updates")
    if args.compare == "state" and args.clock != "updates":
        parser.error("--compare state requires --clock updates; use --compare pixels for display-clock diagnostics")
    if args.state_only and (args.compare != "state" or args.verify_capcom or args.xvfb):
        parser.error("--state-only requires the state criterion without --verify-capcom or --xvfb")
    if args.frames < 0:
        parser.error("--frames cannot be negative")
    out = args.out.resolve()
    try:
        out.mkdir(parents=True, exist_ok=False)
        native = out / "native"
        clone = out / "clone"
        profile = (["--bios", str(args.bios.resolve())] if args.bios else ["--experimental-no-bios"])
        trace_clock = ["--trace-updates"] if args.clock == "updates" else []
        state_only = ["--state-only"] if args.state_only else []
        subprocess.run([sys.executable, str(TOOLS / "native.py"),
                        "--game", args.game, "--rom", str(args.rom.resolve()),
                        "--movie", str(args.movie.resolve()), "--core", str(args.core.resolve()),
                        "--out", str(native), "--frames", str(args.frames), *profile, *trace_clock, *state_only], check=True)

        frames = json.loads((native / "native.meta.json").read_text(encoding="utf-8"))["frames"]
        inputs = native / "inputs.tsv"
        if args.clock == "updates":
            inputs = out / "update-inputs.tsv"
            with inputs.open("w", encoding="ascii") as output:
                write_capture_plan(read_trace(native, "native"), Timeline(read_updates(native / "updates.jsonl")), output)
        elif args.clock == "polled":
            inputs = out / "polled-inputs.tsv"
            with (native / "native.jsonl").open(encoding="utf-8") as trace, inputs.open("w", encoding="ascii") as output:
                for line in trace:
                    row = json.loads(line)
                    advance = row["frame"] == 0 or row["input_sampled"]
                    output.write(f"{row['held']}\t{row['pressed']}\t{int(advance)}\n")

        # The opt-in capture also uses in-memory save slots. Isolating user://
        # keeps user settings, debug saves and imported content out of the run.
        with tempfile.TemporaryDirectory(prefix="ooa-tas-user-") as home:
            env = dict(os.environ, XDG_DATA_HOME=home, XDG_CONFIG_HOME=home, XDG_CACHE_HOME=home,
                       APPDATA=home, LOCALAPPDATA=home)
            godot = (["xvfb-run", "-a"] if args.xvfb else []) + [
                args.godot, "--path", str(PROJECT), "--rendering-method", "gl_compatibility",
                "--resolution", "160x144", "--disable-vsync", "--audio-driver", "Dummy",
                "--", f"--game={args.game}", f"--tas-input={inputs}",
                f"--tas-output={clone}"]
            if args.state_only:
                godot[1:1] = ["--headless", "--fixed-fps", "60", "--disable-render-loop"]
                godot.append("--tas-state-only")
            with (out / "godot.log").open("w", encoding="utf-8") as log:
                result = subprocess.run(godot, env=env, stdout=log, stderr=subprocess.STDOUT,
                                        timeout=max(120, frames // 8))
        if result.returncode:
            print(f"Godot stopped before completion; see {out / 'godot.log'}.", file=sys.stderr)
        expected = "clone-updates.jsonl" if args.state_only else "clone.jsonl"
        if not (clone / expected).is_file():
            raise ValueError(f"Godot did not create a capture; see {out / 'godot.log'}")
        compared = subprocess.run([sys.executable, str(TOOLS / "compare.py"), str(native), str(clone),
                                  str(out / "diff"), "--clock", args.clock, "--compare", args.compare, *state_only,
                                  *(["--verify-capcom"] if args.verify_capcom else [])])
        return 2 if result.returncode else compared.returncode
    except (OSError, ValueError, KeyError, subprocess.SubprocessError) as error:
        parser.exit(2, f"TAS run did not complete: {error}. See {out / 'godot.log'} if created.\n")


if __name__ == "__main__":
    raise SystemExit(main())
