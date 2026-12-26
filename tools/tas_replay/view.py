#!/usr/bin/env python3
"""Play or render aligned Oracle TAS frame captures at normal game speed."""

import argparse
import gzip
from operator import sub
import subprocess
import sys
import tempfile
from pathlib import Path

from compare import RGB5
from view_state import FIELDS_BY_ROW, SLOT_ROWS, state_rows, state_sources, slot_rows
from slot_state import slot_table
from view_slots import PANEL_WIDTH, PANEL_HEIGHT, LEGEND, draw_slot_panel


WIDTH, HEIGHT, CHANNELS = 160, 144, 3
ROW_BYTES = WIDTH * CHANNELS
FRAME_BYTES = ROW_BYTES * HEIGHT
GBC_FRAME_RATE = "4194304/70224"
LABEL_ROWS = 12
STATE_ROW_HEIGHT = 10
STATE_ROWS = (len(FIELDS_BY_ROW) + SLOT_ROWS + 2) * STATE_ROW_HEIGHT + 4
STATE_COLORS = {"match": bytes((124, 234, 153)),
                "difference": bytes((255, 139, 129)),
                "unknown": bytes((170, 179, 193))}
STATE_TEXT = bytes((218, 228, 239))
GLYPHS = {
    # 5x7 captions and values, independent of host fonts.
    " ": (0, 0, 0, 0, 0, 0, 0),
    "!": (4, 4, 4, 4, 4, 0, 4),
    "-": (0, 0, 0, 31, 0, 0, 0),
    ":": (0, 4, 4, 0, 4, 4, 0),
    "/": (1, 2, 2, 4, 8, 8, 16),
    "B": (30, 17, 17, 30, 17, 17, 30),
    "F": (31, 16, 16, 30, 16, 16, 16),
    "H": (17, 17, 17, 31, 17, 17, 17),
    "K": (17, 18, 20, 24, 20, 18, 17),
    "P": (30, 17, 17, 30, 16, 16, 16),
    "U": (17, 17, 17, 17, 17, 17, 14),
    "W": (17, 17, 17, 21, 21, 27, 17),
    "X": (17, 17, 10, 4, 10, 17, 17),
    "Y": (17, 17, 10, 4, 4, 4, 4),
    "Z": (31, 1, 2, 4, 8, 16, 31),
    "J": (7, 2, 2, 2, 18, 18, 12),
    "Q": (14, 17, 17, 17, 21, 18, 13),
    "A": (14, 17, 17, 31, 17, 17, 17),
    "C": (14, 17, 16, 16, 16, 17, 14),
    "D": (30, 17, 17, 17, 17, 17, 30),
    "E": (31, 16, 16, 30, 16, 16, 31),
    "G": (14, 17, 16, 23, 17, 17, 15),
    "I": (31, 4, 4, 4, 4, 4, 31),
    "L": (16, 16, 16, 16, 16, 16, 31),
    "M": (17, 27, 21, 21, 17, 17, 17),
    "N": (17, 25, 21, 19, 17, 17, 17),
    "O": (14, 17, 17, 17, 17, 17, 14),
    "R": (30, 17, 17, 30, 20, 18, 17),
    "T": (31, 4, 4, 4, 4, 4, 4),
    "S": (15, 16, 16, 14, 1, 1, 30),
    "V": (17, 17, 17, 17, 17, 10, 4),
    "0": (14, 17, 19, 21, 25, 17, 14),
    "1": (4, 12, 4, 4, 4, 4, 14),
    "2": (14, 17, 1, 2, 4, 8, 31),
    "3": (30, 1, 1, 14, 1, 1, 30),
    "4": (2, 6, 10, 18, 31, 2, 2),
    "5": (31, 16, 16, 30, 1, 1, 30),
    "6": (14, 16, 16, 30, 17, 17, 14),
    "7": (31, 1, 2, 4, 8, 8, 8),
    "8": (14, 17, 17, 14, 17, 17, 14),
    "9": (14, 17, 17, 15, 1, 1, 14),
    ".": (0, 0, 0, 0, 0, 12, 12),
    "%": (17, 2, 4, 4, 8, 16, 17),
}


def read_frame(stream, path, index):
    frame = stream.read(FRAME_BYTES)
    if frame and len(frame) != FRAME_BYTES:
        raise ValueError(f"{path}: incomplete RGB frame at index {index}")
    return frame


def draw_text(strip, label, x0, y0, color, *, canvas_width=WIDTH * 2):
    for index, character in enumerate(label):
        for y, row in enumerate(GLYPHS[character], start=y0):
            for x in range(5):
                if row & (16 >> x):
                    offset = (y * canvas_width + x0 + index * 6 + x) * CHANNELS
                    strip[offset:offset + CHANNELS] = color


