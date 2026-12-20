# Oracle TAS comparison

This opt-in tool replays Game Boy input captured from the published
[Oracle of Ages](https://runs.tas.bot/movies/Scorpianman42OracleOfAges.zip)
and [Oracle of Seasons](https://runs.tas.bot/movies/SwordlessLinkTompaOracleOfSeasons.zip)
console verification movies. It does not import ROMs, emulator binaries, or movie
archives into the repository. It isn't part of the ordinary validation suite.

## Setup and run

1. Build/import the Godot .NET project normally. The ROMs can be built from
   the pinned disassembly via the repository's existing import tools.
2. Build the [Gambatte-Speedrun shared library](https://github.com/pokemon-speedrunning/gambatte-core)
   (the adapter was tested at commit `5a41a68c25402421fb1983ddadc9faf2418ddb0f`).
   Use a locally supplied matching game ROM and CGB boot ROM. The native
   adapter checks the game image and boot ROM; the no-BIOS option is diagnostic
   only and must not be used to claim that the published run synchronizes.
3. Download the matching movie ZIP. Run on a display or, on Linux, use
   `--xvfb` with Xvfb on PATH or point `DISPLAY` at a virtual display.
   The renderer must support the Compatibility backend. Godot's dummy headless
   renderer does not produce pixels.

```sh
python3 tools/tas_replay/run.py --game ages --rom /path/ages.gbc \
  --movie /path/Scorpianman42OracleOfAges.zip --core /path/libgambatte.so \
  --bios /path/cgb_bios.bin --godot /path/Godot_mono --out /tmp/ages-tas \
  --frames 1800 --xvfb
```

Use `--game seasons` and the matching files for Seasons. The output directory
must be new. The runner processes the requested prefix as fast as the emulator
and renderer allow, without a real-time sleep, and reports the first mismatch.
Captures can be rerendered independently from the recorded `inputs.tsv`;
the clone's replay file slots are in-memory.

- Exit 0: exact pixel and input match in the captured range, with no known
  input-projection loss. This does not certify the full TAS.
- Exit 1: a mismatch (RGB, input, or length).
- Exit 2: failed capture, malformed data, or unrepresentable input.
- `diff/report.json` includes the first mismatch, LCD-off and unpolled frame
  counts, the first long LCD interval, and capture provenance. If pixels
  differ, `diff/comparison.png` shows original, clone, then RGB difference.

## Two clocks, no hand-tuned delays

The GBI log is timestamped in sample-clock units. The emulator receives those
transitions at their original timestamps and records actual LCD frame
boundaries, joypad polls, and the game's latched button masks. The comparison
starts automatically at the first Capcom intro update, after the hardware
bootstrap that the clone does not emulate. A non-neutral pre-roll is rejected.
This is the only initial alignment, not an adjustable frame offset.

The strict `video` clock advances one clone update for each recorded LCD
frame. It pauses only for host-side construction, which never consumes a
movie row. The original sometimes produces display intervals without
polling input. Those are retained, and stale WRAM press edges are not replayed.
A frame containing multiple different polled masks cannot be represented
faithfully by one clone input snapshot; the trace flags it rather than
calling a match. Timing drift and color mismatches are not silently ignored.

Use `--clock polled` as a separate diagnostic: hold the last clone image on
native intervals with no joypad poll, after the Capcom anchor. This is derived
from the trace rather than guessed load times. A poll is **not** proof that
all ROM simulation subsystems advanced; this diagnostic is not a substitute
for the strict comparison. The report counts the held clone frames so this
alignment cannot be mistaken for identical timing.

## Normal-speed viewer

```sh
python3 tools/tas_replay/view.py /tmp/ages-tas/native /tmp/ages-tas/clone \
  /tmp/ages-tas/side-by-side.mp4
```

Open the MP4 to pause or scrub the two panes. It plays both at the Game Boy's
nominal LCD cadence and does not change validation speed. The native trace
retains actual nonuniform LCD sample timestamps for diagnosis. Playback is
silent, paired by comparison frame, and does not imply matching game state.
Long captures take disk space: start with a short prefix before increasing
`--frames`. Use `--frames 0` for every complete frame through the movie log’s
last timestamp. Game completion is not inferred from the end of the input log.
