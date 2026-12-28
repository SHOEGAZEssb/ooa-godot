#!/usr/bin/env python3
"""Exact independent game compiler cache, never assets or test results."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys

OUTPUT = Path(".godot/mono/temp/bin/Debug")
FILES = ("oracles.dll", "oracles.pdb", "oracles.deps.json",
         "oracles.runtimeconfig.json", "GodotSharp.dll", "GodotSharpEditor.dll", "oracles.ref.dll")
REFERENCE = Path(".godot/mono/temp/obj/Debug/ref/oracles.dll")
# The audited game project compiles only src/**/*.cs and the embedded
# command vocabulary. The validation project reference builds it unchanged.
# A changed project/build contract must fall back to the full compiler rather
# than accidentally treating a newly introduced validation source as irrelevant.
CONTRACT = {
    b"oracles.csproj": b"0bfd62e7954b96a4ce5a76c49677d9f01c651212",
    b"Directory.Build.targets": b"f4c05f3dc93a1cdca94a7a5fa57cddfe1ace4067",
    b"validation/oracles.validation.csproj": b"5576ccda2b352bd901fa5e25e99b89ebc6e2787a",
}
ROOT_BUILD_INPUTS = {b"directory.build.props", b"directory.build.rsp",
                     b"directory.packages.props", b"msbuild.rsp"}


def source_tree(entries):
    files = {}
    selected = []
    for entry in entries.split(b"\0"):
        if not entry:
            continue
        metadata, path = entry.split(b"\t", 1)
        mode, kind, object_id = metadata.split()
        files[path] = (mode, kind, object_id)
        if path.lower() in ROOT_BUILD_INPUTS:
            raise ValueError(f"unreviewed game build input: {path.decode()}")
        if path.startswith(b"validation/") and path.endswith(b".cs"):
            continue
        if path.startswith(b"tools/tas_replay/") and path.endswith(b".py"):
            continue
        selected.append(entry)
    for path, expected in CONTRACT.items():
        if files.get(path) != (b"100644", b"blob", expected):
            raise ValueError(f"game compile contract changed: {path.decode()}")
    digest = hashlib.sha256(b"game-source-tree-v1")
    for entry in selected:
        digest.update(b"\0" + entry)
    return digest.hexdigest()


def fingerprint(entries, configuration):
    data = dict(configuration, source_tree=source_tree(entries))
    return hashlib.sha256(json.dumps(data, sort_keys=True).encode("utf-8")).hexdigest()


def current_tree(root):
    # The cache is for the clean committed source, not local edits.
    subprocess.run(["git", "diff", "--quiet", "HEAD", "--"], cwd=root, check=True)
    for child in root.iterdir():
        if child.name.lower().encode() in ROOT_BUILD_INPUTS:
            raise ValueError(f"unreviewed game build input: {child.name}")
    untracked = subprocess.check_output(
        ["git", "ls-files", "--others", "--exclude-standard", "-z", "--", "src"], cwd=root)
    if untracked:
        raise ValueError("untracked game source inputs")
    return subprocess.check_output(["git", "ls-tree", "-r", "-z", "--full-tree", "HEAD"], cwd=root)


def key(root):
    config = {
        "schema": 2,
        "sdk": subprocess.check_output(["dotnet", "--version"], cwd=root, text=True).strip(),
        "godot_archive": os.environ["GODOT_ARCHIVE_SHA256"],
        "runner_os": os.environ["ImageOS"], "runner_image": os.environ["ImageVersion"],
        "arch": os.environ["RUNNER_ARCH"],
        "command": "dotnet build oracles.csproj Debug / Rebuild / Optimize=true / IncludeSourceRevisionInInformationalVersion=false / warnings-as-errors",
    }
    return fingerprint(current_tree(root), config)


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def output_path(root, name):
    return root / (REFERENCE if name == "oracles.ref.dll" else OUTPUT / name)


def store(root, cache, identity, commit):
    if not re.fullmatch(r"[0-9a-f]{64}", identity) or not re.fullmatch(r"[0-9a-f]{40}", commit):
        raise ValueError("invalid game compiler input fingerprint or compile commit")
    cache.mkdir(parents=True, exist_ok=False)
    for name in FILES:
        shutil.copyfile(output_path(root, name), cache / name)
    manifest = {"schema": 2, "inputs": identity, "compiled_commit": commit,
                "files": {name: digest(cache / name) for name in FILES}}
    (cache / "manifest.json").write_text(json.dumps(manifest, sort_keys=True) + "\n", encoding="ascii")


def verified_manifest(cache, identity):
    data = json.loads((cache / "manifest.json").read_text(encoding="ascii"))
    if (data.get("schema") != 2 or data.get("inputs") != identity
            or not re.fullmatch(r"[0-9a-f]{40}", data.get("compiled_commit", ""))
            or set(data.get("files", {})) != set(FILES)):
        raise ValueError("game compiler cache identity mismatch")
    for name in FILES:
        if digest(cache / name) != data["files"][name]:
            raise ValueError(f"game compiler cache corruption: {name}")
    return data


def restore(root, cache, identity):
    data = verified_manifest(cache, identity)
    for name in FILES:
        target = output_path(root, name)
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(cache / name, target)
    return data["compiled_commit"]


def verify_installed(root, cache, identity):
    data = verified_manifest(cache, identity)
    for name in FILES:
        if digest(output_path(root, name)) != data["files"][name]:
            raise ValueError(f"game compiler output changed during validation build: {name}")
    return data["compiled_commit"]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=("key", "tree-only", "store", "restore", "verify-installed"))
    parser.add_argument("--cache", type=Path)
    parser.add_argument("--key")
    parser.add_argument("--commit")
    args = parser.parse_args()
    root = Path.cwd()
    if args.mode in ("key", "tree-only"):
        try:
            print(key(root) if args.mode == "key" else source_tree(current_tree(root)))
        except (ValueError, KeyError, OSError, subprocess.SubprocessError) as error:
            print(f"Game compiler cache unavailable; build normally: {error}", file=sys.stderr)
    elif args.mode == "store":
        store(root, args.cache, args.key, args.commit)
    elif args.mode == "restore":
        print(restore(root, args.cache, args.key))
    else:
        print(verify_installed(root, args.cache, args.key))


if __name__ == "__main__":
    main()
