#!/usr/bin/env bash
# Verify the exact editor release before exposing the executable and NuGet source.
set -euo pipefail
archive="$RUNNER_TEMP/godot.zip"
curl --fail --location --silent --show-error --retry 3 \
  "https://github.com/godotengine/godot-builds/releases/download/$GODOT_VERSION/Godot_v${GODOT_VERSION}_mono_linux_x86_64.zip" -o "$archive"
echo "$GODOT_ARCHIVE_SHA256  $archive" | sha256sum --check
unzip -q "$archive" -d "$RUNNER_TEMP/godot"
folder="$RUNNER_TEMP/godot/Godot_v${GODOT_VERSION}_mono_linux_x86_64"
godot="$folder/Godot_v${GODOT_VERSION}_mono_linux.x86_64"
test -x "$godot"
if [[ "${2:-}" != extract-only ]]; then
  dotnet nuget add source "$folder/GodotSharp/Tools/nupkgs" --name pinned-godot
fi
printf '%s=%s\n' "${1:-GODOT_CONSOLE}" "$godot" >> "$GITHUB_ENV"
