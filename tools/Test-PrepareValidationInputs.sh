#!/usr/bin/env bash
set -euo pipefail
root=$(mktemp -d)
trap 'rm -rf -- "$root"' EXIT
export RUNNER_TEMP="$root/runner" GITHUB_ENV="$root/env" GODOT_VERSION=test
mkdir -p "$RUNNER_TEMP" "$root/bin"
export PATH="$root/bin:$PATH"
export SYNC_DIR="$root"
export FAKE_ARCHIVE="$root/godot.zip"
# Both workers must reach a barrier before either can finish: this tests real
# overlap rather than assuming a short wall time on a busy runner.
cat > "$root/bin/pwsh" <<'MOCK'
#!/usr/bin/env bash
set -euo pipefail
: > "$SYNC_DIR/rom-ready"
if [[ "${MOCK_EXPECT_GODOT:-true}" == true ]]; then
  for ((i=0;i<100;i++)); do [[ -f "$SYNC_DIR/godot-ready" ]] && break; sleep .02; done
  test -f "$SYNC_DIR/godot-ready"
fi
printf 'OOA_ROM_BUILD_BASH=/usr/bin/bash\nORACLES_ROM=/tmp/ages.gbc\n' >> "$GITHUB_ENV"
[[ "${MOCK_ROM_FAIL:-false}" != true ]]
MOCK
cat > "$root/bin/curl" <<'MOCK'
#!/usr/bin/env bash
set -euo pipefail
: > "$SYNC_DIR/godot-ready"
for ((i=0;i<100;i++)); do [[ -f "$SYNC_DIR/rom-ready" ]] && break; sleep .02; done
test -f "$SYNC_DIR/rom-ready"
while (( $# )); do if [[ "$1" == -o ]]; then cp "$FAKE_ARCHIVE" "$2"; exit; fi; shift; done
exit 1
MOCK
cat > "$root/bin/dotnet" <<'MOCK'
#!/usr/bin/env bash
set -euo pipefail
test "$1 $2 $3" = 'nuget add source'
test -d "$4"
[[ "${MOCK_DOTNET_FAIL:-false}" != true ]]
MOCK
chmod +x "$root/bin/"*
python3 - <<'PY'
import os, stat, zipfile
with zipfile.ZipFile(os.environ['FAKE_ARCHIVE'], 'w') as archive:
    base = 'Godot_vtest_mono_linux_x86_64/'
    info = zipfile.ZipInfo(base + 'Godot_vtest_mono_linux.x86_64')
    info.create_system = 3
    info.external_attr = (stat.S_IFREG | 0o755) << 16
    archive.writestr(info, '#!/bin/sh\n')
    archive.writestr(base + 'GodotSharp/Tools/nupkgs/package', 'synthetic')
PY
export GODOT_ARCHIVE_SHA256=$(sha256sum "$FAKE_ARCHIVE" | cut -d' ' -f1)
reset() { rm -rf "$RUNNER_TEMP/godot" "$root/rom-ready" "$root/godot-ready"; : > "$GITHUB_ENV"; }
reset
bash tools/prepare-validation-inputs.sh true
grep -Fx 'ORACLES_ROM=/tmp/ages.gbc' "$GITHUB_ENV"
grep -Fx "GODOT_CONSOLE=$RUNNER_TEMP/godot/Godot_vtest_mono_linux_x86_64/Godot_vtest_mono_linux.x86_64" "$GITHUB_ENV"
reset
if MOCK_ROM_FAIL=true bash tools/prepare-validation-inputs.sh true; then exit 1; fi
test ! -s "$GITHUB_ENV"
reset
if MOCK_DOTNET_FAIL=true bash tools/prepare-validation-inputs.sh true; then exit 1; fi
test ! -s "$GITHUB_ENV"
reset
if GODOT_ARCHIVE_SHA256=$(printf '%064d' 0) bash tools/prepare-validation-inputs.sh true; then exit 1; fi
test ! -s "$GITHUB_ENV"
reset
MOCK_EXPECT_GODOT=false bash tools/prepare-validation-inputs.sh false
grep -Fx 'ORACLES_ROM=/tmp/ages.gbc' "$GITHUB_ENV"
! grep -q '^GODOT_CONSOLE=' "$GITHUB_ENV"
test ! -f "$root/godot-ready"
echo 'Independent setup overlap, exact hash, optional Godot, and failure propagation passed.'
