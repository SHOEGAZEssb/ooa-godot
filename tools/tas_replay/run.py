#!/usr/bin/env python3
"""Capture one console-verified movie, replay it in Godot, and compare the frames."""
import argparse
from contextlib import nullcontext
import json
from itertools import islice
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import time

from compare import read_trace, logical_comparison, compare as compare_capture
import native_cache
from coverage_mask import CoverageWriter
from cold_pipeline import start_cold_pipeline
from timeline import Timeline, read_updates, read_streaming_updates, write_capture_plan, update_trace_exists

TOOLS = Path(__file__).resolve().parent
PROJECT = TOOLS.parents[1]
# Matches TasReplayCapture.InputAdmissionMismatchExitCode.
INPUT_ADMISSION_MISMATCH_EXIT = 3


def write_input_admission_report(out, clock, gate, reference, logic=None):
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
        first = logic.get("first_input_difference") if logic else None
        native = first["native"] if first and first["update"] == index else next(
            islice(read_updates(out / "native" / "updates.jsonl"), index, None), None)
        if native is None or any(native[key] != mismatch[key] for key in ("held", "pressed")):
            raise ValueError(f"{path.name}: rejected input does not match native update {index}")
        mismatch["samples"] = native["samples"]
    report = {
        "clock": clock, "gate": gate, "status": "timing_mismatch", "capture_complete": False,
        "reference": reference, "logic": {**(logic or {}), "first_input_admission_difference": mismatch},
    }
    diff = out / "diff"
    diff.mkdir()
    (diff / "report.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(report))
    return 1



def compare_running_child(child, command, native, clone, deadline, timeout, coverage_sink=None):
    def running():
        if child.poll() is not None:
            return False
        if time.monotonic() >= deadline:
            raise subprocess.TimeoutExpired(command, timeout)
        return True

    try:
        rows = read_streaming_updates(clone / "clone-updates.jsonl.gz", running)
        logic = logical_comparison(native, clone, verify_state=True, verify_slots=True,
                                   clone_rows=rows, coverage_sink=coverage_sink)
        return logic, child.wait(timeout=max(0.01, deadline - time.monotonic()))
    except BaseException:
        if child.poll() is None:
            child.kill()
            child.wait()
        raise


def replay_and_compare(command, env, log, native, clone, timeout, coverage_sink=None):
    with subprocess.Popen(command, env=env, stdout=log, stderr=subprocess.STDOUT) as child:
        return compare_running_child(child, command, native, clone, time.monotonic() + timeout,
                                     timeout, coverage_sink)


MOVIES = {
    "ages": "Scorpianman42OracleOfAges.zip",
    "seasons": "SwordlessLinkTompaOracleOfSeasons.zip",
}


def bundled_movie(game):
    return TOOLS / "movies" / MOVIES[game]


def live_playback_args(native, start_frame, scale):
    return ["--resolution", f"{1280 + 240 * scale}x{640 + 120 * scale}",
            "--", f"--tas-live-native={native}", f"--tas-capture-start={start_frame}"]


def streaming_playback_args(config, start_frame, scale):
    return ["--resolution", f"{1280 + 240 * scale}x{640 + 120 * scale}",
            "--", f"--tas-live-stream={config}", f"--tas-capture-start={start_frame}"]


def streaming_playback(args, out, profile):
    # The viewer launches the producer only after its window and local assets are ready.
    # Both processes have isolated saves; no native capture directory is created.
    frames = args.frames
    if args.game == "ages" and args.movie.read_bytes() == bundled_movie("ages").read_bytes():
        # Last supported LCD paint before the published route's Veran Warp corruption.
        supported_frames = 283174
        if frames == 0 or frames > supported_frames:
            print(f"Ages live replay stops at the supported {supported_frames} LCD frames.", file=sys.stderr)
            frames = supported_frames
    if frames and args.play_from_frame >= frames:
        raise ValueError("The playback start is beyond the supported native range")
    command = [sys.executable, str(TOOLS / "live_native.py"), "--game", args.game,
               "--rom", str(args.rom.resolve()), "--movie", str(args.movie.resolve()),
               "--core", str(args.core.resolve()), "--frames", str(frames), *profile]
    config = out / "live-native.json"
    config.write_text(json.dumps({"command": command}), encoding="utf-8")
    with tempfile.TemporaryDirectory(prefix="ooa-tas-user-") as home:
        env = dict(os.environ, XDG_DATA_HOME=home, XDG_CONFIG_HOME=home, XDG_CACHE_HOME=home,
                   APPDATA=home, LOCALAPPDATA=home)
        godot = [args.godot, "--path", str(PROJECT), "--rendering-method", "gl_compatibility",
                 "--disable-vsync", "--audio-driver", "Dummy",
                 *streaming_playback_args(config, args.play_from_frame, args.play_scale or 3),
                 f"--game={args.game}", f"--tas-output={out / 'clone'}", "--tas-object-slots"]
        if args.play_close_on_end:
            godot.append("--tas-play-close-on-end")
        with (out / "godot.log").open("w", encoding="utf-8") as log:
            result = subprocess.run(godot, env=env, stdout=log, stderr=subprocess.STDOUT)
    print(f"Live viewer closed; see {out / 'godot.log'}. Use --state-only for strict validation.", file=sys.stderr)
    return result.returncode


def read_reference(args, native):
    reference = json.loads((native / "native.meta.json").read_text(encoding="utf-8"))
    frames = reference["frames"]
    if args.updates is not None and (reference["updates"] != args.updates or reference["whole_log"]):
        raise ValueError("native reference did not reach the requested logical update count")
    if args.play and args.play_from_frame >= frames:
        raise ValueError("the requested playback start is beyond the captured movie")
    return reference


def replay_environment(home):
    env = dict(os.environ, XDG_DATA_HOME=home, XDG_CONFIG_HOME=home, XDG_CACHE_HOME=home,
               APPDATA=home, LOCALAPPDATA=home)
    return env


def replay_command(args, native, clone, inputs, capture_slots):
    godot = (["xvfb-run", "-a"] if args.xvfb else []) + [
        args.godot, "--path", str(PROJECT), "--rendering-method", "gl_compatibility",
        "--disable-vsync", "--audio-driver", "Dummy"]
    if args.play:
        godot.extend(live_playback_args(native, args.play_from_frame, args.play_scale or 3))
        if args.play_close_on_end:
            godot.append("--tas-play-close-on-end")
    else:
        godot.extend(("--resolution", "160x144", "--"))
    godot.extend((f"--game={args.game}", f"--tas-input={inputs}", f"--tas-output={clone}"))
    if capture_slots:
        godot.append("--tas-object-slots")
    if args.state_only:
        godot[1:1] = ["--headless", "--fixed-fps", "60", "--disable-render-loop"]
        godot.append("--tas-state-only")
    return godot


def finish_replay(args, out, native, clone, reference, logic, returncode):
    if args.play:
        # Interactive viewing may end early; never label it a validation pass.
        print(f"Playback closed; see {out / 'godot.log'}. Run without --play for strict validation.", file=sys.stderr)
        return returncode
    if returncode == INPUT_ADMISSION_MISMATCH_EXIT:
        status = write_input_admission_report(out, args.clock,
                                              "capcom" if args.verify_capcom else args.compare, reference, logic)
        return status
    if returncode:
        print(f"Godot stopped before completion; see {out / 'godot.log'}.", file=sys.stderr)
        return 2
    expected = "clone-updates.jsonl" if args.state_only else "clone.jsonl"
    if not update_trace_exists(clone / expected):
        raise ValueError(f"Godot did not create a capture; see {out / 'godot.log'}")
    if logic is not None:
        return compare_capture(native, clone, out / "diff", args.clock, gate=args.compare,
                               state_only=True, precomputed_logic=logic)
    compared = subprocess.run([sys.executable, str(TOOLS / "compare.py"), str(native), str(clone),
                              str(out / "diff"), "--clock", args.clock, "--compare", args.compare, *(["--state-only"] if args.state_only else []),
                              *(["--verify-capcom"] if args.verify_capcom else []),
                              *(["--gameplay-only"] if args.gameplay_only else [])])
    return compared.returncode


def publish_reference(args, cache, identity, out):
    if cache:
        if native_cache.identity(args, TOOLS) != identity:
            raise ValueError("native reference inputs or capture tools changed while capturing")
        native_cache.publish(cache, identity, out)


def cold_replay_pipeline(args, out, native_command, cache, identity):
    native, clone = out / "native", out / "clone"
    inputs = out / "update-inputs.tsv"
    timeout = max(120, args.updates // 8)
    with tempfile.TemporaryDirectory(prefix="ooa-tas-user-") as home:
        env = replay_environment(home)
        godot = replay_command(args, native, clone, Path("/dev/stdin"), True)
        with (out / "godot.log").open("w", encoding="utf-8") as log:
            with start_cold_pipeline(native_command, godot, env, log, timeout) as (child, deadline):
                reference = read_reference(args, native)
                if not inputs.is_file():
                    raise ValueError("native reference did not emit its complete capture plan")
                publish_reference(args, cache, identity, out)
                with CoverageWriter(out / "coverage.mask.gz", reference, native_cache.digest(args.bios),
                                    native_cache.digest(inputs)) as coverage:
                    logic, returncode = compare_running_child(child, godot, native, clone, deadline,
                                                               timeout, coverage.write)
    return finish_replay(args, out, native, clone, reference, logic, returncode)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--game", choices=("ages", "seasons"), required=True)
    parser.add_argument("--rom", type=Path, required=True)
    parser.add_argument("--movie", type=Path, help="override the bundled published movie")
    parser.add_argument("--core", type=Path, required=True)
    bios = parser.add_mutually_exclusive_group(required=True)
    bios.add_argument("--bios", type=Path)
    bios.add_argument("--experimental-no-bios", action="store_true")
    parser.add_argument("--godot", required=True, help="Godot .NET executable")
    horizon = parser.add_mutually_exclusive_group()
    horizon.add_argument("--frames", type=int, help="LCD frame count (default 1800; 0 captures through the movie log)")
    horizon.add_argument("--updates", type=int, help="positive native logical update count (state-only)")
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--clock", choices=("updates", "video", "polled"), default="updates",
                        help="updates uses the ROM scheduler; video and polled are diagnostic alternatives")
    parser.add_argument("--verify-capcom", action="store_true", help="gate on the complete Capcom screen in RGB5")
    parser.add_argument("--compare", choices=("state", "pixels"), default="state", help="pass/fail criterion")
    parser.add_argument("--state-only", action="store_true", help="run headless without capturing video")
    parser.add_argument("--object-slots", action="store_true", help="also capture object slots for non-state diagnostic runs")
    parser.add_argument("--gameplay-only", action="store_true", help="diagnostic legacy comparison without the object slot gate")
    parser.add_argument("--coverage-mask", action="store_true", help="save a compressed known-field mask for CI regression checks")
    parser.add_argument("--native-cache", type=Path, help="reuse an exact, verified native state reference; always replay the clone")
    parser.add_argument("--pipeline-cold", action="store_true", help="overlap native and clone cold state-only CI capture on Linux")
    parser.add_argument("--xvfb", action="store_true", help="Render on a virtual X11 display")
    parser.add_argument("--play", action="store_true", help="open a live Gambatte and Godot comparison")
    parser.add_argument("--play-recorded", action="store_true", help="with --play, prepare the entire ROM reference first")
    parser.add_argument("--play-close-on-end", action="store_true", help="close the window automatically when playback ends")
    parser.add_argument("--play-from-frame", type=int, default=0, help="fast-forward to this display frame without skipping updates")
    parser.add_argument("--play-scale", type=int, choices=range(1, 7), default=None, help="initial gameplay display scale (default 3)")
    args = parser.parse_args()
    args.movie = args.movie or bundled_movie(args.game)
    if args.updates is not None:
        if args.updates <= 0 or not args.state_only:
            parser.error("--updates requires a positive count and --state-only")
    elif args.frames is None:
        args.frames = 1800
    capture_slots = args.object_slots or (args.compare == "state" and not args.verify_capcom and not args.gameplay_only)
    if capture_slots and args.clock != "updates":
        parser.error("--object-slots requires --clock updates")
    if args.verify_capcom and args.clock != "updates":
        parser.error("--verify-capcom requires --clock updates")
    if args.compare == "state" and args.clock != "updates":
        parser.error("--compare state requires --clock updates; use --compare pixels for display-clock diagnostics")
    if args.state_only and (args.compare != "state" or args.verify_capcom or args.xvfb):
        parser.error("--state-only requires the state criterion without --verify-capcom or --xvfb")
    if args.coverage_mask and (not args.state_only or not capture_slots or args.gameplay_only or not args.bios):
        parser.error("--coverage-mask requires the full state-only gate and --bios")
    if args.native_cache and (not args.state_only or args.clock != "updates" or args.gameplay_only or not args.bios):
        parser.error("--native-cache requires --state-only, --clock updates, the required object-slot gate and --bios")
    if args.pipeline_cold and (not sys.platform.startswith("linux") or not args.native_cache or not args.coverage_mask or not args.updates):
        parser.error("--pipeline-cold requires Linux, --native-cache, --coverage-mask and --updates")
    if args.frames is not None and args.frames < 0:
        parser.error("--frames cannot be negative")
    if args.play_from_frame < 0:
        parser.error("--play-from-frame cannot be negative")
    if args.play and (args.state_only or args.xvfb or args.clock != "updates" or args.verify_capcom):
        parser.error("--play requires a window and the native updates clock")
    if args.play_recorded and not args.play:
        parser.error("--play-recorded requires --play")
    if args.play_close_on_end and not args.play:
        parser.error("--play-close-on-end requires --play")
    if args.play and not args.play_recorded and (args.gameplay_only or args.compare != "state"):
        parser.error("live comparison requires the full state and object-slot comparison")
    if not args.play and (args.play_from_frame or args.play_scale is not None):
        parser.error("--play-from-frame and --play-scale require --play")
    if args.frames and args.play_from_frame >= args.frames:
        parser.error("--play-from-frame must precede the end of the capture")
    out = args.out.resolve()
    try:
        out.mkdir(parents=True, exist_ok=False)
        native = out / "native"
        clone = out / "clone"
        profile = (["--bios", str(args.bios.resolve())] if args.bios else ["--experimental-no-bios"])
        if args.play and not args.play_recorded:
            return streaming_playback(args, out, profile)
        trace_clock = ["--trace-updates"] if args.clock == "updates" else []
        state_only = ["--state-only"] if args.state_only else []
        object_slots = ["--object-slots"] if capture_slots else []
        cache = args.native_cache.resolve() if args.native_cache else None
        identity = native_cache.identity(args, TOOLS) if cache else None
        cached = bool(cache and native_cache.restore(cache, identity, out))
        if cached:
            print("Reusing verified native state reference", file=sys.stderr)
        else:
            horizon_args = (["--updates", str(args.updates)] if args.updates is not None
                            else ["--frames", str(args.frames)])
            plan_args = (["--capture-plan", str(out / "update-inputs.tsv")]
                         if args.state_only and args.clock == "updates" else [])
            native_command = [sys.executable, str(TOOLS / "native.py"),
                            "--game", args.game, "--rom", str(args.rom.resolve()),
                            "--movie", str(args.movie.resolve()), "--core", str(args.core.resolve()),
                            "--out", str(native), *horizon_args, *profile, *trace_clock, *state_only, *object_slots, *plan_args]
            if args.pipeline_cold:
                return cold_replay_pipeline(args, out, native_command, cache, identity)
            subprocess.run(native_command, check=True)

        reference = read_reference(args, native)
        frames = reference["frames"]
        inputs = native / "inputs.tsv"
        if args.clock == "updates":
            inputs = out / "update-inputs.tsv"
            if not cached:
                if args.state_only:
                    if not inputs.is_file():
                        raise ValueError("native reference did not emit its complete capture plan")
                else:
                    with inputs.open("w", encoding="ascii") as output:
                        write_capture_plan(read_trace(native, "native"), Timeline(read_updates(native / "updates.jsonl")), output)
                publish_reference(args, cache, identity, out)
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
            env = replay_environment(home)
            godot = replay_command(args, native, clone, inputs, capture_slots)
            logic = None
            with (out / "godot.log").open("w", encoding="utf-8") as log:
                if args.state_only and capture_slots:
                    # Independent CPU work: compare each complete emitted
                    # update while the clone continues its cold-boot replay.
                    with (CoverageWriter(out / "coverage.mask.gz", reference, native_cache.digest(args.bios),
                                        native_cache.digest(inputs))
                          if args.coverage_mask else nullcontext()) as coverage:
                        logic, returncode = replay_and_compare(godot, env, log, native, clone, max(120, frames // 8),
                            coverage_sink=coverage.write if coverage is not None else None)
                else:
                    returncode = subprocess.run(godot, env=env, stdout=log, stderr=subprocess.STDOUT,
                                                timeout=None if args.play else max(120, frames // 8)).returncode
        return finish_replay(args, out, native, clone, reference, logic, returncode)
    except (OSError, ValueError, KeyError, subprocess.SubprocessError) as error:
        parser.exit(2, f"TAS run did not complete: {error}. See {out / 'godot.log'} if created.\n")


if __name__ == "__main__":
    raise SystemExit(main())
