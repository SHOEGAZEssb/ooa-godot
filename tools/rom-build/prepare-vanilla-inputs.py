#!/usr/bin/env python3
"""Batch the pinned vanilla Makefile's input recipes without process churn.

The upstream make invocation still assembles, links and checks the ROM. Only
copy recipes for original precompressed inputs and the exact upstream small-room
compression CLI are staged; all remaining dependencies use the upstream rules.
No output ROM or symbol file is reused. The caller must provide a fresh checkout directory.
"""
import argparse
import hashlib
import shutil
import sys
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


# These exact files were audited at the pinned vanilla source revision.
# The batch runs the original CLI code with fresh script globals per room,
# while reusing only Python's interpreter and stateless common helpers.
SMALL_ROOM_CONTRACT = {
    "Makefile": "7013eded67e4eb871f83edf4db5f187aaf07603b5e1dfb9179aa53c40f9ad970",
    "tools/build/compressRoomLayout.py": "f6e3025c0bc6f518b2754a8212a6a53dc4c3bb54c03d18786a4eab72477fcbae",
    "tools/common.py": "753e9d19499a4086d5cc7bc722114a111a7944b64bc8e2646e45b464fd84f228",
}


def prepare_small_room_layouts(source, game):
    """Run the pinned upstream vanilla small-room recipes in one interpreter."""
    source = source.resolve()
    for relative, expected in SMALL_ROOM_CONTRACT.items():
        if hashlib.sha256((source / relative).read_bytes()).hexdigest() != expected:
            raise ValueError(f"unsupported pinned small-room compressor: {relative}")
    destination = source / f"build_{game}_v" / "rooms"
    destination.mkdir(parents=True, exist_ok=True)
    script = source / "tools/build/compressRoomLayout.py"
    code = compile(script.read_bytes(), str(script), "exec")
    paths = sorted((source / "rooms" / game / "small").glob("*.bin"))
    if not paths:
        raise ValueError(f"no vanilla small rooms for {game}")
    original_argv, original_path = sys.argv, sys.path[:]
    original_common = sys.modules.pop("common", None)
    count = 0
    start = time.monotonic()
    try:
        # The unmodified CLI expects an input and output filename, with no
        # optimization flag for BUILD_VANILLA=true. Precompressed overrides
        # staged by prepare() take precedence, as in the pinned Makefile.
        for path in paths:
            output = destination / (path.stem + ".cmp")
            if output.exists():
                continue
            sys.argv = [str(script), str(path), str(output)]
            sys.path[:] = [str(source / "tools"), *original_path]
            scope = {"__name__": "__main__", "__file__": str(script)}
            try:
                exec(code, scope)
            finally:
                # The standalone CLI relied on process exit to close its
                # input; explicitly release per-invocation file handles and
                # functions when reusing an interpreter.
                for name in ("layoutFile", "outFile"):
                    if name in scope:
                        scope[name].close()
                scope.clear()
            if not output.is_file():
                raise ValueError(f"upstream compressor produced no output: {output}")
            count += 1
    finally:
        sys.argv = original_argv
        sys.path[:] = original_path
        sys.modules.pop("common", None)
        if original_common is not None:
            sys.modules["common"] = original_common
    print(f"Staged {count} vanilla small-room compression inputs in {time.monotonic() - start:.2f}s")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("game", choices=("ages", "seasons"))
    parser.add_argument("--batch-small-rooms", action="store_true")
    args = parser.parse_args()
    prepare(args.source, args.game)
    if args.batch_small_rooms:
        prepare_small_room_layouts(args.source, args.game)
