#!/usr/bin/env python3
"""Exact identity of the source-only compiler invocation, not gameplay results."""
import hashlib
import json
import os
import subprocess
import sys


def tree_fingerprint(entries):
    # The two projects compile src/**/*.cs and validation/**/*.cs, with the
    # imported command vocabulary as their only explicitly embedded resource.
    # Retain ALL other tracked paths (including project/build config, submodule
    # pins and workflows). Only standalone TAS Python scripts are excluded.
    inputs = []
    for entry in entries.split(b"\0"):
        if not entry:
            continue
        metadata, path = entry.split(b"\t", 1)
        if path.startswith(b"tools/tas_replay/") and path.endswith(b".py"):
            continue
        inputs.append(metadata + b"\t" + path)
    digest = hashlib.sha256(b"validation-source-tree-v1")
    for entry in inputs:
        digest.update(b"\0" + entry)
    return digest.hexdigest()


def fingerprint(entries, configuration):
    config = dict(configuration, source_tree=tree_fingerprint(entries))
    return hashlib.sha256(json.dumps(config, sort_keys=True).encode("utf-8")).hexdigest()


def main():
    tree = subprocess.check_output(["git", "ls-tree", "-r", "-z", "--full-tree", "HEAD"])
    if sys.argv[1:] == ["--tree-only"]:
        print(tree_fingerprint(tree))
        return
    if sys.argv[1:]:
        raise ValueError("unexpected validation-code-inputs arguments")
    config = {
        "schema": 2,
        "sdk": subprocess.check_output(["dotnet", "--version"], text=True).strip(),
        "godot_archive": os.environ["GODOT_ARCHIVE_SHA256"],
        "runner_os": os.environ["ImageOS"],
        "runner_image": os.environ["ImageVersion"],
        "arch": os.environ["RUNNER_ARCH"],
        "command": "dotnet build validation/oracles.validation.csproj --configuration Debug -t:Rebuild -p:Optimize=true -p:UseGameReferenceAssembly=true -p:IncludeSourceRevisionInInformationalVersion=false --warnaserror",
    }
    print(fingerprint(tree, config))


if __name__ == "__main__":
    main()
