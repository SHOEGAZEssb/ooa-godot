#!/usr/bin/env bash
# Synthetic compiler outputs exercise exact file allowlisting and tamper rejection.
set -euo pipefail

tools="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
root="$(mktemp -d)"
trap 'rm -rf -- "$root"' EXIT
source="$root/source"
bundle="$root/bundle"
commit=0123456789abcdef0123456789abcdef01234567
restored="$root/restore"
game_dir=".godot/mono/temp/bin/Debug"
validation_dir="validation/bin/Debug/net10.0"
mkdir -p "$source/$game_dir" "$source/$validation_dir"
for file in oracles.dll oracles.pdb oracles.deps.json oracles.runtimeconfig.json GodotSharp.dll GodotSharpEditor.dll; do
  printf '%s' "$file" > "$source/$game_dir/$file"
done
for file in oracles.validation.dll oracles.validation.pdb oracles.validation.deps.json; do
  printf '%s' "$file" > "$source/$validation_dir/$file"
done
# This is a dummy file, not cartridge data.
printf 'exclude me' > "$source/$game_dir/excluded.gbc"
bash "$tools/validation-code-bundle.sh" stage "$source" "$bundle" "$commit"
[[ "$(find "$bundle" -type f | wc -l)" -eq 11 ]]
[[ ! -e "$bundle/game/excluded.gbc" ]]
bash "$tools/validation-code-bundle.sh" restore "$restored" "$bundle" "$commit"
rm "$source/$game_dir/excluded.gbc"
diff -r "$source" "$restored"

# A content-addressed compiler cache can be restored only for the precise input
# fingerprint, then staged with the current run's source-commit binding.
fingerprint=$(printf '%064d' 1)
new_fingerprint=$(printf '%064d' 2)
cached="$root/cache"
cache_restored="$root/cache-restored"
rebound="$root/rebound"
new_commit=1123456789abcdef0123456789abcdef01234567
bash "$tools/validation-code-cache.sh" store "$source" "$cached" "$fingerprint" "$commit"
bash "$tools/validation-code-cache.sh" restore "$cache_restored" "$cached" "$fingerprint"
diff -r "$source" "$cache_restored"
if bash "$tools/validation-code-cache.sh" restore "$root/no-cache" "$cached" "$new_fingerprint"; then
  echo 'Unexpectedly accepted a different compiler fingerprint.' >&2; exit 1
fi
[[ ! -e "$root/no-cache" ]]
bash "$tools/validation-code-bundle.sh" stage "$cache_restored" "$rebound" "$new_commit" "$commit" "$fingerprint"
if bash "$tools/validation-code-bundle.sh" restore "$root/no-cache" "$rebound" "$new_commit" "$new_fingerprint"; then
  echo 'Unexpectedly accepted a cached artifact for a different source tree.' >&2; exit 1
fi
[[ ! -e "$root/no-cache" ]]
bash "$tools/validation-code-bundle.sh" restore "$root/new-commit" "$rebound" "$new_commit" "$fingerprint"
diff -r "$source" "$root/new-commit"
printf '%s\n%s\n' "$commit" "$fingerprint" | cmp - "$rebound/BUILD_PROVENANCE"
printf 'tamper' >> "$cached/game/oracles.dll"
if bash "$tools/validation-code-cache.sh" restore "$root/no-cache" "$cached" "$fingerprint"; then
  echo 'Unexpectedly accepted corrupted cached compiler output.' >&2; exit 1
fi
[[ ! -e "$root/no-cache" ]]

# A freshly compiled validation assembly may legitimately link an earlier
# game assembly. Keep both origins and prove the projected game tree before
# restoring any binary.
game_tree=$(printf '%064d' 3)
game_key=$(printf '%064d' 4)
game_commit=2123456789abcdef0123456789abcdef01234567
printf '%s\n%s\n%s\n' "$game_commit" "$game_tree" "$game_key" > "$root/game-provenance"
split="$root/split"
VALIDATION_GAME_PROVENANCE="$root/game-provenance" bash "$tools/validation-code-bundle.sh" stage "$source" "$split" "$new_commit"
cmp "$root/game-provenance" "$split/GAME_BUILD_PROVENANCE"
if VALIDATION_GAME_TREE="$new_fingerprint" bash "$tools/validation-code-bundle.sh" restore "$root/no-game" "$split" "$new_commit"; then
  echo 'Unexpectedly accepted a different game source tree.' >&2; exit 1
