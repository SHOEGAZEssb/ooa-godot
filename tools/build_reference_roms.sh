#!/usr/bin/env bash
# Build the two ROMs used by the clean-room importer. Keep all output local.
set -euo pipefail

root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
path=external/oracles-disasm
source="$root/$path"
jobs="${JOBS:-8}"

if [[ ! -f "$source/Makefile" ]]; then
    echo "Initialize $path: git submodule update --init -- $path" >&2
    exit 1
fi

if ! read -r mode expected stage recorded < <(git -C "$root" ls-files --stage -- "$path") ||
   [[ "$mode" != 160000 || "$stage" != 0 || "$recorded" != "$path" ||
      "$(git -C "$source" rev-parse HEAD)" != "$expected" ]]; then
    echo "Use the recorded disassembly commit: git submodule update --init -- $path" >&2
    exit 1
fi

if [[ ! "$jobs" =~ ^[1-9][0-9]*$ ]]; then
    echo "JOBS must be a positive integer." >&2
    exit 1
fi

for tool in make python3 wla-gb wlalink; do
    if ! command -v "$tool" >/dev/null; then
        echo "Missing $tool. Install GNU Make, Python with PyYAML, and WLA-DX 10.6." >&2
        exit 1
    fi
done
if ! python3 -c 'import yaml'; then
    echo "The reference build needs PyYAML in the active Python environment." >&2
    exit 1
fi

printf 'Disassembly: %s\n' "$expected"
make -C "$source" -j "$jobs" BUILD_VANILLA=true
python3 - "$source" <<'PY'
from hashlib import sha256
from pathlib import Path
import sys

source = Path(sys.argv[1])
expected = {
    "ages": "0b56b78a9e45452e98c33edd111234931f1e034dc097f6f23082eb8db6055474",
    "seasons": "db45c29f56ab7f15d5b41a46dcb4c91976b9ba4707343ef154d5349e7d5d865b",
}
for game, digest in expected.items():
    rom = source / f"{game}.gbc"
    symbols = rom.with_suffix(".sym")
    if not rom.is_file() or not symbols.is_file() or symbols.stat().st_size == 0:
        raise SystemExit(f"{game}: expected both {rom.name} and {symbols.name}.")
    if sha256(rom.read_bytes()).hexdigest() != digest:
        raise SystemExit(f"{game}: ROM checksum differs from the reference; rebuild with stock WLA-DX 10.6.")
    print(f"{game}: ROM checksum verified, matching symbol file present", flush=True)
PY
