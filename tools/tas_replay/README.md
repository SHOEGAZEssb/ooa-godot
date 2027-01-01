# Oracle TAS comparison

This opt-in tool replays Game Boy input captured from the published
[Oracle of Ages](https://runs.tas.bot/movies/Scorpianman42OracleOfAges.zip)
and [Oracle of Seasons](https://runs.tas.bot/movies/SwordlessLinkTompaOracleOfSeasons.zip)
console verification movies. The original input archives are bundled under
[movies](movies/README.md); ROMs, BIOS files and emulator binaries are not.
It isn't part of the ordinary validation suite.

## Setup and run

1. Build/import the Godot .NET project normally. The ROMs can be built from
   the pinned disassembly via the repository's existing import tools.
2. Build the [Gambatte-Speedrun shared library](https://github.com/pokemon-speedrunning/gambatte-core)
   (the adapter was tested at commit `5a41a68c25402421fb1983ddadc9faf2418ddb0f`).
   Supply a matching game ROM and the **Game Boy Player / AGB compatibility
   boot ROM for Gambatte** (2,304 bytes; Gambatte's masked CRC32 is
   `4d680e67`). The ordinary CGB boot ROM is not interchangeable: the same
   timed controller events can send Link down a different route. The runner
   checks the boot ROM and records its profile in `native.meta.json`.
   `--experimental-no-bios` is diagnostic only and cannot establish that the
   published run synchronizes.
3. The runner selects the matching bundled movie automatically; `--movie`
   overrides it. Use `--state-only` for a headless check.
   To capture a side-by-side replay, run on a display or, on Linux, use
   `--xvfb` with Xvfb on PATH or point `DISPLAY` at a virtual display.
   The renderer must support the Compatibility backend. Godot's dummy headless
   renderer does not produce pixels.

```sh
python3 tools/tas_replay/run.py --game ages --rom /path/ages.gbc \
  --core /path/libgambatte.so \
  --bios /path/agb_gambatte_bios.bin --godot /path/Godot_mono --out /tmp/ages-tas \
  --frames 5300 --xvfb
```

Use `--game seasons` and the matching files for Seasons. The output directory
must be new. The runner processes the requested prefix as fast as the emulator
and renderer allow, without a real-time sleep, and reports the first mismatch.
Captures can be rerendered independently from the recorded `inputs.tsv`;
the clone's replay file slots are in-memory.

When iterating on gameplay, add `--state-only --native-cache /path/to/cache`
to reuse the already captured original trace and its input plan. The cache key
includes the game, requested horizon, exact ROM, movie, emulator core and
boot-ROM bytes, capture/projection code and Python runtime. Each stored file
is hash-checked before reuse; a corrupt entry is rejected, not silently used.
The clone still starts from a fresh isolated session and consumes every
unchanged original update. This option requires the AGB BIOS and full
object-slot state gate; it never caches the clone or comparison result. State-only captures use lossless consecutive-update slot deltas: each full state
is observed before serialization, and unchanged slots (including raw bytes) are
decoded to their exact prior values. The native reference and clone both keep
all per-update input, gameplay, RNG, HUD, text and slot observations. The
comparison consumes completed rows concurrently with the headless clone; an
incomplete capture is never a pass. The headless host batches 128 plan rows
by default (override with `ORACLE_TAS_HOST_BATCH=1..256` for diagnosis).
Pixel and live viewer paths retain full snapshots and their original display
clock. The first run with changed capture tools regenerates the verified
native cache; subsequent cold-boot clone runs reuse it.
State-only native traces retain all 64 raw bytes of each physical slot,
but omit redundant decoded fields for empty slots. The strict live-field
comparison is unchanged; `inspect_slots.py` reconstructs stale empty-slot
fields from the retained raw bytes.

- Exit 0: the covered gameplay state and input match. This does not certify
  unmeasured fields or the full TAS.
- Exit 1: a mismatch in input, update admission, or covered gameplay state.
- Exit 2: failed or incomplete capture, malformed data, or no comparable gameplay.
- The default gate checks world group and room, exact 8.8 Link coordinates,
  facing, Link’s animation mode, body graphic and playback counter, open
  dialogue and resolved textbox placement, health, rupees, equipped items
  and sword level. The placement is the native wTextboxPosition code (0 = top,
  2 = bottom); closed boxes have no placement. Rerecord older traces that do
  not contain these fields. Both shared RNG bytes (hRng1 and hRng2) are
  compared on every native logical update, including intro and file select.
  The first RNG divergence is reported independently in `logic.first_rng_difference`.
  `logic.first_gameplay_difference` and `logic.first_difference_by_field`
  give the update index, original sample timestamp and differing values.
  The summoned prologue checks its own dialogue and placement separately
  (`logic.first_prologue_difference`), not the hidden gameplay Link.
  Title and file-select traces include the active screen and input edges.
  Early or late gameplay activation is itself a mismatch (`gameplay_active`)
  even if the two games later agree. The room can already be mounted while
  Link's summoning cutscene still owns the update; ordinary gameplay snapshots
  start only after that handoff.
  The 64-slot comparison is required by default; only the declared live fields are scored. The rest of inventory is not compared.
- `diff/report.json` includes the first mismatch, LCD-off and unpolled frame
  counts, the first long LCD interval, and capture provenance. If pixels
  differ, `diff/comparison.png` shows original, clone, then RGB difference.
  `first_rgb5_divergence` and `diff/rgb5-comparison.png` identify the first
  visual mismatch at Game Boy Color palette precision over the entire capture.
  These diagnostics do not affect the gameplay result. Use `--compare pixels`
  to opt in to the old exact-pixel gate, or `--verify-capcom` for its special
  display regression. Use `--state-only` to skip RGB capture entirely.

## Supported Ages replay boundary

The published Ages route uses Veran Warp. At original update index **269,495**
(zero-based), the map dispatcher jumps to WRAM echo memory instead of valid
ROM code (sample 9,959,784,184). That is outside the clone's supported engine
semantics. The last fully executed update is 269,494; the original LCD
frame index 283,173 is the last before the invalid jump. Use `--frames 283174`
with the bundled Ages movie and the ordinary strict headless command above to
validate this complete supported prefix from cold boot. This retains the
unmodified input sequence, all update-entry state checks and all physical
slot comparisons; it does not simulate the memory corruption. Zero mismatches
in the comparable fields do not certify unmapped slots or fields: the strict
runner reports incomplete coverage and a non-pass exit code if any required
occupancy is unavailable. `--frames 0` remains available to diagnose the full
log, but cannot certify post-corruption behavior. The full log contains
289,042 LCD frames and 275,078 native updates.

## GitHub Actions regression gate

The [TAS replay workflow](../../.github/workflows/tas-replay.yml) runs the
two games headlessly on trusted branch pushes and manual dispatch, not
untrusted pull requests. The existing game/importer validation workflow
remains independent. The jobs build the pinned ROMs and Gambatte, use the
verified Godot .NET version, and run the unchanged bundled input logs through
`--state-only`. The CI baseline check opts into `--projection-only-slots` to omit the clone raw mirror diagnostic bytes (which are not scored), while retaining every projected field, native snapshot and exact coverage mask. Ordinary local runs, live playback and baseline proposals retain full raw diagnostics. No ROM, BIOS, clone traces, or video are uploaded to
Actions artifacts or caches.
The native-reference cache is content-addressed and contains only recorded
state and input-plan files, not a clone run or result.

Set the repository Actions secret `TAS_BIOS_BASE64` to the Base64 text of
your own compatible 2,304-byte Game Boy Player BIOS. On Windows, copy it
without printing it:

```powershell
[Convert]::ToBase64String([IO.File]::ReadAllBytes("C:\path\GBC_agb_gambatte.bin")) | Set-Clipboard
```

The runner restores the binary into its private temporary directory and
deletes it at the end of the job. A missing or incompatible BIOS fails the job.

The strict replay still returns exit 2 for incomplete required slot coverage.
CI configures only the native logical update count (`updates` in the workflow
matrix). The state-only `--updates N` capture stops before native update index
N, derives the LCD count from actual paints and preserves any unpainted tail
updates. The existing display-count `--frames` mode remains available for local
viewer and video captures. CI rejects any
compared mismatch, incomplete capture, invalid trace, or coverage lost at
any native update, physical slot and field. `--coverage-mask` emits this
lossless known-field mask, with identity tied to the exact ROM, input
movie, boot profile, BIOS hash and input plan. It does not contain values
from the ROM. A coverage floor under `baselines/` is a regression contract,
not proof that all native state matches. New comparable fields are welcome;
removing a previously compared field fails even if the aggregate count
stays unchanged. Never replace a floor merely to silence a regression.
A new baseline requires a complete trusted capture with zero compared
mismatches and review of its exact coverage.

## Two clocks, no hand-tuned delays

The GBI log is timestamped in sample-clock units. The emulator receives those
transitions at their original timestamps and records actual LCD frame
boundaries, joypad polls, and the game's latched button masks. The comparison
starts automatically at the first Capcom intro update, after the hardware
bootstrap that the clone does not emulate. A non-neutral pre-roll is rejected.
This is the only initial alignment, not an adjustable frame offset.

The default `updates` clock marks the original intro, file-select and main
thread entries after input has been latched. Each recorded entry advances the
clone once with the same held and edge masks. The emulator's actual LCD sample
timestamps independently determine when the port is captured: zero, one or
more original updates can occur between captures. Host-side construction
never consumes a movie row. If the clone is still resuming an old object pass
when the plan calls for a new update, the run stops before applying that row.
`diff/report.json` marks the capture incomplete and records the rejected update
and buttons as `logic.first_input_admission_difference`. It does not insert a
display interval or retry the input. The report compares consumed input
separately from pixel output and exposes the two clocks.

The native trace records when the intro and file-select threads return to the
scheduler, separately from their entry times. The Start-to-title update
can still be running while the outgoing image and LCD-off samples are
captured. If the first RGB5 mismatch falls inside an intro update, the report
and `post-return-rgb5-comparison.png` also
identify the first mismatch after the return with the LCD on. This diagnostic
does not move any frames. Gameplay snapshots are taken before applying the
update on both sides, never from a partially processed LCD sample.

The original sometimes emits display intervals without an update or poll.
These are retained in the visual trace. The previous `video` and `polled`
clocks remain diagnostic options; they don't establish equivalent simulation
timing, and their one-snapshot projection refuses intervals with multiple
distinct polled button masks.

### Capcom display regression

`--verify-capcom` checks the complete logo on the native update clock
(request at least 250 frames). It compares the pre-update logo state, timer
and active fade, and compares displayed pixels in the hardware's RGB5 color
space. The ROM publishes its pending palette on VBlank; the port keeps that
presentation change separate from the logical fade and does not add a game
tick, repeat an input or pad a load. Use both games' movies. The report still
preserves the first exact RGB8 mismatch anywhere in the capture; the targeted
Capcom gate cannot certify another scene or the whole TAS.

## HUD and textbox checks

Strict state validation also checks HUD layout/visibility, enabled updates,
displayed health and currency (including their animated counts), key count,
displayed item identities and their extra level/ammo tiles. A fully hidden
or absent HUD is distinguished from a visible one. Textbox content uses the
published 16-column, four-tile-row glyph plane, independently of RGB color,
including gradual reveal, substituted names, and scroll presentation.
It excludes arrow/cursor decoration. Both UI checks are sampled at the
native update-entry boundary; older captures must be regenerated.

## Native Godot comparison window

No FFmpeg, FFplay or encoded movie is required for local playback. The exact
published [Ages and Seasons input archives](movies/README.md) are included;
`--movie` is optional. Build and import the project first as described in
the repository README, and provide your own ROM, compatible BIOS and
Gambatte core.

```powershell
py -3 tools/tas_replay/run.py --game ages --rom "C:\roms\ages.gbc" --core "C:\tas\gambatte.dll" --bios "C:\tas\GBC_agb_gambatte.bin" --godot "C:\Godot\Godot_mono.exe" --out "C:\tas\ages-playback" --frames 18000 --play
```

The runner opens one resizable Godot window and starts a Gambatte producer
on demand: the **live original ROM** on the left and the live clone on the right, with
nearest-neighbor scaling, an approximate RGB5 visual similarity percentage,
color-coded update-entry state beneath each picture, and address-ordered
64-slot tables on the left and right. It
advances one LCD picture at a time at the original 59.7275 Hz rate without
changing admitted input or padding load times. The clone is not recorded to
video. The producer waits for the next LCD-interval request, sends the
original picture and its ordered update entries, and waits for every entry's
clone comparison before advancing. Each entry uses the same gameplay, RNG,
HUD, text and physical-slot comparison rules as the headless validator;
the toolbar retains the first difference even if later pictures agree.
Unknown slot fields remain unknown. No original RGB or state trace is
pre-recorded or cached, and only the current interval is held in memory.
The diagnostic `--play --play-recorded` keeps the previous pre-captured viewer.

**Space** pauses/resumes, **S** advances one LCD picture while paused, and
**Q** or **Esc** closes. The speed selector (or **+ / -**) changes playback
from 0.25× through 8×. At accelerated speeds it batches sequential LCD
samples into the latest displayed picture, while consuming every original
input and game update. Single-step and ordinary speed show every picture. `--play-from-frame N` fast-forwards the clone from
cold boot without skipping updates; `--play-scale N` sets the initial
window size. Use `--game seasons` for the other bundled movie.
The viewer stops on an input-admission failure and keeps the last picture
visible. Interactive viewing is not a strict validation pass; use the
normal `--state-only` command (optionally with `--native-cache`) for validation.
For the bundled Ages movie, `--frames 0` in the live viewer stops after the
283,174 supported LCD paints before the Veran Warp corruption boundary.

## Normal-speed comparison video

```sh
python3 tools/tas_replay/view.py /tmp/ages-tas/native /tmp/ages-tas/clone \
  /tmp/ages-tas/side-by-side.mp4
```

The viewer defaults to a color-coded state panel under each game. Matching
fields are green, differing fields are red and marked `!`, and gray means
one or both values are unavailable or the logical update counts disagree.
Each frame shows the **last update-entry snapshot consumed by that picture**,
the same snapshots used by the gameplay gate. Repeated display intervals
retain that entry; the panel does not claim to sample halfway through a
game update. The two sides can paint the result of an update at different
times. Room, exact 8.8 coordinates, animation mode, graphic, counter and
item IDs use hexadecimal; health values count quarter-hearts. Prologue
frames compare dialogue, textbox placement and RNG rather than ordinary Link state.
The BOX cell shows the native placement code; closed boxes are gray (not applicable).
RNG1 and RNG2 show the two native random-state bytes in hexadecimal.
Use `--pixels-only` for RGB-only
captures or captures made with the diagnostic `video`/`polled` clocks.

Open the MP4 to pause or scrub the two panes. The center `VIS` number is
the current frame's visual similarity: 100 minus the mean RGB5 channel
error as a percentage of the maximum. It is not a pass/fail score.
It plays both at the Game Boy's
nominal LCD cadence and does not change validation speed. The native trace
retains actual nonuniform LCD sample timestamps for diagnosis. Playback is
silent, paired by comparison frame, and does not imply matching game state.
Long captures take disk space: start with a short prefix before increasing
`--frames`. Use `--frames 0` for every complete frame through the movie log’s
last timestamp. Game completion is not inferred from the end of the input log.

## Object-slot inspection

The default state comparison records and validates all 64 physical bank-1
slots at every admitted logical update, including empty slots, alongside
gameplay state and the RNG bytes. It compares occupancy by address, and named
live fields when both occupied slots have a confirmed matching ID and sub-ID.
D000 is the fixed Link object, so it can also compare its live fields before
the full identity is exposed. Unconfirmed identities leave other payload
fields unknown rather than producing a misleading match. Raw ROM bytes
and the clone's WRAM mirror are retained for diagnosis, never scored as equal.
Full object-slot traces use compressed `updates.jsonl.gz` and
`clone-updates.jsonl.gz` files. The report includes the first mismatch, the
first uncovered slot/field, and aggregate matches, differences and unknowns.
An actual mismatch fails the validation; insufficient coverage is an
incomplete comparison, not a pass. The viewer reports slot matches,
differences, unknown slots, active counts, first differing address and missing
fields under each frame. By default it places all 64 physical slot addresses
and all comparable named fields beside the corresponding ROM/clone gameplay
panes in ascending address order. The original 160×144 gameplay panes retain
their exact size; the canvas expands to fit two columns of 32 slots per side.
Field labels are explained below the center panel. Green is equal, red is a
confirmed difference, and gray is unavailable or not applicable. Empty slots
show occupancy but do not score stale payload fields. Use `--summary-only` for
the previous compact video layout. To inspect old captures, use `--gameplay-only`
for a diagnostic comparison without the object-slot gate. Use
`--object-slots` to include slot snapshots in other update-clock diagnostics.

Inspect the pre-update inventory
by logical update or by picture, without regenerating the MP4:

```sh
python3 tools/tas_replay/inspect_slots.py /tmp/seasons-tas/native /tmp/seasons-tas/clone \
  --update 12432 --differences-only
python3 tools/tas_replay/inspect_slots.py /tmp/seasons-tas/native /tmp/seasons-tas/clone \
  --update 12243 --address D080 --json
```

Indices are zero-based. In a capture with pixels, `--frame` resolves the last update-entry snapshot
consumed by each picture, just like the normal viewer. Different update indices
are labeled unaligned and do not produce field matches. Use `--address` to see
a slot's named fields, or `--json` for the whole inventory (including empty slots,
absent values, and raw bytes by offset). Unknown clone bytes are not zero and
do not count as matches. Text shows a compact summary unless an address is
selected; `--raw` also shows raw bytes when inspecting a specific address.
Raw bytes from the ROM and the clone's WRAM mirror are shown for inspection but
never scored as equal or unequal. Named payload fields are not compared when slots are empty or hold different
objects. Outside gameplay, unmapped clone slots are explicitly unavailable. They
are not treated as an empty pool or a match.


For a short comparison clip from a long cold-boot replay, preserve the entire
capture plan, but pass `--tas-capture-start=N` directly to the clone (after
Godot's `--` separator). Its RGB output begins at the zero-based planned LCD
frame N; the clone still consumes every original row, including display-only
continuations, and records the complete global update trace. Output picture
indices start at zero while update indices stay global. Slice the same
reference LCD range before running the viewer. Before that frame the renderer is idle; logical updates, display continuations,
and the state trace are unchanged. The full replay remains the default.

For an already-verified strict replay, an optional windowed **media-only** run
can additionally pass `--tas-slot-start-update=U`, where `U` is the index of
the last logical update consumed by the first displayed LCD row. This omits
only the expensive object-slot diagnostic serialization in the unseen
prefix: all input, gameplay and RNG snapshots still run from boot. Require
byte-identical full snapshots throughout the displayed window, and compare
all other recorded fields against the strict capture for the prefix. Never
use this option for the strict state gate; it intentionally lacks full slot
coverage before the media window. Verify it before rendering:

```sh
python3 tools/tas_replay/verify_media.py STRICT_CAPTURE MEDIA_CAPTURE --slot-start-update=U
```

### Applicability audit (diagnostic only)

`coverage_audit.py` adds a native-source applicability view to the existing gap
report. It counts every occupied native payload observation, including groups
whose strict comparison is complete. It never removes strict coverage bits,
changes a regression cutoff, or makes an unknown field match.

Rules are scoped to the original game, native identity and, where established,
the native state/substate or mode. An absent rule is **unclassified**, not unused.
`percent_among_classified_applicable` divides verified applicable observations
by all classified applicable observations, including applicable fields blocked
by unconfirmed identity. It is not a whole-game coverage percentage. The
report separately includes inapplicable observations, unclassified observations
with and without identity blocking, and total identity-blocked observations.
Empty slots are not payload observations; occupancy remains the separate strict
gate. Source references accompany the initial rules. Extend them only using
original-ROM/source evidence of actual use or irrelevance, independent of the
clone's current implementation. A fixture without a replay occurrence adds no
TAS observations.
