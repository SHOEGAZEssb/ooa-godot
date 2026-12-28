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
    # Cache hits bind the identical compilation inputs to the current validation
    # commit, while preserving the original compilation commit in the manifest.
    if [[ $# -eq 6 ]]; then
      compiled_commit="$5"
      tree_fingerprint="$6"
      [[ "$compiled_commit" =~ ^[0-9a-f]{40}$ && "$tree_fingerprint" =~ ^[0-9a-f]{64}$ ]] || exit 2
      printf '%s\n%s\n' "$compiled_commit" "$tree_fingerprint" > "$bundle/BUILD_PROVENANCE"
      files+=(BUILD_PROVENANCE)
    elif [[ $# -ne 4 ]]; then exit 2; fi
    # A validation-only fresh build may use an independently verified game
    # assembly. Preserve the older game commit, rather than describing it as
    # newly compiled along with the validation assembly.
    if [[ -n "${VALIDATION_GAME_PROVENANCE:-}" ]]; then
      mapfile -t game_provenance < "$VALIDATION_GAME_PROVENANCE"
      [[ ${#game_provenance[@]} -eq 3 && "${game_provenance[0]}" =~ ^[0-9a-f]{40}$ &&
         "${game_provenance[1]}" =~ ^[0-9a-f]{64}$ && "${game_provenance[2]}" =~ ^[0-9a-f]{64}$ ]] || exit 2
      printf '%s\n' "${game_provenance[@]}" > "$bundle/GAME_BUILD_PROVENANCE"
      files+=(GAME_BUILD_PROVENANCE)
    fi
    (cd "$bundle" && sha256sum "${files[@]}" > SHA256SUMS)
    ;;
  restore)
    # Recompute the manifest for the allowlisted paths, rather than trusting
    # a downloaded manifest to select arbitrary filenames.
    if [[ -f "$bundle/BUILD_PROVENANCE" ]]; then files+=(BUILD_PROVENANCE); fi
    if [[ -f "$bundle/GAME_BUILD_PROVENANCE" ]]; then files+=(GAME_BUILD_PROVENANCE); fi
    (cd "$bundle" && sha256sum "${files[@]}" | cmp - SHA256SUMS)
    printf "%s\n" "$commit" | cmp - "$bundle/SOURCE_COMMIT"
    if [[ -f "$bundle/BUILD_PROVENANCE" ]]; then
      mapfile -t provenance < "$bundle/BUILD_PROVENANCE"
      [[ ${#provenance[@]} -eq 2 && "${provenance[0]}" =~ ^[0-9a-f]{40}$ && "${provenance[1]}" =~ ^[0-9a-f]{64}$ ]] || exit 2
      [[ "${5:-}" == "${provenance[1]}" ]] || { echo 'Cached compiler source tree does not match this checkout' >&2; exit 1; }
      echo "Verified compiled commit ${provenance[0]} for validation target $commit"
    fi
    if [[ -f "$bundle/GAME_BUILD_PROVENANCE" ]]; then
      mapfile -t game_provenance < "$bundle/GAME_BUILD_PROVENANCE"
      [[ ${#game_provenance[@]} -eq 3 && "${game_provenance[0]}" =~ ^[0-9a-f]{40}$ &&
         "${game_provenance[1]}" =~ ^[0-9a-f]{64}$ && "${game_provenance[2]}" =~ ^[0-9a-f]{64}$ ]] || exit 2
      [[ "${VALIDATION_GAME_TREE:-}" == "${game_provenance[1]}" ]] ||
        { echo 'Cached game compiler source tree does not match this checkout' >&2; exit 1; }
      echo "Verified game compiled commit ${game_provenance[0]} for validation target $commit"
    fi
    mkdir -p "$root/$game_dir" "$root/$validation_dir"
    for file in "${game[@]}"; do cp -- "$bundle/game/$file" "$root/$game_dir/$file"; done
    for file in "${validation[@]}"; do cp -- "$bundle/validation/$file" "$root/$validation_dir/$file"; done
    ;;
  *) echo "Usage: $0 stage|restore PROJECT_ROOT BUNDLE_DIR COMMIT" >&2; exit 2 ;;
esac
