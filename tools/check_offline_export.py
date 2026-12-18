"""Verify the data boundary in Godot 4.8 exports, including nested macOS packs."""

import io
from pathlib import Path
import struct
import sys
import zipfile


def pack_paths(stream):
    # Godot PCK v4 stores the directory offset after the file base.
    magic, version, directory = struct.unpack("<4sI24xQ", stream.read(40))
    if magic != b"GDPC" or version != 4:
        raise ValueError("Expected a Godot v4 pack directory")
    stream.seek(directory)
    count, = struct.unpack("<I", stream.read(4))
    for _ in range(count):
        length, = struct.unpack("<I", stream.read(4))
        yield stream.read(length).rstrip(b"\0").decode("utf-8")
        # offset, size, MD5, flags
        struct.unpack("<QQ16sI", stream.read(36))


def resource_paths(path):
    if path.suffix == ".pck":
        with path.open("rb") as stream:
            yield from pack_paths(stream)
        return
    with zipfile.ZipFile(path) as archive:
        for name in archive.namelist():
            if name.endswith(".pck"):
                yield from pack_paths(io.BytesIO(archive.read(name)))
            elif path.suffix == ".apk" and name.startswith("assets/"):
                yield name.removeprefix("assets/")
            else:
                yield name


def check(path):
    names = list(resource_paths(path))
    if names.count("assets/offline.contract") != 1:
        raise ValueError(f"{path} requires one native import contract")
    # Godot 4.8 loses the Seasons Game enum when converting these scenes to binary.
    for scene in ("scenes/launcher/game_select.tscn", "scenes/seasons/gameplay.tscn"):
        if scene not in names:
            raise ValueError(f"{path} requires the original text scene {scene}")
    for name in names:
        lower = name.lower()
        if (lower.startswith(("assets/oracle/", "external/", "tools/", "validation/"))
                or lower.endswith((".recipe", ".gbc", ".sym", ".2bpp", ".tsv", ".png.bin", "sound_data.bin"))
                or (lower.startswith(".godot/imported/") and not lower.startswith(".godot/imported/setup.svg-"))):
            raise ValueError(f"Unexpected export entry in {path}: {name}")
    print(f"Checked {len(names)} entries in {path}")


if __name__ == "__main__":
    for argument in sys.argv[1:]:
        check(Path(argument))
