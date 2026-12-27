#!/usr/bin/env bash
# Share only compiler outputs. No imported assets, ROM, BIOS or emulator traces.
set -euo pipefail

mode="$1"
root="$2"
bundle="$3"
commit="$4"
[[ "$commit" =~ ^[0-9a-f]{40}$ ]] || { echo "Invalid source commit" >&2; exit 2; }
game_dir=".godot/mono/temp/bin/Debug"
validation_dir="validation/bin/Debug/net10.0"
game=(oracles.dll oracles.pdb oracles.deps.json oracles.runtimeconfig.json GodotSharp.dll GodotSharpEditor.dll)
validation=(oracles.validation.dll oracles.validation.pdb oracles.validation.deps.json)
files=(SOURCE_COMMIT)
for file in "${game[@]}"; do files+=("game/$file"); done
for file in "${validation[@]}"; do files+=("validation/$file"); done

case "$mode" in
  stage)
    if [[ -e "$bundle" ]]; then echo "Bundle directory must be new: $bundle" >&2; exit 1; fi
    mkdir -p "$bundle/game" "$bundle/validation"
    for file in "${game[@]}"; do cp -- "$root/$game_dir/$file" "$bundle/game/$file"; done
    for file in "${validation[@]}"; do cp -- "$root/$validation_dir/$file" "$bundle/validation/$file"; done
    printf "%s\n" "$commit" > "$bundle/SOURCE_COMMIT"
    (cd "$bundle" && sha256sum "${files[@]}" > SHA256SUMS)
    ;;
  restore)
    # Recompute the manifest for the allowlisted paths, rather than trusting
    # a downloaded manifest to select arbitrary filenames.
    (cd "$bundle" && sha256sum "${files[@]}" | cmp - SHA256SUMS)
    printf "%s\n" "$commit" | cmp - "$bundle/SOURCE_COMMIT"
    mkdir -p "$root/$game_dir" "$root/$validation_dir"
    for file in "${game[@]}"; do cp -- "$bundle/game/$file" "$root/$game_dir/$file"; done
    for file in "${validation[@]}"; do cp -- "$bundle/validation/$file" "$root/$validation_dir/$file"; done
    ;;
  *) echo "Usage: $0 stage|restore PROJECT_ROOT BUNDLE_DIR COMMIT" >&2; exit 2 ;;
esac