def draw_label(strip, label, center):
    draw_text(strip, label, center - (len(label) * 6 - 1) // 2, 2, b"\xff\xff\xff")


def state_strip(left, right):
    left_count, left_state = left
    right_count, right_state = right
    aligned = left_count == right_count
    left_bg, right_bg = bytes((18, 24, 34)), bytes((23, 30, 43))
    divider = bytes((54, 67, 87))
    panel_row = left_bg * (WIDTH - 1) + divider + right_bg * WIDTH
    strip = bytearray(panel_row * STATE_ROWS)
    draw_text(strip, "STATE AT UPDATE ENTRY", 4, 3, STATE_TEXT)
    if aligned:
        for x, label, status in ((WIDTH + 4, "MATCH", "match"),
                                 (WIDTH + 46, "!DIFF", "difference"),
                                 (WIDTH + 88, "N/A", "unknown")):
            draw_text(strip, label, x, 3, STATE_COLORS[status])
    else:
        draw_text(strip, "UNALIGNED UPDATES", WIDTH + 4, 3, STATE_COLORS["unknown"])
    for pane, (count, state) in enumerate((left, right)):
        phase = " PROLOGUE" if (state and state["gameplay"] is None
                                and state.get("prologue_dialogue_open") is not None) else ""
        label = f"{count - 1}{phase}" if count else "NO UPDATE"
        draw_text(strip, label, pane * WIDTH + 4, 3 + STATE_ROW_HEIGHT, STATE_TEXT)
    rows = (*state_rows(left_state, right_state, aligned),
            *slot_rows(left_state, right_state, aligned, left_count - 1))
    for row, cells in enumerate(rows, start=2):
        for column, (label, a, b, status) in enumerate(cells):
            for pane, value in enumerate((a, b)):
                x = pane * WIDTH + column * (WIDTH // 2) + 4
                y = 3 + STATE_ROW_HEIGHT * row
                draw_text(strip, label, x, y, STATE_TEXT)
                value = "!" + value if status == "difference" else value
                draw_text(strip, value, x + (72 - len(value) * 6), y, STATE_COLORS[status])
    return strip


def visual_similarity(left, right):
    """100 minus normalized mean RGB5 channel error; not a replay gate."""
    if len(left) != FRAME_BYTES or len(right) != FRAME_BYTES:
        raise ValueError("visual similarity requires two complete RGB frames")
    if left == right:
        return 100.0
    error = sum(map(abs, map(sub, left.translate(RGB5), right.translate(RGB5))))
    return 100.0 * (1.0 - error / (31 * FRAME_BYTES))


def label_strip():
    strip = bytearray([32]) * (LABEL_ROWS * ROW_BYTES * 2)
    for pane, label in enumerate(("ORIGINAL ROM", "GODOT CLONE")):
        draw_label(strip, label, pane * WIDTH + WIDTH // 2)
    return strip


def frame_size(state=False, slot_tables=True):
    height = HEIGHT + LABEL_ROWS + (STATE_ROWS if state else 0)
    if state and slot_tables:
        return WIDTH * 2 + PANEL_WIDTH * 2, max(height, PANEL_HEIGHT)
    return WIDTH * 2, height


def copy_panel(canvas, source, source_width, x, canvas_width):
    """Blit pixel rows with no scaling or change to the original center pane."""
    stride = source_width * CHANNELS
    for row in range(len(source) // stride):
        start = (row * canvas_width + x) * CHANNELS
        canvas[start:start + stride] = source[row * stride:(row + 1) * stride]


def slot_canvas(width, height):
    canvas = bytearray(bytes((18, 24, 34)) * width * height)
    y = HEIGHT + LABEL_ROWS + STATE_ROWS + 10
    for index, line in enumerate(LEGEND):
        draw_text(canvas, line, PANEL_WIDTH + 4, y + index * 10, STATE_TEXT, canvas_width=width)
    return canvas


def ffmpeg_args(ffmpeg, scale, output, state=False, slot_tables=True):
    width, height = frame_size(state, slot_tables)
    return [
        ffmpeg, "-hide_banner", "-loglevel", "error", "-y",
        "-f", "rawvideo", "-pixel_format", "rgb24", "-video_size", f"{width}x{height}",
        "-framerate", GBC_FRAME_RATE, "-i", "pipe:0",
        "-vf", f"scale=iw*{scale}:ih*{scale}:flags=neighbor",
        "-an", "-fps_mode", "passthrough",
        "-c:v", "libx264", "-preset", "veryfast", "-crf", "18",
        "-pix_fmt", "yuv420p", "-movflags", "+faststart", str(output),
    ]


def ffplay_args(ffplay, scale, state=False, slot_tables=True):
    width, height = frame_size(state, slot_tables)
    return [
        ffplay, "-hide_banner", "-loglevel", "error",
        "-f", "rawvideo", "-pixel_format", "rgb24", "-video_size", f"{width}x{height}",
        "-framerate", GBC_FRAME_RATE, "-i", "pipe:0",
        "-vf", f"scale=iw*{scale}:ih*{scale}:flags=neighbor",
        "-an", "-sn", "-sync", "video", "-noframedrop", "-autoexit",
        "-window_title", "Oracle TAS comparison | Space pause | S step | Q quit",
    ]


def stream_frames(native_path, clone_path, output, trim_to_shorter, *, states=None,
                  slot_tables=True, start_frame=0):
    """Compose paired captures once, for either playback or encoding."""
    expanded = states is not None and slot_tables
    width, height = frame_size(states is not None, slot_tables)
    with gzip.open(native_path, "rb") as native, gzip.open(clone_path, "rb") as clone:
        if start_frame:
            offset = start_frame * FRAME_BYTES
            if native.seek(offset) != offset or clone.seek(offset) != offset:
                raise ValueError(f"start frame {start_frame} is outside the common capture")
        count = 0
        trimmed = False
        labels = label_strip()
        pair = bytearray(labels)
        label_size = len(pair)
        pair.extend(bytearray(FRAME_BYTES * 2))
        state_start = len(pair)
        if states is not None:
            pair.extend(bytearray(STATE_ROWS * ROW_BYTES * 2))
        wide = slot_canvas(width, height) if expanded else None
        cached_state = None
        while True:
            index = start_frame + count
            left = read_frame(native, native_path, index)
            right = read_frame(clone, clone_path, index)
            if not left or not right:
                if left or right:
                    ended = native_path if not left else clone_path
                    reason = f"{ended} ended at comparison index {index} before the other capture"
                    if not trim_to_shorter:
                        raise ValueError(f"{reason}; use --trim-to-shorter to view the common prefix")
                    print(f"{reason}; trimming to the common prefix", file=sys.stderr)
                    trimmed = True
                if states is not None and not trimmed:
                    for side in states:
                        side.check_end()
                break
            pair[:label_size] = labels
            draw_label(pair, f"VIS {visual_similarity(left, right):.1f}%", WIDTH)
            for row in range(0, FRAME_BYTES, ROW_BYTES):
                start = label_size + row * 2
                pair[start:start + ROW_BYTES] = left[row:row + ROW_BYTES]
                pair[start + ROW_BYTES:start + 2 * ROW_BYTES] = right[row:row + ROW_BYTES]
            if states is not None:
                snapshots = tuple(side.next(index) for side in states)
                if snapshots != cached_state:
                    pair[state_start:] = state_strip(*snapshots)
                    if expanded:
                        (left_count, left_state), (right_count, right_state) = snapshots
                        rows = slot_table(left_state, right_state, left_count == right_count, left_count - 1)
                        for side, x in (("native", 0), ("clone", PANEL_WIDTH + WIDTH * 2)):
                            panel = draw_slot_panel(rows, side, draw_text, STATE_COLORS, STATE_TEXT)
                            copy_panel(wide, panel, PANEL_WIDTH, x, width)
                    cached_state = snapshots
            if expanded:
                copy_panel(wide, pair, WIDTH * 2, PANEL_WIDTH, width)
            output.write(wide if expanded else pair)
            count += 1
        if count == 0:
            raise ValueError("the two captures have no complete frame in common at the requested start")
        return count, trimmed


def render(native_path, clone_path, output, ffmpeg, scale, trim_to_shorter, *, states=None, slot_tables=True):
    with subprocess.Popen(ffmpeg_args(ffmpeg, scale, output, state=states is not None,
                                      slot_tables=slot_tables), stdin=subprocess.PIPE) as encoder:
        try:
            count, trimmed = stream_frames(native_path, clone_path, encoder.stdin, trim_to_shorter,
                                           states=states, slot_tables=slot_tables)
            encoder.stdin.close()
            if encoder.wait() != 0:
                raise ValueError("FFmpeg could not encode the comparison")
            return count, trimmed
        except BrokenPipeError as error:
            raise ValueError("FFmpeg stopped accepting frames; see its diagnostic above") from error
        finally:
            if encoder.poll() is None:
                encoder.kill()


def play(native_path, clone_path, ffplay, scale, trim_to_shorter, *, states=None,
         slot_tables=True, start_frame=0):
    """Stream directly to FFplay; no intermediate MP4 or audio is generated."""
    with subprocess.Popen(ffplay_args(ffplay, scale, states is not None, slot_tables),
                          stdin=subprocess.PIPE) as player:
        try:
            count, trimmed = stream_frames(native_path, clone_path, player.stdin, trim_to_shorter,
                                           states=states, slot_tables=slot_tables, start_frame=start_frame)
            player.stdin.close()
            if player.wait() != 0:
                raise ValueError("FFplay could not display the comparison")
            return count, trimmed
        except BrokenPipeError as error:
            # Q, Escape or closing the window interrupts the producer normally.
            try:
                player.stdin.close()
            except BrokenPipeError:
                pass
            if player.wait() != 0:
                raise ValueError("FFplay stopped accepting frames; see its diagnostic above") from error
            return None, False
        finally:
            if player.poll() is None:
                player.kill()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("native_dir", type=Path, help="directory containing native.rgb.gz")
    parser.add_argument("clone_dir", type=Path, help="directory containing clone.rgb.gz")
    parser.add_argument("output", type=Path, nargs="?", help="destination .mp4 (omit for --play)")
    parser.add_argument("--play", action="store_true", help="open a normal-speed FFplay window instead of encoding a video")
    parser.add_argument("--ffplay", default="ffplay", help="FFplay executable for --play")
    parser.add_argument("--start-frame", type=int, default=0, help="start playback at this captured comparison frame")
    parser.add_argument("--ffmpeg", default="ffmpeg", help="FFmpeg with libx264 support")
    parser.add_argument("--scale", type=int, choices=range(1, 7), help="integer display scale (MP4: 3; playback: 1 with full slots, otherwise 3)")
    parser.add_argument("--trim-to-shorter", action="store_true", help="allow a video of the common prefix only")
    parser.add_argument("--pixels-only", action="store_true", help="omit state; accepts older RGB-only captures")
    parser.add_argument("--summary-only", action="store_true", help="omit only the full slot side tables")
    parser.add_argument("--overwrite", action="store_true", help="replace an existing output video")
    args = parser.parse_args()
    if args.start_frame < 0:
        parser.error("--start-frame cannot be negative")
    if args.play:
        if args.output is not None or args.overwrite:
            parser.error("--play does not create an output file")
        scale = args.scale or (1 if not args.summary_only and not args.pixels_only else 3)
        try:
            print("Space: pause/resume | S: next frame while paused | Q/Esc: close")
            count, trimmed = play(args.native_dir / "native.rgb.gz", args.clone_dir / "clone.rgb.gz",
                                  args.ffplay, scale, args.trim_to_shorter,
                                  states=None if args.pixels_only else state_sources(args.native_dir, args.clone_dir, args.start_frame),
                                  slot_tables=not args.summary_only, start_frame=args.start_frame)
            if count is not None:
                print(f"Played {count} frame pairs" + (" (common prefix)" if trimmed else ""))
        except (OSError, EOFError, ValueError) as error:
            parser.exit(1, f"error: {error}\n")
        return
    if args.start_frame:
        parser.error("--start-frame requires --play")
    if args.output is None:
        parser.error("specify an MP4 output or --play")
    if args.output.suffix.lower() != ".mp4":
        parser.error("output must end in .mp4")
    if args.output.exists() and not args.overwrite:
        parser.error("output already exists; use --overwrite to replace it")

    try:
        # Do not publish a partial MP4 if either trace is truncated or the encoder fails.
        with tempfile.TemporaryDirectory(prefix=".tas-view-", dir=args.output.parent) as temp:
            temporary_output = Path(temp) / "comparison.mp4"
            count, trimmed = render(
                args.native_dir / "native.rgb.gz", args.clone_dir / "clone.rgb.gz",
                temporary_output, args.ffmpeg, args.scale or 3, args.trim_to_shorter,
                states=None if args.pixels_only else state_sources(args.native_dir, args.clone_dir),
                slot_tables=not args.summary_only,
            )
            temporary_output.replace(args.output)
    except (OSError, EOFError, ValueError) as error:
        parser.exit(1, f"error: {error}\n")
    suffix = " (common prefix)" if trimmed else ""
    print(f"Wrote {count} frame pairs{suffix} at {GBC_FRAME_RATE} fps to {args.output}")


if __name__ == "__main__":
    main()
