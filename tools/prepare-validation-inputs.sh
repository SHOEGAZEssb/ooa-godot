#!/usr/bin/env bash
# ROM reconstruction and Godot's verified release install have independent inputs.
# Publish environment values only once both succeed, so no partial setup is usable.
set -euo pipefail
rom_env=$(mktemp "$RUNNER_TEMP/rom-env.XXXXXX")
godot_env=$(mktemp "$RUNNER_TEMP/godot-env.XXXXXX")
trap 'rm -f -- "$rom_env" "$godot_env"' EXIT
GITHUB_ENV="$rom_env" pwsh -NoLogo -NoProfile -File tools/prepare-validation-roms.ps1 &
rom_pid=$!
godot_pid=""
if [[ "${1:-false}" == true ]]; then
  GITHUB_ENV="$godot_env" bash tools/install-godot-linux.sh &
  godot_pid=$!
fi
status=0
wait "$rom_pid" || status=$?
if [[ -n "$godot_pid" ]]; then
  wait "$godot_pid" || status=$?
fi
if (( status != 0 )); then
  exit "$status"
fi
cat "$rom_env" "$godot_env" >> "$GITHUB_ENV"
