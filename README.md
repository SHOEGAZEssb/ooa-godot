# Oracles: clean-room rewrite

A Godot .NET reconstruction of *The Legend of Zelda: Oracle of Ages* and
*Oracle of Seasons*. Both games use one engine and game-specific data derived
from the original releases. This is a work in progress, not a complete port.

## Prerequisites

- Godot **4.7.1 .NET** and the **.NET 10 SDK**.
- Git, Bash, GNU Make, Python 3, and stock **WLA-DX 10.6** (`wla-gb` and
  `wlalink` on PATH). On Windows, use WSL or MSYS2 for the Bash build steps.
- Python packages: `PyYAML`, `pyboy==2.9.0`, and `numpy`.
- For startup artwork and audio, an RGB565 Gambatte libretro core. Use a core
  built for the platform running Python. The importers were tested with
  Gambatte revision `b14881d382d251c75dcf465ccc9e0f1e1bb39ca9`.

## Build

Run from the root of the `rewrite/clean-room` checkout. In an activated Python
environment, install the packages and build the two pinned reference ROMs:

```sh
python3 -m pip install PyYAML pyboy==2.9.0 numpy
git submodule update --init -- external/oracles-disasm
bash tools/build_reference_roms.sh
```

The ROM helper verifies both outputs and leaves the ROMs and their matching
symbol files under `external/oracles-disasm`. No ROMs or generated packs are
distributed with the project.

```sh
disasm=external/oracles-disasm
assets=src/Oracle.Godot/assets/oracle
dotnet run -c Release --project tools/Oracle.Import -- \
  "$disasm" "$assets" "$disasm/ages.gbc" "$disasm/seasons.gbc"
dotnet build src/Oracle.Godot
```

## Generate play assets

Set `gambatte` to the full path of the library, then run these commands from the
repository root in the same shell. The core is used only during generation;
Godot runs on the generated packs.
If you are updating an existing checkout, regenerate the assets before
launching. The opening uses separate dialogue packs for each message speed,
and the room music and scene cues use local audio packs.

```sh
gambatte=/path/to/gambatte_libretro.so

for game in ages seasons; do
  rom="$disasm/$game.gbc"
  python3 tools/capture_tileset_atlas.py "$game" "$rom" "$assets" --all-base
  python3 tools/capture_tileset_animation.py "$game" "$rom" "$assets" --gambatte "$gambatte"
  python3 tools/capture_link_swing.py "$rom" "$assets" --game "$game"
  python3 tools/capture_room_actors.py "$game" "$rom" "$assets"
  python3 tools/capture_grass_cover.py "$game" "$rom" "$assets"
  python3 tools/verify_repeatable_statues.py "$game" "$rom" --art-directory "$assets"
  python3 tools/capture_sword_spin.py "$game" "$rom" --art-directory "$assets"
  python3 tools/capture_link_walk.py "$rom" "$assets" --game "$game"
  for stage in startup file_menu prologue; do
    python3 "tools/capture_${stage}.py" "$game" "$rom" --gambatte "$gambatte" --assets "$assets"
  done
  python3 tools/capture_opening_story.py "$game" "$rom" "$assets"
  python3 tools/verify_room_signs.py "$game" "$rom" --art-directory "$assets" --all-text
  python3 tools/capture_opening_scroll_handoffs.py "$game" "$rom" "$assets" --gambatte "$gambatte"
  python3 tools/capture_entry_badge.py "$game" "$rom" "$assets" --gambatte "$gambatte"
  python3 tools/capture_named_dialogue.py "$game" "$rom" "$assets"
  python3 tools/verify_gasha_planting.py "$game" "$rom" --art-directory "$assets"
  python3 tools/verify_gasha_ripening.py "$game" "$rom" --art-directory "$assets"
  python3 tools/verify_gasha_first_harvest.py "$game" "$rom" --art-directory "$assets"
  python3 tools/capture_ring_appraisal.py "$game" "$rom" "$assets"
  python3 tools/capture_ring_box.py "$game" "$rom" "$assets"
  python3 tools/verify_ring_appraisal.py "$game" "$rom" --trace "$assets/$game-ring-appraisal.orva"
  python3 tools/capture_scene_lightning.py "$game" "$rom" "$assets"
  python3 tools/capture_follower_trace.py "$game" "$rom" "$assets"
  python3 tools/capture_story_panorama.py "$rom" "$assets" --game "$game" --gambatte "$gambatte"
  python3 tools/capture_save_menu.py "$game" "$rom" "$assets" --gambatte "$gambatte"
  python3 tools/capture_selector_logo.py "$game" "$rom" "$assets" --gambatte "$gambatte"
  python3 tools/capture_selector_controls.py "$game" "$rom" "$assets"
  python3 tools/capture_selector_audio.py "$game" "$rom" "$gambatte" "$assets"
  python3 tools/capture_floating_image.py "$game" "$rom" "$assets"
  python3 tools/capture_status_bar.py "$game" "$rom" "$gambatte" "$assets"
  python3 tools/verify_equipment_menu.py "$game" "$rom" --art-directory "$assets"
  python3 tools/verify_ring_equipment.py "$game" "$rom" --art-directory "$assets"
  python3 tools/verify_dungeon_treasure.py "$game" "$rom" --art-directory "$assets"
  python3 tools/verify_flipper_acquisition.py "$game" "$rom" --art-directory "$assets"
  python3 tools/verify_flipper_diving.py "$game" "$rom" --art-directory "$assets"
  python3 tools/verify_block_water.py "$game" "$rom" "$assets"
  python3 tools/verify_equipped_chest.py "$game" "$rom" "$assets"
  python3 tools/verify_companion_riding.py "$game" "$rom" "$assets"
  python3 tools/verify_mounted_warps.py "$game" "$rom" "$assets"
  python3 tools/verify_flipper_strokes.py "$game" "$rom" --trace "$assets/$game-flipper-strokes.orzu"
  python3 tools/verify_overworld_map.py "$game" "$rom" --art-directory "$assets"
done

python3 tools/verify_statue_spin_puzzle.py "$disasm/seasons.gbc" --art-directory "$assets"
python3 tools/verify_ages_depth.py "$disasm/ages.gbc" --art-directory "$assets"
python3 tools/capture_maku_push.py "$disasm/ages.gbc" "$assets"
python3 tools/capture_maku_advice.py "$disasm/seasons.gbc" "$assets" --first-sword-only
python3 tools/capture_push_episode.py "$disasm/ages.gbc" "$assets"
python3 tools/capture_meadow_performance.py "$disasm/ages.gbc" "$assets" --gambatte "$gambatte"
python3 tools/capture_room_performance.py "$disasm/seasons.gbc" "$assets" --gambatte "$gambatte"
for game in ages seasons; do
  python3 tools/capture_world_audio.py "$game" "$disasm/$game.gbc" "$gambatte" "$assets"
  python3 tools/capture_music_voices.py "$game" "$disasm/$game.gbc" "$gambatte" "$assets"
  python3 tools/capture_effect_voices.py "$game" "$disasm/$game.gbc" "$gambatte" "$assets"
done
```

