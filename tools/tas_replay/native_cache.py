"""Content-addressed, complete native state references; clone captures are never cached."""
import hashlib
import json
from pathlib import Path
import platform
import shutil
import sys
import tempfile

FILES = ("native/native.meta.json", "native/native.jsonl", "native/inputs.tsv",
         "native/updates.jsonl.gz", "update-inputs.tsv")
# Exact capture subprocess dependency closure, plus the invocation and cache
# implementation. Comparison-only modules do not produce reference bytes.
SOURCES = ("native.py", "native_game_state.py", "native_slot_state.py", "timeline.py",
           "run.py", "native_cache.py", "native_ui_state.py", "slot_transport.py")


def digest(path):
    result = hashlib.sha256()
    with path.open("rb") as source:
        for chunk in iter(lambda: source.read(1024 * 1024), b""):
            result.update(chunk)
    return result.hexdigest()


def identity(args, tools):
    return {
        "schema": 2,
        "game": args.game,
        "horizon": ({"updates": args.updates} if getattr(args, "updates", None) is not None
                    else {"frames": args.frames}),
        "mode": "state-only/updates/required-slots",
        "inputs": {name: digest(getattr(args, name)) for name in ("rom", "movie", "core", "bios")},
        "sources": {name: digest(tools / name) for name in SOURCES},
        "runtime": [sys.version, platform.system(), platform.machine(), sys.byteorder,
                    *platform.libc_ver()],
    }


def entry(root, reference):
    key = hashlib.sha256(json.dumps(reference, sort_keys=True).encode("utf-8")).hexdigest()
    return root / key


def manifest(path, reference):
    data = json.loads((path / "manifest.json").read_text(encoding="utf-8"))
    if (not isinstance(data, dict) or data.get("identity") != reference
            or not isinstance(data.get("files"), dict) or set(data["files"]) != set(FILES)):
        raise ValueError(f"{path}: native reference cache identity or file set mismatch")
    return data["files"]


def restore(root, reference, out):
    path = entry(root, reference)
    if not path.exists():
        return False
    hashes = manifest(path, reference)
    for name in FILES:
        target = out / name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(path / name, target)
        if digest(target) != hashes[name]:
            raise ValueError(f"{path}: native reference cache file {name} failed its SHA-256 check")
    return True


def publish(root, reference, out):
    root.mkdir(parents=True, exist_ok=True)
    path = entry(root, reference)
    # Construct every file before publishing the entry under its content key.
    with tempfile.TemporaryDirectory(prefix=".native-cache-", dir=root) as directory:
        pending = Path(directory) / "reference"
        pending.mkdir()
        hashes = {}
        for name in FILES:
            target = pending / name
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(out / name, target)
            hashes[name] = digest(target)
        (pending / "manifest.json").write_text(
            json.dumps({"identity": reference, "files": hashes}, sort_keys=True, indent=2) + "\n",
            encoding="utf-8")
        try:
            pending.rename(path)
        except OSError:
            # A concurrent capture may have published the same key. Never
            # replace an existing entry; reject corrupt or incomplete entries.
            if not path.is_dir():
                raise
            existing = manifest(path, reference)
            for name in FILES:
                if digest(path / name) != existing[name]:
                    raise ValueError(f"{path}: concurrent native cache file {name} failed its SHA-256 check")
