#!/usr/bin/env python3
"""Exact validation compiler inputs after a verified game reference build."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys

PROJECT = Path('validation/oracles.validation.csproj')
REFERENCE = Path('.godot/mono/temp/obj/Debug/ref/oracles.dll')
OUTPUT = Path('validation/bin/Debug/net10.0')
FILES = ('oracles.validation.dll', 'oracles.validation.pdb', 'oracles.validation.deps.json')
CONTRACT = {
    b'oracles.csproj': b'0bfd62e7954b96a4ce5a76c49677d9f01c651212',
    b'Directory.Build.targets': b'f4c05f3dc93a1cdca94a7a5fa57cddfe1ace4067',
    b'validation/oracles.validation.csproj': b'5576ccda2b352bd901fa5e25e99b89ebc6e2787a',
}
ROOT_BUILD_INPUTS = {b'directory.build.props', b'directory.build.targets', b'directory.build.rsp',
                     b'directory.packages.props', b'msbuild.rsp'}
PROPERTIES = ('TargetFramework', 'GodotProjectDir', 'DefineConstants', 'LangVersion', 'Nullable', 'Optimize',
              'Deterministic', 'GodotDisabledSourceGenerators', 'MSBuildSDKsPath', 'MSBuildAllProjects',
              'ProjectAssetsFile', 'IncludeSourceRevisionInInformationalVersion', 'UseGameReferenceAssembly')
ITEMS = ('Compile', 'EmbeddedResource', 'ProjectReference', 'PackageReference', 'Analyzer', 'AdditionalFiles',
         'Reference', 'ReferencePath', 'COMReference', 'NativeReference', 'EditorConfigFiles')


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def source_tree(entries):
    tracked = {}
    selected = []
    for entry in entries.split(b'\0'):
        if not entry:
            continue
        metadata, path = entry.split(b'\t', 1)
        tracked[path] = tuple(metadata.split())
        if path not in CONTRACT and (path.lower() in ROOT_BUILD_INPUTS or
                path.startswith(b'validation/') and Path(path.decode()).name.lower().encode() in ROOT_BUILD_INPUTS):
            raise ValueError(f'unreviewed validation build input: {path.decode()}')
        if path.startswith(b'src/') and path.endswith(b'.cs'):
            continue
        if path.startswith(b'tools/tas_replay/') and path.endswith(b'.py'):
            continue
        selected.append(entry)
    for path, sha in CONTRACT.items():
        if tracked.get(path) != (b'100644', b'blob', sha):
            raise ValueError(f'validation reference contract changed: {path.decode()}')
    h = hashlib.sha256(b'validation-reference-source-v1')
    for entry in selected:
        h.update(b'\0' + entry)
    return h.hexdigest(), tracked


def closure(root, evaluation, tracked):
    items, props = evaluation['Items'], evaluation['Properties']
    if any(items[k] for k in ('EmbeddedResource', 'AdditionalFiles', 'COMReference', 'NativeReference')):
        raise ValueError('unsupported validation build item')
    refs = items['ProjectReference']
    if len(refs) != 1 or Path(refs[0]['FullPath']).resolve() != (root / 'oracles.csproj').resolve() or refs[0]['ReferenceOutputAssembly'] != 'false':
        raise ValueError('unsupported validation project reference')
    packages = [(i['Identity'], i['Version']) for i in items['PackageReference']]
    if packages != [('GodotSharp','4.8.0'), ('Godot.SourceGenerators','4.8.0')]:
        raise ValueError('unsupported validation packages')
    expected = {p.decode() for p in tracked if p.startswith(b'validation/') and p.endswith(b'.cs')}
    actual = [Path(i['FullPath']).resolve().relative_to(root.resolve()).as_posix() for i in items['Compile']]
    if len(actual) != len(expected) or set(actual) != expected or any(i.get('Link') for i in items['Compile']):
        raise ValueError('validation compile item closure differs from tracked source')
    ref = (root / REFERENCE).resolve()
    resolved = [Path(i['FullPath']).resolve() for i in items['ReferencePath']]
    if resolved.count(ref) != 1 or any(p.name == 'oracles.dll' and p != ref for p in resolved):
        raise ValueError('validation compiler must use exact game reference')
    if props.get('UseGameReferenceAssembly') != 'true' or props.get('IncludeSourceRevisionInInformationalVersion') != 'false':
        raise ValueError('unexpected validation compiler settings')
    # The current projects and source generator are audited; retain item order,
    # explicit alias/interop metadata and exact bytes of all resolved inputs.
    inputs = {}
    for kind in ('ReferencePath','Analyzer','EditorConfigFiles'):
        inputs[kind] = [(str(Path(i['FullPath']).resolve()), digest(Path(i['FullPath'])),
                         i.get('Aliases',''), i.get('EmbedInteropTypes',''), i.get('Private','')) for i in items[kind]]
    assets = Path(props['ProjectAssetsFile'])
    return {'compile': actual, 'inputs': inputs, 'properties': props, 'project_assets': digest(assets), 'reference': digest(ref)}


def current_tree(root, require_clean_untracked=True):
    subprocess.run(['git','diff','--quiet','HEAD','--'], cwd=root, check=True)
    for directory in (root, root / 'validation'):
        for child in directory.iterdir():
            path = child.relative_to(root).as_posix().encode()
            if child.name.lower().encode() in ROOT_BUILD_INPUTS and path not in CONTRACT:
                raise ValueError(f'unreviewed validation build input: {path.decode()}')
    untracked = subprocess.check_output(['git','ls-files','--others','--exclude-standard','-z','--'],cwd=root)
    if require_clean_untracked and untracked:
        raise ValueError('untracked compiler inputs in checkout')
    return subprocess.check_output(['git','ls-tree','-r','-z','--full-tree','HEAD'],cwd=root)


def compute_key(root):
    projection, tracked = source_tree(current_tree(root))
    output = subprocess.check_output(['dotnet','msbuild',str(PROJECT),'-t:ResolveReferences','-p:BuildProjectReferences=false',
        '-p:Optimize=true','-p:UseGameReferenceAssembly=true','-p:IncludeSourceRevisionInInformationalVersion=false',
        '-getItem:'+','.join(ITEMS), '-getProperty:'+','.join(PROPERTIES)],cwd=root,text=True)
    data = closure(root,json.loads(output),tracked)
    data.update(schema=1, projection=projection, sdk=subprocess.check_output(['dotnet','--version'],cwd=root,text=True).strip(),
                runner_os=os.environ['ImageOS'], runner_image=os.environ['ImageVersion'], arch=os.environ['RUNNER_ARCH'],
                godot_archive=os.environ['GODOT_ARCHIVE_SHA256'], command='Debug / Rebuild / Optimize=true / Reference=true / stable informational / warnings-as-errors')
    return hashlib.sha256(json.dumps(data,sort_keys=True).encode()).hexdigest(), projection, data['reference']


def valid_hash(value, length):
    return isinstance(value, str) and re.fullmatch(r"[0-9a-f]{" + str(length) + "}", value) is not None


def store(root, cache, identity, commit):
    key, projection, reference = identity
    if not all(valid_hash(value, 64) for value in identity) or not valid_hash(commit, 40):
        raise ValueError("invalid validation compiler identity")
    cache.mkdir(parents=True, exist_ok=False)
    for name in FILES:
        shutil.copyfile(root / OUTPUT / name, cache / name)
    manifest = {"schema": 1, "inputs": key, "projection": projection, "reference": reference,
                "compiled_commit": commit, "files": {name: digest(cache / name) for name in FILES}}
    (cache / "manifest.json").write_text(json.dumps(manifest, sort_keys=True) + "\n", encoding="ascii")


def restore(root, cache, identity):
    key, projection, reference = identity
    manifest = json.loads((cache / "manifest.json").read_text(encoding="ascii"))
    if (manifest.get("schema") != 1 or manifest.get("inputs") != key
            or manifest.get("projection") != projection or manifest.get("reference") != reference
            or not valid_hash(manifest.get("compiled_commit"), 40) or set(manifest.get("files", {})) != set(FILES)):
        raise ValueError("validation reference cache identity mismatch")
    if digest(root / REFERENCE) != reference:
        raise ValueError("current reference assembly changed before restore")
    for name in FILES:
        if digest(cache / name) != manifest["files"][name]:
            raise ValueError(f"validation reference cache corruption: {name}")
    (root / OUTPUT).mkdir(parents=True, exist_ok=True)
    for name in FILES:
        shutil.copyfile(cache / name, root / OUTPUT / name)
    return manifest["compiled_commit"]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=("key", "tree-only", "store", "restore"))
    parser.add_argument("--cache", type=Path)
    parser.add_argument("--key")
    parser.add_argument("--commit")
    parser.add_argument("--provenance", type=Path)
    args = parser.parse_args()
    root = Path.cwd()
    if args.mode in ("key", "tree-only"):
        try:
            if args.mode == "key":
                print(compute_key(root)[0])
            else:
                print(source_tree(current_tree(root, require_clean_untracked=False))[0])
        except (ValueError, KeyError, OSError, subprocess.SubprocessError) as error:
            print(f"Validation reference cache unavailable; build normally: {error}", file=sys.stderr)
        return
    identity = compute_key(root)
    key, projection, reference = identity
    if key != args.key:
        raise ValueError("validation compiler inputs changed")
    if args.mode == "store":
        store(root, args.cache, identity, args.commit)
    else:
        original = restore(root, args.cache, identity)
        args.provenance.write_text(f"{original}\n{projection}\n{reference}\n{key}\n", encoding="ascii")
        print(f"Verified validation reference compiler cache from {original} for {key}")


if __name__ == "__main__":
    main()