If an older build left a directory named `ages-link-swing.orsw` or
`seasons-link-swing.orsw` in the asset folder, move it aside before regenerating.
The current command writes a file at that location.

To regenerate just gameplay sound effects for an existing build, rerun
`capture_world_audio.py` for both games with `--songs` and no song IDs,
then rerun `capture_effect_voices.py` for both games. To refresh existing
startup packs too, rerun `capture_startup.py`, `capture_file_menu.py`, and
`capture_selector_audio.py` for both games using the commands above. To refresh only the
logo that plays after the idle title screen, add `--repeat-logo-only` to
`capture_startup.py`.
To refresh the opening scene programs without rebuilding their current
artwork and dialogue, add `--scene-only` to the two performance capture
commands above, then rerun the audio capture commands.
For existing prologue visuals, rerun `capture_prologue.py` for both games
with `--audio-only`, then rerun the three audio capture commands above.
To regenerate music voices for selected tracks, pass their hexadecimal command
IDs to `capture_music_voices.py` after the assets path.

## Run

Open `src/Oracle.Godot/project.godot` in the Godot .NET editor and press **F5**
to run the main scene, or launch from the command line:

```sh
godot --path src/Oracle.Godot
```

With no arguments, the game opens the Ages/Seasons selector. Pass
`-- --game=ages` or `-- --game=seasons` after the project path to skip it.
Use the arrow keys or D-pad to move, Enter or Start on the title screen,
and Z/X or controller A/B to confirm or cancel. After the opening story,
press Enter + M (controller Start + Select) together to open the save menu.

The selector's Options menu imports and exports `.oraclesave` files.
Saves from `main` and emulator saves are not compatible.

## Test

```sh
dotnet run -c Release --project tests/Oracle.Checks -- "$assets"
godot --headless --path src/Oracle.Godot -- --game=ages --room=040e --check
godot --headless --path src/Oracle.Godot -- --game=seasons --room=0400 --check
godot --headless --path src/Oracle.Godot -- --game=ages --check-shared-stair-route
```

See the [architecture and verification guidelines](docs/architecture.md) and
the [parity checklist](docs/parity.md).
