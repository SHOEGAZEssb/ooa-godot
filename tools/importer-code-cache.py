#!/usr/bin/env python3
"""Cache only the verified importer executable, never imported assets or ROMs."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import xml.etree.ElementTree as ET

PROJECT = Path("tools/OracleImporter/OracleImporter.csproj")
OUTPUT = PROJECT.parent / "bin/Debug/net10.0"
FILES = tuple("Oracles.Importer." + extension for extension in ("dll", "pdb", "deps.json", "runtimeconfig.json"))
AUXILIARY = {"tools/importer-code-cache.py", "tools/test_importer_code_cache.py", "tools/import_oracles.ps1",
             "tools/verify_oracle_import.ps1", ".github/workflows/validation.yml", ".github/workflows/tas-replay.yml",
             ".github/actions/prepare-importer-cache/action.yml"}
CONFIG_NAMES = {".editorconfig", ".gitattributes", "global.json", "nuget.config", "directory.packages.props"}


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def collect_inputs(root, evaluated, tracked):
    tracked = set(tracked)
    selected = {name for name in tracked if name.startswith("tools/OracleImporter/") or name in AUXILIARY
                or Path(name).suffix in (".csproj", ".props", ".targets") or Path(name).name.lower() in CONFIG_NAMES}
    # A future dependency or custom code-generation pipeline must explicitly
    # extend the cache identity; otherwise ordinary builds remain mandatory.
    for name in ("ProjectReference", "PackageReference", "AdditionalFiles", "Reference", "COMReference", "NativeReference"):
        if evaluated.get(name):
            raise ValueError(f"unsupported importer build items: {name}")
    items = []
    for kind in ("Compile", "EmbeddedResource"):
        for item in evaluated[kind]:
            path = Path(item["FullPath"]).resolve().relative_to(root.resolve()).as_posix()
            if path not in tracked:
                raise ValueError(f"untracked importer build input: {path}")
            selected.add(path)
            items.append((kind, path, item.get("Link", ""), item.get("LogicalName", "")))
    if not items or str(PROJECT) not in selected:
        raise ValueError("missing importer build input closure")
    return sorted(selected), sorted(items)


def fingerprint(root, evaluated, tracked, configuration):
    selected, items = collect_inputs(root, evaluated, tracked)
    data = {"configuration": configuration, "items": items,
            "files": {name: digest(root / name) for name in selected}}
    return hashlib.sha256(json.dumps(data, sort_keys=True).encode("utf-8")).hexdigest()


def check_build_contract(root):
    # The current importer is a source-only Microsoft.NET.Sdk project. Refuse
    # caching if a new custom target/import could introduce unenumerated inputs.
    project = ET.parse(root / PROJECT).getroot()
    if project.attrib.get("Sdk") != "Microsoft.NET.Sdk" or project.findall(".//Import") or project.findall(".//Target"):
        raise ValueError("unsupported importer build contract")
    for directory in (Path("."), Path("tools"), PROJECT.parent):
        for name in ("Directory.Build.props", "Directory.Build.targets"):
            path = root / directory / name
            if not path.is_file():
                continue
            xml = ET.parse(path).getroot()
            if xml.findall(".//Import") or any(t.attrib.get("AfterTargets") != "ComputeFilesToPublish" for t in xml.findall(".//Target")):
                raise ValueError(f"unsupported imported build target: {path.name}")
    # The verifier builds a project reference to this exact importer. Changed
    # reference metadata could alter its compiler settings; don't reuse it.
    verifier = ET.parse(root / "tools/OracleImporter.Tests/OracleImporter.Tests.csproj").getroot()
    refs = verifier.findall(".//ProjectReference")
    if (len(refs) != 1 or len(refs[0]) or set(refs[0].attrib) != {"Include"}
            or refs[0].attrib["Include"].replace("\\", "/") != "../OracleImporter/OracleImporter.csproj"):
        raise ValueError("unsupported importer verification project reference")


def compute_key(root):
    check_build_contract(root)
    result = subprocess.check_output(["dotnet", "msbuild", str(PROJECT), "-p:Optimize=true",
        "-getItem:Compile,EmbeddedResource,ProjectReference,PackageReference,Analyzer,AdditionalFiles,Reference,COMReference,NativeReference",
        "-getProperty:MSBuildSDKsPath"], cwd=root, text=True)
    evaluation = json.loads(result)
    evaluated = evaluation["Items"]
    sdk_path = Path(evaluation["Properties"]["MSBuildSDKsPath"]).resolve()
    analyzers = {}
    for item in evaluated["Analyzer"]:
        analyzer = Path(item["FullPath"]).resolve()
        relative = analyzer.relative_to(sdk_path).as_posix()
        analyzers[relative] = digest(analyzer)
    tracked = subprocess.check_output(["git", "ls-files", "-z"], cwd=root).decode().rstrip("\0").split("\0")
    config = {"schema": 1, "sdk": subprocess.check_output(["dotnet", "--version"], cwd=root, text=True).strip(),
              "runner_os": os.environ["ImageOS"], "runner_image": os.environ["ImageVersion"],
              "arch": os.environ["RUNNER_ARCH"], "analyzers": analyzers,
              "command": "Debug / Optimize=true / warnings-as-errors"}
    return fingerprint(root, evaluated, tracked, config)


def store(root, cache, key, commit):
    if not re.fullmatch(r"[0-9a-f]{64}", key) or not re.fullmatch(r"[0-9a-f]{40}", commit):
        raise ValueError("invalid importer input fingerprint or compile commit")
    cache.mkdir(parents=True, exist_ok=False)
    for name in FILES:
        shutil.copyfile(root / OUTPUT / name, cache / name)
    manifest = {"inputs": key, "compiled_commit": commit, "files": {name: digest(cache / name) for name in FILES}}
    (cache / "manifest.json").write_text(json.dumps(manifest, sort_keys=True) + "\n", encoding="ascii")


def restore(root, cache, key):
    data = json.loads((cache / "manifest.json").read_text(encoding="ascii"))
    if (data.get("inputs") != key or not re.fullmatch(r"[0-9a-f]{40}", data.get("compiled_commit", ""))
            or set(data.get("files", {})) != set(FILES)):
        raise ValueError("importer compiler cache identity mismatch")
    for name in FILES:
        if digest(cache / name) != data["files"][name]:
            raise ValueError(f"importer compiler cache corruption: {name}")
    (root / OUTPUT).mkdir(parents=True, exist_ok=True)
    for name in FILES:
        shutil.copyfile(cache / name, root / OUTPUT / name)
    return data["compiled_commit"]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=("key", "store", "restore"))
    parser.add_argument("--cache", type=Path)
    parser.add_argument("--key")
    parser.add_argument("--commit")
    args = parser.parse_args()
    root = Path.cwd()
    if args.mode == "key":
        try:
            print(compute_key(root))
        except (ValueError, KeyError, OSError, subprocess.SubprocessError, ET.ParseError) as error:
            print(f"Importer compiler cache unavailable; build normally: {error}", file=sys.stderr)
    elif args.mode == "store":
        store(root, args.cache, args.key, args.commit)
    else:
        print(f"Verified importer compiler cache from {restore(root, args.cache, args.key)} for {args.key}")


if __name__ == "__main__":
    main()
