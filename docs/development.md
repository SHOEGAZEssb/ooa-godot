# Development

## Requirements

- Godot 4.8 with .NET support, with its executable directory on `PATH`
- .NET 10 SDK and PowerShell
- The pinned vanilla `external/oracles-disasm` Git submodule
- Windows: MSYS2 with `git`, `make`, `python`, `python-yaml`, `curl` and `unzip`.
  Install these in an MSYS2 shell with
  `pacman -S --needed git make python python-yaml curl unzip`.
- Linux: Bash, Git, Make, Python 3 with PyYAML, and WLA-DX 10.6 (`wla-gb`
  and `wlalink` on `PATH`). Windows downloads and verifies the pinned WLA-DX
  archive automatically.

Initialize the disassembly with `git submodule update --init --recursive`, or
clone this repository with `--recurse-submodules`.

Run commands from the repository root. Paths below are relative to that root:

```text
Repository:     .
Disassembly:    external/oracles-disasm
```

Add the Godot executable's directory to `PATH`. The examples use the Windows
.NET console executable's original name,
`Godot_v4.8-stable_mono_win64_console.exe`. On other platforms, substitute
your installed executable's filename. The validation launcher automatically
finds this Windows executable on `PATH`. Use `-Godot` to select another
executable name or an explicit path. A missing executable fails before ROM
resolution or worker startup, with instructions for fixing the path.

The importer resolves both pinned US builds, verifies the ROMs and caches
them with their symbols in `.cache/oracle-rom/`. First use needs network access.
Cached imports work offline. The ROM build checkout is independent of the
import submodule and never changes it. Build inputs are pinned in
`tools/rom-build/ages.json` and `tools/rom-build/seasons.json`, shared with CI.
A changed pin selects a new cache. A corrupt cached ROM is rebuilt.

MSYS2 is discovered through `MSYS2_ROOT` or its default `C:/msys64` installation.
For another installation set `OOA_ROM_BUILD_BASH` to the full path of its
`usr/bin/bash.exe`. The `-Rom` and `-SeasonsRom` overrides
still require the pinned symbol files. `-Disassembly` selects import sources;
it does not change the ROM build pin. Never commit the ROM.

## Common commands

Import or refresh generated assets:

```powershell
& .\tools\import_oracles.ps1
```

For importer infrastructure, parser, schema, or deterministic-output changes:

```powershell
& .\tools\verify_oracle_import.ps1 -RequireParallel
```

Build both production and validation assemblies with optimization:

```powershell
dotnet build -t:Rebuild -p:Optimize=true
```

Run the normal game flow:

```powershell
Godot_v4.8-stable_mono_win64_console.exe --path .
```

Start directly in a hexadecimal room for development:

```powershell
Godot_v4.8-stable_mono_win64_console.exe --path . -- --game=ages --group=5 --room=26
Godot_v4.8-stable_mono_win64_console.exe --path . -- --game=seasons --group=0 --room=b6
```

Project arguments follow `--`. A game selector, room override or `--skip-menu`
starts gameplay directly with that game's first file-slot inventory. Ages is
the default game. Without room overrides the development starts are Ancient
Tomb's entrance (`$5:$aa`) in Ages and `$0:$b6` in Seasons. Normal file
selection uses the saved checkpoint. For an Ages side-scrolling dungeon room,
its source group (`4` or `5`) resolves to the active group (`6` or `7`).

Both games' debug maps search the playable room for a landing. Changing
companions in F1 refreshes companion-dependent terrain and preserves Link's
position when it still fits. The linked-game toggle updates the live script
flag and the file image together. Numbered debug slots belong to the selected game.

After building, run all headless validations with the standard 8 workers,
or one exact registered method:

```powershell
& .\tools\validate_parallel.ps1
& .\tools\validate_parallel.ps1 -ValidateOnly ValidateMethodName
```

See [Validation](validation.md) for scenario isolation and handoff checks.

## Offline setup

