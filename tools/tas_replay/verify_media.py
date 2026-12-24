#!/usr/bin/env python3
"""Verify a windowed capture against a full strict replay of the same inputs."""
import argparse
import gzip
import json
from pathlib import Path

from compare import read_trace


def open_updates(directory):
    plain = directory / "clone-updates.jsonl"
    compressed = plain.with_suffix(plain.suffix + ".gz")
    if plain.exists() and compressed.exists():
        raise ValueError(f"{directory}: ambiguous update traces")
    return gzip.open(compressed, "rb") if compressed.exists() else plain.open("rb")


def verify_media(strict_dir, media_dir, slot_start_update):
    if type(slot_start_update) is not int or slot_start_update < 0:
        raise ValueError("slot start must be a nonnegative update index")
    first = last = None
    for row in read_trace(media_dir, "clone"):
        count = row.get("update_count")
        if type(count) is not int or count < 0 or last is not None and count < last:
            raise ValueError("media picture trace has an invalid update count")
        if first is None:
            first = count
        last = count
    if first is None or slot_start_update > max(0, first - 1):
        raise ValueError("slot diagnostics must start no later than the first displayed update")

    count = 0
    with open_updates(strict_dir) as strict, open_updates(media_dir) as media:
        for index, observed in enumerate(media):
            expected = strict.readline()
            if not expected:
                raise ValueError(f"strict capture ended before media update {index}")
            if index < slot_start_update:
                # Only this field may be omitted outside the displayed window.
                a, b = json.loads(expected), json.loads(observed)
                if a.get("update") != index or b.get("update") != index:
                    raise ValueError(f"invalid logical update index {index}")
                if b["state"]["object_slots"] is not None:
                    raise ValueError(f"unexpected early slot payload at update {index}")
                a["state"]["object_slots"] = None
                if a != b:
                    raise ValueError(f"media prefix state differs at update {index}")
            elif observed != expected:
                raise ValueError(f"full media state differs at update {index}")
            count += 1
    if count < last:
        raise ValueError("media updates ended before the last displayed snapshot")
    return count


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("strict", type=Path)
    parser.add_argument("media", type=Path)
    parser.add_argument("--slot-start-update", type=int, default=0)
    args = parser.parse_args()
    try:
        count = verify_media(args.strict, args.media, args.slot_start_update)
    except (OSError, EOFError, KeyError, TypeError, ValueError) as error:
        parser.exit(1, f"error: {error}\n")
    print(f"Verified {count} media updates; full slots identical from {args.slot_start_update}.")


if __name__ == "__main__":
    main()
