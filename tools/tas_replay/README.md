# Oracle TAS replay

Replay the [bundled tool-assisted speedruns](movies/README.md) against the US
ROMs in Gambatte and the Godot port. After [game source changes](../../AGENTS.md#checks-before-handoff),
run **both games** on the optimized build that passed the validation suite.

## Setup

[Import and build the project](../../README.md#build-and-run). From the repository
root, use Python 3 and set these paths for the PowerShell examples.

- `$env:TAS_GODOT` points to the Godot .NET executable.
- `$env:TAS_CORE` points to the Gambatte-Speedrun shared library. Use the
  revision pinned in the [workflow](../../.github/workflows/tas-replay.yml)
  and the [CI build instructions](../../.github/actions/prepare-rom-tools/action.yml).
- `$env:TAS_BIOS` points to your Game Boy Player / AGB boot ROM for Gambatte
  (2,304 bytes, masked CRC32 `4d680e67`). The standard CGB boot ROM changes
  input timing. GitHub Actions reads the compatible BIOS from the
  `TAS_BIOS_BASE64` repository secret.

## GitHub Actions regression gate

Use [ci_replay.py](ci_replay.py) locally with the same update counts and
[coverage masks](baselines/README.md) as CI. The ROM resolver selects the
pinned builds. A cartridge dump can run correctly and still have a different
hash from the reviewed Seasons baseline.

```powershell
. ./tools/Resolve-OracleRom.ps1
$tas = 'tools/tas_replay'
$run = Join-Path ([IO.Path]::GetTempPath()) "oracle-tas-$([guid]::NewGuid())"
$cache = Join-Path ([IO.Path]::GetTempPath()) 'ooa-tas-native-cache'
$updates = [ordered]@{ ages = 269495; seasons = 192544 }
$failed = @()

foreach ($game in $updates.Keys) {
    $rom = Resolve-OracleRom -Game $game -RequireSymbols
    py -3 "$tas/ci_replay.py" --game $game --updates $updates[$game] `
        --rom $rom --core $env:TAS_CORE --bios $env:TAS_BIOS --godot $env:TAS_GODOT `
        --out "$run/$game" --native-cache $cache --baseline "$tas/baselines/$game.mask.gz"
    if ($LASTEXITCODE) { $failed += $game }
}
Write-Output "Reports in $run"
if ($failed) { throw "TAS replay failed for $($failed -join ', ')" }
```

On Linux, use `python3` in place of `py -3`. Each output directory must be new.
The cache reuses verified ROM traces. Godot starts fresh on every run.

**Expect two `TAS REGRESSION PASS` results.** Each run must finish with zero
compared mismatches and retain every previously compared field at every update.
The checks cover the supported portions of the movies. Ages stops immediately
before Veran Warp jumps into memory outside the supported ROM code.
Seasons ends after the Maku Tree message outside Unicorn’s Cave. The next
input opens the menu in room `$0:8a` with the fifth Essence collected.

## Reading a failure

Open `$run/<game>/diff/report.json` and check `logic` for the earliest difference.
If the capture stopped early, also check `godot.log`.

| Report field | What to check |
| --- | --- |
| `first_input_difference`, `first_input_admission_difference` | Button masks and whether Godot could accept the next update |
| `first_gameplay_difference`, `first_difference_by_field` | Room, Link's 8.8 coordinates, animation, equipment, health, currency and dialogue |
| `first_rng_difference` | Both RNG bytes, including intro and file select |
| `first_prologue_difference`, `first_hud_difference`, `first_text_content_difference` | Prologue dialogue, displayed HUD values and revealed glyphs |
| `first_object_slot_difference`, `first_object_slot_uncovered` | A confirmed difference or a missing observation in one of 64 physical slots |

Indices start at zero. Each logical update uses the ROM's latched input and
compares state before the update. An LCD frame can contain zero or several
updates. Use `--update` for state and `--frame` for a picture in a visual capture.

```powershell
py -3 "$tas/inspect_slots.py" "$run/seasons/native" "$run/seasons/clone" --update 5000 --differences-only
```

Replace `--differences-only` with `--address D080 --json` to inspect one slot.
For raw Godot slot bytes, capture with [run.py](run.py) without
`--projection-only-slots`. Raw bytes are diagnostic. Only comparable fields
count toward the result.

## Playback and visual checks

Use a display with Godot's Compatibility renderer. This example opens the ROM
on the left and Godot on the right, using the variables above.

```powershell
$rom = Resolve-OracleRom -Game ages -RequireSymbols
py -3 "$tas/run.py" --game ages --rom $rom --core $env:TAS_CORE `
    --bios $env:TAS_BIOS --godot $env:TAS_GODOT --out "$run/view" --frames 5300 --play
```

**Space** pauses, **S** steps one picture, **+ / −** changes speed and **Q / Esc**
closes the window. Use `--play-from-frame N` to fast-forward from boot.

During gameplay the viewer and pixel capture show the scene at entry to
the last update on each LCD frame. The ROM prepares that update’s sprites
for the next VBlank. Frames without a new gameplay update retain the previous
picture while the replay preserves the input polls for graphics waits.

For a pixel capture, replace `--out "$run/view" --frames 5300 --play` with
`--out "$run/pixels" --frames 5300`. On Linux, add `--xvfb` for a virtual
display. Inspect any difference images in `$run/pixels/diff/`, or use
[view.py](view.py) with FFmpeg to render a silent side-by-side video.

```powershell
py -3 "$tas/view.py" "$run/pixels/native" "$run/pixels/clone" "$run/comparison.mp4"
```

Use `--compare pixels` for exact RGB or `--verify-capcom` for the logo's RGB5
and fade checks. The headless regression skips pixels. Playback and visual
checks cannot replace it.
