#!/usr/bin/env python3
"""Render aligned Oracle TAS frame captures as a normal-speed comparison video."""

import argparse
import gzip
import subprocess
import sys
import tempfile
from pathlib import Path


WIDTH, HEIGHT, CHANNELS = 160, 144, 3
ROW_BYTES = WIDTH * CHANNELS
FRAME_BYTES = ROW_BYTES * HEIGHT
GBC_FRAME_RATE = "4194304/70224"
LABEL_ROWS = 12
GLYPHS = {
    # 5x7 pixel font for the two fixed captions, independent of host fonts.
    " ": (0, 0, 0, 0, 0, 0, 0),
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
}


def read_frame(stream, path, index):
    frame = stream.read(FRAME_BYTES)
    if frame and len(frame) != FRAME_BYTES:
        raise ValueError(f"{path}: incomplete RGB frame at index {index}")
    return frame


def label_strip():
    strip = bytearray([32]) * (LABEL_ROWS * ROW_BYTES * 2)
    for pane, label in enumerate(("ORIGINAL ROM", "GODOT CLONE")):
        x0 = pane * WIDTH + (WIDTH - (len(label) * 6 - 1)) // 2
        for index, character in enumerate(label):
            for y, row in enumerate(GLYPHS[character], start=2):
                for x in range(5):
                    if row & (16 >> x):
                        offset = y * ROW_BYTES * 2 + (x0 + index * 6 + x) * CHANNELS
                        strip[offset:offset + CHANNELS] = b"\xff\xff\xff"
    return strip


def ffmpeg_args(ffmpeg, scale, output):
    return [
        ffmpeg, "-hide_banner", "-loglevel", "error", "-y",
        "-f", "rawvideo", "-pixel_format", "rgb24", "-video_size", f"{WIDTH * 2}x{HEIGHT + LABEL_ROWS}",
        "-framerate", GBC_FRAME_RATE, "-i", "pipe:0",
        "-vf", f"scale=iw*{scale}:ih*{scale}:flags=neighbor",
        "-an", "-fps_mode", "passthrough",
        "-c:v", "libx264", "-preset", "veryfast", "-crf", "18",
        "-pix_fmt", "yuv420p", "-movflags", "+faststart", str(output),
    ]


def render(native_path, clone_path, output, ffmpeg, scale, trim_to_shorter):
    with (
        gzip.open(native_path, "rb") as native,
        gzip.open(clone_path, "rb") as clone,
        subprocess.Popen(ffmpeg_args(ffmpeg, scale, output), stdin=subprocess.PIPE) as encoder,
    ):
        count = 0
        trimmed = False
        pair = label_strip()
        label_size = len(pair)
        pair.extend(bytearray(FRAME_BYTES * 2))
        try:
            while True:
                left = read_frame(native, native_path, count)
                right = read_frame(clone, clone_path, count)
                if not left or not right:
                    if left or right:
                        ended = native_path if not left else clone_path
                        reason = f"{ended} ended at comparison index {count} before the other capture"
                        if not trim_to_shorter:
                            raise ValueError(f"{reason}; use --trim-to-shorter to view the common prefix")
                        print(f"{reason}; trimming to the common prefix", file=sys.stderr)
                        trimmed = True
                    break
                for row in range(0, FRAME_BYTES, ROW_BYTES):
                    start = label_size + row * 2
                    pair[start:start + ROW_BYTES] = left[row:row + ROW_BYTES]
                    pair[start + ROW_BYTES:start + 2 * ROW_BYTES] = right[row:row + ROW_BYTES]
                encoder.stdin.write(pair)
                count += 1
            if count == 0:
                raise ValueError("the two captures have no complete frame in common")
            encoder.stdin.close()
            if encoder.wait() != 0:
                raise ValueError("FFmpeg could not encode the comparison")
        except BrokenPipeError as error:
            raise ValueError("FFmpeg stopped accepting frames; see its diagnostic above") from error
        finally:
            if encoder.poll() is None:
                encoder.kill()
        return count, trimmed


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("native_dir", type=Path, help="directory containing native.rgb.gz")
    parser.add_argument("clone_dir", type=Path, help="directory containing clone.rgb.gz")
    parser.add_argument("output", type=Path, help="destination .mp4")
    parser.add_argument("--ffmpeg", default="ffmpeg", help="FFmpeg with libx264 support")
    parser.add_argument("--scale", type=int, default=3, choices=range(1, 7), help="integer display scale")
    parser.add_argument("--trim-to-shorter", action="store_true", help="allow a video of the common prefix only")
    parser.add_argument("--overwrite", action="store_true", help="replace an existing output video")
    args = parser.parse_args()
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
                temporary_output, args.ffmpeg, args.scale, args.trim_to_shorter,
            )
            temporary_output.replace(args.output)
    except (OSError, EOFError, ValueError) as error:
        parser.exit(1, f"error: {error}\n")
    suffix = " (common prefix)" if trimmed else ""
    print(f"Wrote {count} frame pairs{suffix} at {GBC_FRAME_RATE} fps to {args.output}")


if __name__ == "__main__":
    main()
