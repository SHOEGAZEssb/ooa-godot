#!/usr/bin/env bash
# ROM reconstruction, the pinned SDK and Godot have independent inputs.
# Publish environment values only once all succeed, so no partial setup is usable.
set -euo pipefail
rom_env=$(mktemp "$RUNNER_TEMP/rom-env.XXXXXX")
godot_env=$(mktemp "$RUNNER_TEMP/godot-env.XXXXXX")
trap 'rm -f -- "$rom_env" "$godot_env"' EXIT
GITHUB_ENV="$rom_env" pwsh -NoLogo -NoProfile -File tools/prepare-validation-roms.ps1 &
rom_pid=$!
bash tools/install-dotnet-linux.sh &
sdk_pid=$!
godot_pid=""
if [[ "${1:-false}" == true ]]; then
  GITHUB_ENV="$godot_env" bash tools/install-godot-linux.sh GODOT_CONSOLE extract-only &
  godot_pid=$!
fi
status=0
wait "$rom_pid" || status=$?
wait "$sdk_pid" || status=$?
if [[ -n "$godot_pid" ]]; then
  wait "$godot_pid" || status=$?
fi
if (( status != 0 )); then
  exit "$status"
fi
export DOTNET_ROOT="$RUNNER_TEMP/dotnet-10.0.405"
export PATH="$DOTNET_ROOT:$PATH"
if [[ -n "$godot_pid" ]]; then
  dotnet nuget add source "$RUNNER_TEMP/godot/Godot_v${GODOT_VERSION}_mono_linux_x86_64/GodotSharp/Tools/nupkgs" --name pinned-godot
fi
printf 'DOTNET_ROOT=%s\n' "$DOTNET_ROOT" >> "$GITHUB_ENV"
cat "$rom_env" "$godot_env" >> "$GITHUB_ENV"
printf '%s\n' "$DOTNET_ROOT" >> "$GITHUB_PATH"