The editor and validation workers use prepared project packs. To exercise
the setup scene from a checkout, run
`Godot_v4.8-stable_mono_win64_console.exe --path . -- --setup`.
Exports always check installed data first, including direct room starts.
Use a clean export to test the absence of project content.

Select both clean US ROMs and choose **Import both games**. Setup works
offline. The default remembers paths. **Keep copies** stores both original
files unencrypted under `user://content/` instead. To remove retained copies,
launch with `-- --setup`, turn off the switch and complete the import again.
Successful reinstallation also removes app-owned ROM copies left by a
missing or corrupt `active.json`.
Deleting `user://content/` with the app closed resets setup and removes all
local copies. Saves live outside that directory.

The installed ZIP's SHA-256 identifies the required content independently
of engine version. Compatible content can launch without access to the ROMs.
If verification fails, setup rechecks both inputs and imports automatically
when possible. A moved file or lost permission requires a new selection.
Setup stages a new generation and switches `active.json` only after verifying
the pack and any copies. An interrupted write can leave inactive files.

## Desktop export

The `Windows` and `Linux` presets target x86-64 and write to
`builds/windows/` and `builds/linux/`. The `macOS` preset writes a universal
Apple Silicon/Intel ZIP to `builds/macos/`. Install the matching Godot .NET export
templates for each platform. Run `tools/import_oracles.ps1` before exporting.
All presets exclude the reference packs and include the
[offline contract](data-import.md#offline-import). Use the
[release workflow](#release-automation) to publish builds.

After building with optimization and running validation, export with:

```powershell
New-Item -ItemType Directory -Force builds/windows, builds/linux, builds/macos | Out-Null
Godot_v4.8-stable_mono_win64_console.exe --headless --path . --export-release Windows builds/windows/oracle-of-ages.exe
Godot_v4.8-stable_mono_win64_console.exe --headless --path . --export-release Linux builds/linux/oracle-of-ages.x86_64
Godot_v4.8-stable_mono_win64_console.exe --headless --path . --export-release macOS builds/macos/oracle-of-ages.zip
```

Distribute each complete output directory, including its `.pck` and .NET
dependencies. On Linux, ensure the executable has execute permission.
Distribute the macOS ZIP directly: Godot preserves the app's executable
permissions when exporting the archive, including from Windows. The app uses
built-in ad-hoc signing without notarization or Apple credentials. Downloaded
copies require explicit approval in macOS Privacy & Security before first launch.

## Android export

The `Android` export preset produces an ARM64 APK for sideloading. Install the
matching Godot .NET Android export templates, and configure the Java SDK and
Android SDK paths in Godot's editor settings. Install Android SDK Platform 36,
Platform-Tools, Build-Tools 36.1.0 and the latest Command-line Tools.
Android and desktop builds use .NET 10.
Android exports enable C# optimization even for debug-signed APKs, since the
original sound interpreter and APU must synthesize audio in real time.

After building and running validation, export with:

```powershell
New-Item -ItemType Directory -Force builds/android | Out-Null
Godot_v4.8-stable_mono_win64_console.exe --headless --path . --export-debug Android builds/android/oracle-of-ages.apk
```

This creates a debug-signed APK, not a store release. Release exports require a
release signing key configured locally. Keep signing credentials out of source
control. Export output under `builds/` is ignored.

For a Release APK, configure `GODOT_ANDROID_KEYSTORE_RELEASE_PATH`,
`GODOT_ANDROID_KEYSTORE_RELEASE_USER`, and
`GODOT_ANDROID_KEYSTORE_RELEASE_PASSWORD`, and use `--export-release` instead.
The Android preset excludes C# debug symbols. The publish target in
`Directory.Build.targets` excludes static `.a` link inputs from Android exports;
the shared `.so` runtime libraries remain included. This happens before APK
assembly and signing, so no signed archive needs modification.

On Android, use the gamepad or keyboard bindings under [Controls](#controls).

## Release automation

Push a new tag such as `v1.2.3` or `v1.2.3-rc.1` to
[build and publish a release](../.github/workflows/release.yml).
Both tag pushes and manual runs require a lowercase `v` followed by a full
semantic version. A prerelease suffix marks newly created drafts as prereleases.
The Git tag is public immediately. The workflow creates the GitHub release
as a draft and publishes it automatically after verification.
For custom notes or prerelease settings, save a draft for that tag before pushing it.
To retry an existing tag, run **Release builds** from `main` with that tag
as `release_tag`.

The workflow requires `tools/import_oracles.ps1 -RequireNative` to reproduce every file
from both ROMs. Missing readers block the build before export.
The workflow rebuilds Release assemblies and runs the full
eight-worker validation suite before exporting the four configured targets.
The workflow moves reference packs outside the export tree and exercises the
Windows executable in an isolated profile using the pinned CI ROMs. Each
direct launch must report the requested game from its active session.
The older `v0.0.8` executable lacks this diagnostic, so its rebuild checks
that Godot finished loading the requested game's gameplay scene.
Tags predating direct extraction are rejected. The package check requires
the contract and rejects private recipes, ROMs and reference packs.
The Windows runner cross-exports Linux and macOS using the matching .NET templates.
Godot calls its game Release configuration `ExportRelease`; the importer and
validation project use `Release`. Release assemblies are staged in the `Debug`
paths expected by the editor validation host, without compiling a Debug build.

The release receives a Windows x64 ZIP, a Linux x64 tarball, a macOS universal
ZIP, an Android ARM64 APK, and `SHA256SUMS.txt`. Desktop archives include the
complete export directory; the Linux archive preserves executable permissions. Filenames include the release
tag; the embedded game version comes from the tagged project configuration.
The ROM and private signing keys are not uploaded.

All four targets use `--export-release` and exclude C# debug symbols. The macOS
archive is checked for both native architectures, their .NET runtimes, bundle
signature resources and executable permissions before upload. After upload,
Apple Silicon and Intel macOS runners verify signatures and launch the exported
app headlessly; this checks startup, not interactive graphics, audio or controls.
Android uses a non-debuggable Release template and requires three repository Actions
secrets: `ANDROID_KEYSTORE_BASE64` (the base64-encoded signing keystore),
`ANDROID_KEYSTORE_PASSWORD` (the keystore and private-key password), and
`ANDROID_KEY_ALIAS` (the private-key alias). Back up this keystore and its
credentials outside the repository; reuse them for every release. Missing
credentials fail the workflow before building, rather than generating a new key.
Use the shared launcher's Android package ID `org.ooagodot.oracles` and increase
its version code for updates. An in-place update requires the same package ID
and signing key. APKs through `v0.0.5` cannot be updated with the release key.
If the installed app can export saves, export them before uninstalling it.
Android isolates saves by package ID.

After every export succeeds, the workflow reuses the existing draft or
creates one with generated notes, then uploads all five files using `GITHUB_TOKEN`.
The filenames and SHA-256 values must match exactly after upload and again
after both macOS launch checks. Remove any stale draft attachments before
retrying. Failed runs leave new releases unpublished. Retry with the same
tag to replace matching assets. Rebuilding an already published release
updates its files in place and keeps it public.

Game source and validation scenarios come from the tag. The validation launcher,
ROM resolver, macOS preset and packaging overrides come from the workflow revision.
Exports launch the Godot editor executable directly and wait for that process.
They capture output to regular log files, avoiding the console wrapper's wait
for descendant build processes and inherited output pipes. Each export reports the editor's exit code
without a custom deadline. Validation and export logs are retained as CI artifacts.

## Controls

| Action | Keyboard | Gamepad |
| --- | --- | --- |
| Move | Arrow keys or WASD | D-pad/stick |
| A / sword | Z or K | A |
| B / equipped item | X or J | B |
| Start / inventory | I or Enter | Start |
| Select / map | M or Tab | Back |
| Save & Quit | Start + Select | Start + Back |

In **Save & Quit → Options → Shader**, press Left or Right to preview
`NONE` (default), `GBC` (Game Boy Color), `LCD` (RGB pixel grid) or
`GB` (four green shades). A and Start also cycle forward. B returns to the
save menu. Both games remember the choice independently of game saves.

Development-only controls:

| Key | Action |
| --- | --- |
| F | Map/room fast travel; cycle group pages while open |
| F1 | Edit live flags, linked state, items, and appraised rings |
| F2 | Toggle Link collision |
| F4 | Spawn enemies and item drops at room coordinates |
| F5 | Toggle 4× fast forward (also works in the title flow and menus) |
| F6 | Fully heal Link and immediately refill the HUD hearts |
| Shift + 0-9 | Save a debug savestate |
| 0-9 | Load a debug savestate |

Fast forward starts disabled and displays `FF x4` beside the room ID while
enabled. It runs extra complete 60 Hz updates, including audio sequencing;
audio output may skip as its existing queue bounds latency.

The F4 spawner pauses gameplay. Up/down selects a field; left/right changes
the category, object ID/sub-ID variant, or coordinate (in eight-pixel steps).
M/Tab advances ten objects for faster browsing.
The sprite preview uses imported OAM and palettes without creating an actor or
advancing gameplay. Entries without imported preview graphics show `NO IMAGE`.
Coordinates start at Link's room position, including in large rooms. A/Z creates
one object per press; B/X or F4 closes the menu. The enemy list uses imported
names and classifications; entries without a standalone combat handler report
that limitation. NPCs, bosses, and room-event controllers are outside this tool's
scope. Enemy creation uses the shared 16-slot allocator and normal AI/RNG, with
room-completion counting and placed-enemy defeat bits disabled. Drops use their
normal collection behavior. Spawned objects are transient and disappear on room
reload; their ordinary gameplay effects can still change live state.

Debug tools mutate live state and do not bypass the
project's explicit-save rules. Debug savestates are separate from the three
retail-compatible file slots.

On F1's items page, selecting `FLUTE_00`, `FLUTE_01`, or `FLUTE_02` switches
the companion to Ricky, Dimitri, or Moosh and grants its callable flute. Equip
it on A or B and play it in a supported present overworld room to summon that
companion. Normal shop/minigame Strange Flutes still require the forest quest.
Closing F1 after a companion change
in Nuun Highlands reloads its terrain and entities and moves Link to safe
ground. Quest progress is retained.

## Change cycle

1. Inspect `git status --short` and preserve unrelated changes.
2. Trace the relevant ROM/disassembly behavior, including callers and tables.
3. Identify the authoritative importer and runtime owner.
4. Extend the importer before runtime code when generated data is incomplete.
5. Implement the behavior and focused regression together.
6. Regenerate affected assets and review their diff.
7. Run the appropriate import checks, `dotnet build -t:Rebuild -p:Optimize=true`,
   the full headless suite, `git diff --check`, and `git status --short`.
8. Update a guide when a durable rule changes. Record changes in implementation
   status in the affected game's [coverage ledgers](README.md#documentation-boundary).

Use `rg` for repository and disassembly searches. Inspect pixel-sensitive work
at an integer scale; the internal viewport is 160 by 144.

## Continuous validation

[The validation workflow](../.github/workflows/validation.yml) uses the same
ROM builder and pins as local imports, verifies both images, runs importer
ownership and determinism checks, builds with warnings as errors, downloads the
pinned Godot .NET version, runs the complete headless suite, rejects Godot
warnings/errors, and runs `git diff --check`.

Changes to version/checksum pins for Godot, WLA-DX, the ROM-build disassembly,
or the import submodule revision must pass the complete workflow. CI imports
from the checked-out submodule. Separate checkouts build the images and symbols.
CI keeps these inputs out of uploaded artifacts.
