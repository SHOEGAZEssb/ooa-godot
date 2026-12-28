#!/usr/bin/env bash
set -euo pipefail
root=$(mktemp -d)
trap 'rm -rf -- "$root"' EXIT
export RUNNER_TEMP="$root/runner" GITHUB_ENV="$root/env" GITHUB_PATH="$root/path" GODOT_VERSION=test
mkdir -p "$RUNNER_TEMP" "$root/bin"
export PATH="$root/bin:$PATH"
export SYNC_DIR="$root"
export FAKE_ARCHIVE="$root/godot.zip" FAKE_SDK="$root/sdk.tar.gz"
# Both workers must reach a barrier before either can finish: this tests real
# overlap rather than assuming a short wall time on a busy runner.
cat > "$root/bin/pwsh" <<'MOCK'
#!/usr/bin/env bash
set -euo pipefail
: > "$SYNC_DIR/rom-ready"
for ((i=0;i<100;i++)); do [[ -f "$SYNC_DIR/sdk-ready" ]] && break; sleep .02; done
test -f "$SYNC_DIR/sdk-ready"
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
if [[ "$*" == *dotnet-sdk-10.0.405-linux-x64.tar.gz* ]]; then
  kind=sdk
  archive=$FAKE_SDK
else
  kind=godot
  archive=$FAKE_ARCHIVE
fi
: > "$SYNC_DIR/$kind-ready"
for ((i=0;i<100;i++)); do [[ -f "$SYNC_DIR/rom-ready" && -f "$SYNC_DIR/sdk-ready" ]] && break; sleep .02; done
test -f "$SYNC_DIR/rom-ready"
test -f "$SYNC_DIR/sdk-ready"
if [[ "${MOCK_EXPECT_GODOT:-true}" == true ]]; then
  for ((i=0;i<100;i++)); do [[ -f "$SYNC_DIR/godot-ready" ]] && break; sleep .02; done
  test -f "$SYNC_DIR/godot-ready"
fi
while (( $# )); do if [[ "$1" == -o ]]; then cp "$archive" "$2"; exit; fi; shift; done
exit 1
MOCK
# The real pinned archive was independently checked with sha512sum. The tiny
# fixture archive exercises the installer's control flow, not Microsoft's bytes.
cat > "$root/bin/sha512sum" <<'MOCK'
#!/usr/bin/env bash
set -euo pipefail
read -r hash file
test "$hash" = 04194d97c08e371b9a91fa0617ad23dc6b228d3f7c776201c01af1433d569f95f3f30c88c6617c3bbc70f54eb8b4c4333a8b02bdb3ec80fb684dce54e2a37da5
cmp "$file" "$FAKE_SDK"
[[ "${MOCK_HASH_FAIL:-false}" != true ]]
MOCK
mkdir "$root/sdk"
cat > "$root/sdk/dotnet" <<'MOCK'
#!/usr/bin/env bash
set -euo pipefail
test "$DOTNET_ROOT" = "$(dirname "$0")"
case "$1" in
  --version) echo "${MOCK_SDK_VERSION:-10.0.405}" ;;
  --list-runtimes)
    echo "Microsoft.NETCore.App ${MOCK_RUNTIME_VERSION:-10.0.16} [$DOTNET_ROOT/shared/Microsoft.NETCore.App]"
    echo "Microsoft.AspNetCore.App 10.0.16 [$DOTNET_ROOT/shared/Microsoft.AspNetCore.App]" ;;
  nuget)
    test "$1 $2 $3" = 'nuget add source'
    test -d "$4"
    test "$DOTNET_ROOT" = "$RUNNER_TEMP/dotnet-10.0.405"
    [[ "${MOCK_DOTNET_FAIL:-false}" != true ]] ;;
  *) exit 1 ;;
esac
MOCK
chmod +x "$root/sdk/dotnet"
tar -czf "$FAKE_SDK" -C "$root/sdk" dotnet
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
reset() { rm -rf "$RUNNER_TEMP/godot" "$RUNNER_TEMP/dotnet-10.0.405" "$root/rom-ready" "$root/godot-ready" "$root/sdk-ready"; : > "$GITHUB_ENV"; : > "$GITHUB_PATH"; }
reset
bash tools/prepare-validation-inputs.sh true
grep -Fx 'ORACLES_ROM=/tmp/ages.gbc' "$GITHUB_ENV"
grep -Fx "DOTNET_ROOT=$RUNNER_TEMP/dotnet-10.0.405" "$GITHUB_ENV"
grep -Fx "$RUNNER_TEMP/dotnet-10.0.405" "$GITHUB_PATH"
grep -Fx "GODOT_CONSOLE=$RUNNER_TEMP/godot/Godot_vtest_mono_linux_x86_64/Godot_vtest_mono_linux.x86_64" "$GITHUB_ENV"
reset
if MOCK_ROM_FAIL=true bash tools/prepare-validation-inputs.sh true; then exit 1; fi
test ! -s "$GITHUB_ENV"
test ! -s "$GITHUB_PATH"
reset
if MOCK_DOTNET_FAIL=true bash tools/prepare-validation-inputs.sh true; then exit 1; fi
test ! -s "$GITHUB_ENV"
test ! -s "$GITHUB_PATH"
reset
if GODOT_ARCHIVE_SHA256=$(printf '%064d' 0) bash tools/prepare-validation-inputs.sh true; then exit 1; fi
test ! -s "$GITHUB_ENV"
test ! -s "$GITHUB_PATH"
reset
if MOCK_HASH_FAIL=true bash tools/prepare-validation-inputs.sh true; then exit 1; fi
test ! -s "$GITHUB_ENV"
test ! -s "$GITHUB_PATH"
test ! -e "$RUNNER_TEMP/dotnet-10.0.405"
reset
if MOCK_SDK_VERSION=10.0.404 bash tools/prepare-validation-inputs.sh true; then exit 1; fi
test ! -s "$GITHUB_ENV"
test ! -s "$GITHUB_PATH"
reset
if MOCK_RUNTIME_VERSION=10.0.15 bash tools/prepare-validation-inputs.sh true; then exit 1; fi
test ! -s "$GITHUB_ENV"
test ! -s "$GITHUB_PATH"
reset
MOCK_EXPECT_GODOT=false bash tools/prepare-validation-inputs.sh false
grep -Fx 'ORACLES_ROM=/tmp/ages.gbc' "$GITHUB_ENV"
grep -Fx "DOTNET_ROOT=$RUNNER_TEMP/dotnet-10.0.405" "$GITHUB_ENV"
grep -Fx "$RUNNER_TEMP/dotnet-10.0.405" "$GITHUB_PATH"
! grep -q '^GODOT_CONSOLE=' "$GITHUB_ENV"
test ! -f "$root/godot-ready"
echo 'Independent setup overlap, exact hash, optional Godot, and failure propagation passed.'
