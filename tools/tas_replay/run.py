#!/usr/bin/env python3
"""Capture one console-verified movie, replay it in Godot, and compare the frames."""
import argparse
import json
from itertools import islice
import os
import shutil
from pathlib import Path
import subprocess
import sys
import tempfile

from compare import read_trace
import native_cache
from timeline import Timeline, read_updates, write_capture_plan, update_trace_exists

TOOLS = Path(__file__).resolve().parent
PROJECT = TOOLS.parents[1]
# Matches TasReplayCapture.InputAdmissionMismatchExitCode.
INPUT_ADMISSION_MISMATCH_EXIT = 3


def write_input_admission_report(out, clock, gate, reference):
    """Report a refused planned update without treating a partial capture as complete."""
    path = out / "clone" / "input-admission-mismatch.json"
    mismatch = json.loads(path.read_text(encoding="utf-8"))
    index = mismatch["update"]
    if (mismatch["reason"] != "object_pass_suspended" or type(index) is not int or index < 0
            or type(mismatch["plan_line"]) is not int or mismatch["plan_line"] < 1
            or any(type(mismatch[key]) is not int or not 0 <= mismatch[key] <= 255
                   for key in ("held", "pressed"))):
        raise ValueError(f"{path.name}: invalid input admission mismatch")
    if clock == "updates":
        native = next(islice(read_updates(out / "native" / "updates.jsonl"), index, None), None)
        if native is None or any(native[key] != mismatch[key] for key in ("held", "pressed")):
            raise ValueError(f"{path.name}: rejected input does not match native update {index}")
        mismatch["samples"] = native["samples"]
    report = {
        "clock": clock, "gate": gate, "status": "timing_mismatch", "capture_complete": False,
        "reference": reference, "logic": {"first_input_admission_difference": mismatch},
    }
    diff = out / "diff"
    diff.mkdir()
    (diff / "report.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(report))
    return 1



def playback_command(out, args):
    """The same captures and comparison clock feed the optional local viewer."""
    command = [sys.executable, str(TOOLS / "view.py"), str(out / "native"),
               str(out / "clone"), "--play", "--trim-to-shorter", "--ffplay", args.ffplay,
               "--start-frame", str(args.play_from_frame)]
    if args.clock != "updates":
        command.append("--pixels-only")
    elif not args.play_slots:
        command.append("--summary-only")
    if args.play_scale is not None:
        command.extend(("--scale", str(args.play_scale)))
    return command


def finish_run(out, args, validation_status):
    if not args.play or validation_status not in (0, 1):
        return validation_status
    # An admission mismatch still has a useful visual prefix. Preserve the
    # original validation report and exit code rather than claiming success.
    if not all((out / side / f"{side}.rgb.gz").is_file() for side in ("native", "clone")):
        print("Playback unavailable: the run produced no paired RGB captures.", file=sys.stderr)
        return 2
    print("Opening local side-by-side replay (Space pause, S step, Q quit).", file=sys.stderr)
    result = subprocess.run(playback_command(out, args))
    return validation_status if result.returncode == 0 else 2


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
    parser.add_argument("--object-slots", action="store_true", help="also capture object slots for non-state diagnostic runs")
    parser.add_argument("--gameplay-only", action="store_true", help="diagnostic legacy comparison without the object slot gate")
    parser.add_argument("--native-cache", type=Path, help="reuse an exact, verified native state reference; always replay the clone")
    parser.add_argument("--xvfb", action="store_true", help="Render on a virtual X11 display")
    parser.add_argument("--play", action="store_true", help="open the captured ROM and clone at normal speed after validation")
    parser.add_argument("--ffplay", default="ffplay", help="FFplay executable for --play")
    parser.add_argument("--play-slots", action="store_true", help="include all 64 physical slot tables in local playback")
    parser.add_argument("--play-from-frame", type=int, default=0, help="begin playback at the given captured comparison frame")
    parser.add_argument("--play-scale", type=int, choices=range(1, 7), help="integer playback display scale")
    args = parser.parse_args()
    capture_slots = args.object_slots or (args.compare == "state" and not args.verify_capcom and not args.gameplay_only)
    if capture_slots and args.clock != "updates":
        parser.error("--object-slots requires --clock updates")
    if args.verify_capcom and args.clock != "updates":
        parser.error("--verify-capcom requires --clock updates")
    if args.compare == "state" and args.clock != "updates":
        parser.error("--compare state requires --clock updates; use --compare pixels for display-clock diagnostics")
    if args.state_only and (args.compare != "state" or args.verify_capcom or args.xvfb):
        parser.error("--state-only requires the state criterion without --verify-capcom or --xvfb")
    if args.native_cache and (not args.state_only or args.clock != "updates" or args.gameplay_only or not args.bios):
        parser.error("--native-cache requires --state-only, --clock updates, the required object-slot gate and --bios")
    if args.frames < 0:
        parser.error("--frames cannot be negative")
    if args.play_from_frame < 0:
        parser.error("--play-from-frame cannot be negative")
    if args.play and args.state_only:
        parser.error("--play requires RGB capture; omit --state-only")
    if not args.play and (args.play_slots or args.play_from_frame or args.play_scale is not None):
        parser.error("--play-slots, --play-from-frame and --play-scale require --play")
    if args.play_slots and not capture_slots:
        parser.error("--play-slots requires the object slot capture")
    if args.play and shutil.which(args.ffplay) is None:
        parser.error("--play requires FFplay on PATH or an explicit --ffplay executable")
    out = args.out.resolve()
    try:
        out.mkdir(parents=True, exist_ok=False)
        native = out / "native"
        clone = out / "clone"
        profile = (["--bios", str(args.bios.resolve())] if args.bios else ["--experimental-no-bios"])
        trace_clock = ["--trace-updates"] if args.clock == "updates" else []
        state_only = ["--state-only"] if args.state_only else []
        object_slots = ["--object-slots"] if capture_slots else []
        cache = args.native_cache.resolve() if args.native_cache else None
        identity = native_cache.identity(args, TOOLS) if cache else None
        cached = bool(cache and native_cache.restore(cache, identity, out))
        if cached:
            print("Reusing verified native state reference", file=sys.stderr)
        else:
            subprocess.run([sys.executable, str(TOOLS / "native.py"),
                            "--game", args.game, "--rom", str(args.rom.resolve()),
                            "--movie", str(args.movie.resolve()), "--core", str(args.core.resolve()),
                            "--out", str(native), "--frames", str(args.frames), *profile, *trace_clock, *state_only, *object_slots], check=True)

        reference = json.loads((native / "native.meta.json").read_text(encoding="utf-8"))
        frames = reference["frames"]
        inputs = native / "inputs.tsv"
        if args.clock == "updates":
            inputs = out / "update-inputs.tsv"
            if not cached:
                with inputs.open("w", encoding="ascii") as output:
                    write_capture_plan(read_trace(native, "native"), Timeline(read_updates(native / "updates.jsonl")), output)
                if cache:
                    if native_cache.identity(args, TOOLS) != identity:
                        raise ValueError("native reference inputs or capture tools changed while capturing")
                    native_cache.publish(cache, identity, out)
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
            if capture_slots:
                godot.append("--tas-object-slots")
            if args.state_only:
                godot[1:1] = ["--headless", "--fixed-fps", "60", "--disable-render-loop"]
                godot.append("--tas-state-only")
            with (out / "godot.log").open("w", encoding="utf-8") as log:
                result = subprocess.run(godot, env=env, stdout=log, stderr=subprocess.STDOUT,
                                        timeout=max(120, frames // 8))
        if result.returncode == INPUT_ADMISSION_MISMATCH_EXIT:
            status = write_input_admission_report(out, args.clock,
                                                  "capcom" if args.verify_capcom else args.compare, reference)
            return finish_run(out, args, status)
        if result.returncode:
            print(f"Godot stopped before completion; see {out / 'godot.log'}.", file=sys.stderr)
            return 2
        expected = "clone-updates.jsonl" if args.state_only else "clone.jsonl"
        if not update_trace_exists(clone / expected):
            raise ValueError(f"Godot did not create a capture; see {out / 'godot.log'}")
        compared = subprocess.run([sys.executable, str(TOOLS / "compare.py"), str(native), str(clone),
                                  str(out / "diff"), "--clock", args.clock, "--compare", args.compare, *state_only,
                                  *(["--verify-capcom"] if args.verify_capcom else []),
                                  *(["--gameplay-only"] if args.gameplay_only else [])])
        return finish_run(out, args, compared.returncode)
    except (OSError, ValueError, KeyError, subprocess.SubprocessError) as error:
        parser.exit(2, f"TAS run did not complete: {error}. See {out / 'godot.log'} if created.\n")


if __name__ == "__main__":
    raise SystemExit(main())
