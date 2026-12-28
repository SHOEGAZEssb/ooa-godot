#!/usr/bin/env bash
# Code-cache entries are verified using the ordinary allowlisted bundle format.
# Only a successful warnings-as-errors build may seed an entry.
set -euo pipefail
mode="$1"
root="$2"
cache="$3"
fingerprint="$4"
[[ "$fingerprint" =~ ^[0-9a-f]{64}$ ]] || { echo 'Invalid compiler input fingerprint' >&2; exit 2; }
tools="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
case "$mode" in
  store)
    commit="$5"
    bash "$tools/validation-code-bundle.sh" stage "$root" "$cache" "$commit"
    printf '%s\n' "$fingerprint" > "$cache/BUILD_INPUTS"
    ;;
  restore)
    printf '%s\n' "$fingerprint" | cmp - "$cache/BUILD_INPUTS"
    original_commit="$(cat -- "$cache/SOURCE_COMMIT")"
    # The bundle verifier checks the source commit and hashes of every exact
    # compiler output before writing anything into the current checkout.
    if [[ -f "$cache/GAME_BUILD_PROVENANCE" ]]; then
      export VALIDATION_GAME_TREE="$(cd "$root"; python3 "$tools/game-code-cache.py" tree-only)"
    fi
    if [[ -f "$cache/VALIDATION_REFERENCE_PROVENANCE" ]]; then
      export VALIDATION_REFERENCE_TREE="$(cd "$root"; python3 "$tools/validation-reference-cache.py" tree-only)"
    fi
    bash "$tools/validation-code-bundle.sh" restore "$root" "$cache" "$original_commit"
    echo "Verified warnings-as-errors compiler cache from $original_commit for $fingerprint"
    ;;
  *) echo "Usage: $0 store|restore PROJECT CACHE FINGERPRINT [COMMIT]" >&2; exit 2 ;;
esac