fi
[[ ! -e "$root/no-game" ]]
VALIDATION_GAME_TREE="$game_tree" bash "$tools/validation-code-bundle.sh" restore "$root/game-restored" "$split" "$new_commit"
diff -r "$source" "$root/game-restored"
printf 'tamper' >> "$split/GAME_BUILD_PROVENANCE"
if VALIDATION_GAME_TREE="$game_tree" bash "$tools/validation-code-bundle.sh" restore "$root/no-game" "$split" "$new_commit"; then
  echo 'Unexpectedly accepted modified game provenance.' >&2; exit 1
fi
[[ ! -e "$root/no-game" ]]

# Independently reused validation must bind the current game reference bytes,
# projected validation source and original validation compilation provenance.
refsource="$root/refsource"
cp -r "$source" "$refsource"
refpath=".godot/mono/temp/obj/Debug/ref/oracles.dll"
mkdir -p "$refsource/$(dirname "$refpath")"
printf 'reference assembly, not runtime' > "$refsource/$refpath"
reference_hash=$(sha256sum "$refsource/$refpath" | cut -d' ' -f1)
validation_tree=$(printf '%064d' 5)
validation_key=$(printf '%064d' 6)
printf '%s\n%s\n%s\n%s\n' "$commit" "$validation_tree" "$reference_hash" "$validation_key" > "$root/reference-provenance"
refbundle="$root/refbundle"
VALIDATION_REFERENCE_PROVENANCE="$root/reference-provenance" bash "$tools/validation-code-bundle.sh" stage "$refsource" "$refbundle" "$new_commit"
cmp "$root/reference-provenance" "$refbundle/VALIDATION_REFERENCE_PROVENANCE"
if VALIDATION_REFERENCE_TREE="$new_fingerprint" bash "$tools/validation-code-bundle.sh" restore "$root/no-ref" "$refbundle" "$new_commit"; then
  echo 'Unexpectedly accepted a different validation source tree.' >&2; exit 1
fi
[[ ! -e "$root/no-ref" ]]
VALIDATION_REFERENCE_TREE="$validation_tree" bash "$tools/validation-code-bundle.sh" restore "$root/ref-restored" "$refbundle" "$new_commit"
diff -r "$refsource" "$root/ref-restored"
printf 'tamper' >> "$refbundle/reference/oracles.dll"
if VALIDATION_REFERENCE_TREE="$validation_tree" bash "$tools/validation-code-bundle.sh" restore "$root/no-ref" "$refbundle" "$new_commit"; then
  echo 'Unexpectedly accepted modified reference assembly.' >&2; exit 1
fi
[[ ! -e "$root/no-ref" ]]

# Preexisting directories must not be uploaded, even when valid outputs exist.
if bash "$tools/validation-code-bundle.sh" stage "$source" "$bundle" "$commit"; then
  echo 'Unexpectedly accepted a preexisting bundle directory.' >&2
  exit 1
fi

if bash "$tools/validation-code-bundle.sh" restore "$restored" "$bundle" 1123456789abcdef0123456789abcdef01234567; then
  echo 'Unexpectedly accepted a build from a different commit.' >&2
  exit 1
fi

printf 'tamper' >> "$bundle/game/oracles.dll"
if bash "$tools/validation-code-bundle.sh" restore "$restored" "$bundle" "$commit"; then
  echo 'Unexpectedly accepted corrupted compiler output.' >&2
  exit 1
fi
diff -r "$source" "$restored"
echo 'Code-only bundle allowlist, round-trip, commit identity and corruption checks passed.'
