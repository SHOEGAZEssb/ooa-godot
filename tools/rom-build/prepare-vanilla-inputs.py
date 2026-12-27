#!/usr/bin/env python3
"""Batch the pinned vanilla Makefile's file-copy rules without process churn.

The upstream make invocation still assembles, links and checks the ROM. Only
copy recipes for original precompressed inputs are staged; generated graphics
and all other dependencies still use the upstream build rules. No output ROM
or symbol file is reused. The caller must provide a fresh checkout directory.
"""
import argparse
import shutil
import time
from pathlib import Path


def prepare(source, game):
    start = time.monotonic()
    destination = source / f"build_{game}_v"
    if destination.exists():
        raise ValueError(f"expected fresh vanilla build directory: {destination}")
    precompressed = source / "precompressed"
    files = {}

    def add(src, dst):
        if dst in files:
            raise ValueError(f"ambiguous pinned vanilla copy: {dst}")
        files[dst] = src

    for region in ("common", game):
        for path in (precompressed / "gfx_compressible" / region).rglob("*.cmp"):
            add(path, destination / "gfx" / path.name)
    for directory, pattern in (("rooms", "room*.cmp"), ("tileset_layouts", "*.cmp"),
                               ("tileset_layouts", "*.bin")):
        for path in (precompressed / directory / game).glob(pattern):
            add(path, destination / directory / path.name)
    for name in ("textData.s", "textDefines.s"):
        add(precompressed / "text" / game / name, destination / name)
    for src in files.values():
        if not src.is_file():
            raise ValueError(f"missing vanilla input source: {src}")
    for directory in {path.parent for path in files}:
        directory.mkdir(parents=True, exist_ok=True)
    for dst, src in files.items():
        shutil.copyfile(src, dst)
    print(f"Staged {len(files)} vanilla copy inputs in {time.monotonic() - start:.2f}s")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("game", choices=("ages", "seasons"))
    args = parser.parse_args()
    prepare(args.source, args.game)
