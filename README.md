# Oracles: clean-room rewrite

Independent development branch for the Godot 4.7.1/.NET reconstruction of
Oracle of Ages and Oracle of Seasons. It starts with an empty root commit.
No implementation or generated assets from the prior application are copied in.

**Current scope:** both games' physical layouts and selected playable rooms
with original collision and transition timing. Ages includes present and
past Maku Road routes and the side-view reward round trip. Seasons includes
a three-room Temple Remains route, ordinary pits and stairs, and a Darknut
combat fixture. These are verified portions of the games, not full maps,
story, audio, or save support. See the [parity checklist](docs/parity.md).

## Verify shared mechanics

For ordinary gameplay captures, start on reachable ground and walk to the
interaction. Label any seeded equipment or mid-route setup that affects
what the capture proves.

Use one implementation for behavior common to Ages and Seasons, with
differences carried by imported data where possible. Before publishing
a shared mechanic as complete, reproduce a representative interaction
in each running game and compare it with that game's original ROM. A
build passing for the second game is not behavior verification. Document
any game-exclusive behavior or remaining coverage gaps.

## Play from the original opening

With no command-line options, the launcher shows the Ages and Seasons
previews and each game's Options button. Up/Down changes the game, Right
selects Options, and Enter or A confirms. Click or tap a panel or its
Options button to do the same. Options selects one of three slots for
the current game and imports or exports a portable rewrite save
(`.oraclesave`). Import checks the game and integrity before asking for
confirmation; another game's saves and the old main-branch `.sav` format
are not accepted. The old port and original ROM save locations are untouched.

The shared frontend boots through the Nintendo/CAPCOM software logo, the
release-specific attract movie, title, file picker, name entry and message
speed prompt. The original file-select music continues through the whole
menu and repeats at its native loop point. A confirmed file plays the release's original new-game story
and puts control in the same room and position as the original. The hardware
Game Boy Color firmware logo is not included.

Use Enter or controller Start on the title (Start also skips the attract
movie), arrows or D-pad to select, and Z / controller A to confirm. X /
controller B backs out of the supported menus. On the name grid, Enter
moves to OK. Press A or B to dismiss the opening dialogue when it stops.
New-file names and message speed persist in separate clean-room slots.
Copy, erase, secrets and Game Link are not implemented by this frontend.
From the first playable room, Ages supports the northward call for help, the scripted crossing, and Impa’s first conversation. Impa
joins Link, follows him across overworld screens, and the original lateral
stone push lets them continue toward Nayru. Seasons
supports entering the troupe camp and speaking with its members, Impa and Din.
These exchanges use the name from the selected file. Completing the six
conversations and talking to Din again opens the original dance illustration
and continues through Onox, the temple collapse, and Impa’s return. Ages
continues from Nayru's song through the cutaways and Impa's sword grant.
The same scene interpreter hands control back and unlocks Start and Select
at the original story gates. Once the opening story finishes, press Start
and Select together (Enter and M on keyboard) for the original three-choice
save prompt. The selected file stores one atomic checkpoint including
the hero's equipment, inventory, and persistent world state. Reload uses
the original first post-intro spawn for each game; later world-dependent
respawn presets are not implemented. The in-game status strip uses native
artwork for the equipped items, their levels and stock, health and rupees.
Special dungeon and alternate-currency HUD layouts are not implemented.

After [building the reference ROMs](#build-and-run), generate these local packs
alongside the room importer output using a Gambatte
libretro core built for RGB565 (tested with revision
`b14881d382d251c75dcf465ccc9e0f1e1bb39ca9`). It is used only offline to extract and
check the original presentation, not by Godot. No original save is opened
or modified.

```sh
assets=src/Oracle.Godot/assets/oracle
for game in ages seasons; do
  for stage in startup file_menu prologue; do
    python3 "tools/capture_${stage}.py" "$game" "external/oracles-disasm/$game.gbc" --gambatte /path/to/gambatte_libretro.so --assets "$assets"
  done
  python3 tools/capture_opening_story.py "$game" "external/oracles-disasm/$game.gbc" "$assets"
  python3 tools/capture_named_dialogue.py "$game" "external/oracles-disasm/$game.gbc" "$assets"
  python3 tools/trace_opening_routes.py "$game" "external/oracles-disasm/$game.gbc" --gambatte /path/to/gambatte_libretro.so
  python3 tools/capture_scene_lightning.py "$game" "external/oracles-disasm/$game.gbc" "$assets"
  python3 tools/capture_follower_trace.py "$game" "external/oracles-disasm/$game.gbc" "$assets"
done
python3 tools/capture_room_performance.py external/oracles-disasm/seasons.gbc "$assets" --gambatte /path/to/gambatte_libretro.so
python3 tools/capture_push_episode.py external/oracles-disasm/ages.gbc "$assets"
python3 tools/capture_meadow_performance.py external/oracles-disasm/ages.gbc "$assets" --gambatte /path/to/gambatte_libretro.so
for game in ages seasons; do
  python3 tools/capture_story_panorama.py "external/oracles-disasm/$game.gbc" "$assets" --game "$game" --gambatte /path/to/gambatte_libretro.so
  python3 tools/capture_save_menu.py "$game" "external/oracles-disasm/$game.gbc" "$assets" --gambatte /path/to/gambatte_libretro.so
  python3 tools/capture_selector_logo.py "$game" "external/oracles-disasm/$game.gbc" "$assets" --gambatte /path/to/gambatte_libretro.so
  python3 tools/capture_selector_controls.py "$game" "external/oracles-disasm/$game.gbc" "$assets"
  python3 tools/capture_selector_audio.py "$game" "external/oracles-disasm/$game.gbc" /path/to/gambatte_libretro.so "$assets"
  python3 tools/capture_status_bar.py "$game" "external/oracles-disasm/$game.gbc" /path/to/gambatte_libretro.so "$assets"
done
dotnet run -c Release --project tests/Oracle.Checks -- "$assets" --game-selector --startup-attract --file-selection --prologue --opening-story --named-dialogue --save-menu --progress-slot
godot --path src/Oracle.Godot
# To bypass the selector for development:
godot --path src/Oracle.Godot -- --game=ages
godot --path src/Oracle.Godot -- --game=seasons
```

The shared follower can also be inspected in Seasons without staging the
unimplemented Ribbon handoff. This explicitly starts after Rosa has joined:
```sh
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0177 --play-room --spawn-tile=44 --spawn-facing=0 --fixture-follower=4848
```
Walk east on the beach to see Rosa consume Link’s same native movement trail.

To verify the Ages meadow gate and extract Nayru’s source illustration
without replaying the story in Godot:
```sh
python3 tools/capture_story_panorama.py external/oracles-disasm/ages.gbc "$assets" --game ages --gambatte /path/to/gambatte_libretro.so
```


With no game argument the frontend opens the stacked game selector. Up and
Down change games; Z, Enter or controller A/Start launch the selected game.
Click either game panel to launch it. An explicit `--game=ages` or
`--game=seasons` bypasses the selector. For the layout inspector and gameplay
diagnostics, pass the explicit room and check options below.

## Build and run

Install the [.NET 10 SDK (LTS)](https://dotnet.microsoft.com/download/dotnet/10.0)
and Godot 4.7.1 **.NET**. Confirm that `dotnet --list-sdks` shows a 10.0 SDK.
The [oracles-disasm](https://github.com/stewmath/oracles-disasm) submodule
pins the reference revision at `external/oracles-disasm`. Initialize it
after switching to this branch (or clone with `--recurse-submodules`).

Build the reference ROMs with Bash (WSL or MSYS2 on Windows), GNU Make,
Python 3 with PyYAML, and **stock WLA-DX 10.6** (`wla-gb` and `wlalink`
on PATH). From this branch's root:

```sh
git submodule update --init -- external/oracles-disasm
bash tools/build_reference_roms.sh
```

The build produces `ages.gbc`, `seasons.gbc`, and their matching `.sym`
files inside the submodule. The helper checks both ROM hashes before they
are used by the importer. The Seasons hash is the expected stock-toolchain
build, not the physical cartridge hash. Set `JOBS` to change the default
eight build workers. Run the same command after updating the pin.

To import layouts and check the Godot project:

```sh
dotnet run -c Release --project tools/Oracle.Import -- external/oracles-disasm src/Oracle.Godot/assets/oracle
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle
dotnet build src/Oracle.Godot -t:Rebuild -p:Optimize=true
godot --headless --path src/Oracle.Godot -- --game=ages --room=040e --check
godot --headless --path src/Oracle.Godot -- --game=seasons --room=0400 --check
```

Use the command name of your Godot .NET executable in place of `godot`.
Remove `--headless` and `--check` to see the inspector. Generated packs and
ROMs are not committed. Do not copy old save files to this branch.

[Architecture and evidence rules](docs/architecture.md)

### Inspect representative logical entrances

Pass both ROMs from the verified submodule build to import native room and
movement data alongside the layouts.

```sh
dotnet run -c Release --project tools/Oracle.Import -- external/oracles-disasm src/Oracle.Godot/assets/oracle external/oracles-disasm/ages.gbc external/oracles-disasm/seasons.gbc
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --entrances
godot --headless --path src/Oracle.Godot -- --game=ages --entry=maku --rescued --check
godot --headless --path src/Oracle.Godot -- --game=seasons --entry=temple --season=winter --lava --check
```

### Render those room backgrounds

With the same reference ROMs and their matching sibling WLA `.sym` files:

```sh
python3 -m pip install pyboy==2.9.0
python3 tools/capture_room_backgrounds.py external/oracles-disasm/ages.gbc external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --backgrounds
godot --path src/Oracle.Godot -- --game=seasons --entry=temple --season=winter --lava --background
```

PyBoy is only needed to generate the captures or refresh the reference.
The Godot preview needs neither an emulator nor ROM files at runtime.

### Verify ordinary ground walking

Generate the compiled data with the same two-ROM importer command above.
The optional native oracle takes each ROM and its sibling `.sym` file:

```sh
python3 tests/trace_ground_walking.py external/oracles-disasm/ages.gbc external/oracles-disasm/seasons.gbc
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --walking
godot --headless --path src/Oracle.Godot -- --game=ages --check-walk
godot --headless --path src/Oracle.Godot -- --game=seasons --check-walk
```

### Walk around the preview rooms

Regenerate the captures and the two-ROM importer output after upgrading from
an older branch revision. Use the arrow keys or a mapped controller D-pad.
The marker is not Link's sprite. Adjacent walls use ordinary quadrants and native
special-tile stripes, but the preview will not enter a special terrain state.
Use `--show-probes` to see special collision bytes and their blocking stripes.
The preview does not open doors, warp between rooms or run scene scripts.

```sh
godot --path src/Oracle.Godot -- --game=ages --entry=maku --walk-preview
godot --path src/Oracle.Godot -- --game=seasons --entry=temple --walk-preview
```

The same Godot input path can replay a 37-tick ROM trace in each default room:

```sh
python3 tests/trace_ground_walking.py external/oracles-disasm/ages.gbc external/oracles-disasm/seasons.gbc --room-packs src/Oracle.Godot/assets/oracle
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --backgrounds --walking --room-walking
godot --headless --path src/Oracle.Godot -- --game=ages --entry=maku --check-room-walk
godot --headless --path src/Oracle.Godot -- --game=seasons --entry=temple --check-room-walk
```

### Inspect ordinary room-edge requests

After generating the same packs, the boundary preview walks to the right edge
of each default room and shows the request. This verifies the pre-scroll step;
the destination room is not loaded.

```sh
python3 tests/trace_room_boundaries.py external/oracles-disasm/ages.gbc external/oracles-disasm/seasons.gbc
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --boundaries
godot --headless --path src/Oracle.Godot -- --game=ages --entry=maku --check-boundary
godot --headless --path src/Oracle.Godot -- --game=seasons --entry=temple --check-boundary
godot --path src/Oracle.Godot -- --game=seasons --entry=temple --boundary-preview
```

The ROM matrix covers small and large edges, corners, input, delays,
lockouts, knockback and the Ages outdoor map limits on dry ground.
Forced transitions, water/ledge rules and scrolling remain separate work.

### Walk from the Ages Maku Tree into the Maku Path

After generating the compiled data and room backgrounds above, capture the
Ages Link sprite and start the rescued passage:

```sh
python3 tools/capture_link_walk.py external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle --game ages
python3 tools/capture_maku_tree.py external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle
python3 tools/capture_maku_advice.py external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle
godot --path src/Oracle.Godot -- --game=ages --maku-crossing
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-crossing
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-doorway
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-dungeon
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-road
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-road-exit
godot --path src/Oracle.Godot -- --game=ages --replay-maku-road
python3 tests/trace_maku_warp.py external/oracles-disasm/ages.gbc
python3 tests/trace_maku_path.py external/oracles-disasm/ages.gbc --road
python3 tests/trace_maku_path.py external/oracles-disasm/ages.gbc --road-exit
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --maku-crossing --maku-road
```

Walk south from the Maku Tree into Lynna City. From the city arrival, go
down the central stairs, loop left around the cliff, then walk north into
its west door to enter Maku Path. Walk south from inside to return to the
city door; step away before re-entering. From the path entrance,
head north through rooms `$0403`, `$0402` and `$0401`, walking around the
stone in `$0403` without using the bracelet. Return south by the same
route. The town door is a warp; all six passages between the dungeon
rooms use ordinary scrolling. The headless round trip checks 1,402 world
ticks; the visual replay hands you the controls at the northern arrival.
Climb the stairs in `$0401` and continue north through the door to the
present Maku Tree. To go back through that door, step east off the
threshold and walk west onto it. Arriving on either side does not
immediately send you back. The two-way north-door replay verifies 1,115
world ticks, including both handoffs and Link's original subpixel position.
Entering
from Lynna City shows the original US ROM title, **Maku Road**, and sets
the dungeon checkpoint. The title does not replay when scrolling back
from the next room.

The Maku Tree and its flower initialize on entry and animate at the
original idle timing. The default is story state 4. Walk up to the tree
and press Z or controller A for its original advice; Z/X (A/B) advance the
pages. Link remains still until the box closes. Use `--maku-state=7` for the
frowning idle sequence without advice. Faster text reveal, other NPC
conversations and saving the map hint are outside this preview.

For the shared-room version of the rescued Tree and Lynna City pair, run
`godot --path src/Oracle.Godot -- --game=ages --maku-tree-shared`. The loader
uses imported story-dependent tilesets and gate tiles, and the original Tree
sprite restarts on a new visit. State 4 gives advice; state 7 shows the frown
without advice. This covers the two-room round trip; the older passage
fixture still supplies the connected dungeon-route reference.

### Walk inside the Ages Maku Path

After regenerating the compiled data, backgrounds and Ages Link sprite:

```sh
godot --path src/Oracle.Godot -- --game=ages --maku-path
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-path
python3 tests/trace_maku_path.py external/oracles-disasm/ages.gbc --connected
python3 tests/trace_maku_path.py external/oracles-disasm/ages.gbc --door-grid
python3 tests/trace_maku_path.py external/oracles-disasm/ages.gbc --scroll
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --maku-path
```

This start places Link just inside the original Lynna City doorway, in
room `$0404`. Explore the 240×176 room through the original 160×128 field.
The same room is connected to the city in `--maku-crossing`.
Only the connected route continues into the northern room. Objects and dungeon state are outside this slice.

### Lift the Maku Road stone with the Power Bracelet

This separate Ages development fixture starts in room `$0403`, facing the
central stone with the Power Bracelet already on A. It does not change story
equipment or give the bracelet to Link in the connected route. The playable
shortcut uses the shared room engine, which reads the floor replacement from
the native breakable-tile table. The first supported case is a north-facing
lift of an ordinary Ages dungeon stone, with carry, drop and throws in all
four directions. The original bracelet checks remain reference diagnostics.

```sh
python3 tools/capture_maku_bracelet.py external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle
godot --path src/Oracle.Godot -- --game=ages --maku-bracelet
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-bracelet
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-bracelet-throw
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --maku-bracelet
```

Hold Z, then hold Down to pull away from the stone. Releasing Z before
the lift cancels the grab; pausing Down restarts the pull clock. Once
the stone is overhead, walk with the arrow keys. The state and collision
traces cover the north-facing grab, interruption, cancellation, release
during the hoist, and walking back onto the modified tile. The floor patch,
Link's lift, and carried stone art come from the original CGB renderer.
Release Z once the stone is held. Tap Z alone to drop it at Link's feet,
or tap Z with an arrow held to throw it. Native traces verify the four
flight directions, release while facing either side, hitting a dry wall,
ground impact, and Link regaining movement. Throw and dry debris sprites
come from the original CGB renderer. Other lift targets, item interactions,
pit effects, sound and persistence across rooms are outside this fixture.

### Enter past Maku Road from Lynna Village

The Ages preview starts near the real village doorway in the rescued story
state. Walk up to enter room `$040d`, dismiss the original Maku Road
title with Z or X, and walk south to return. Walk north to reach the first
interior room `$040c` and turn around to scroll back. Or push the block
north, walk around it, and take the open shutter into `$040a`. Three
Keese spawn and fly using the original room rules. Touching a Keese
damages and knocks back Link. One ordinary floor block can be pushed
from any side if its destination is clear. Push it east, detour around it,
and reach the east opening to enter `$040b` through the native west-shutter
entrance. Three Gels now appear, inch toward Link and hop using the
original movement and animation. On contact a Gel latches onto Link
without damage, slows him down, and releases sooner when you tap buttons.
Defeat all three Gels with the test sword to reopen the shutters and take
the north exit into `$0408`. The locked west door from `$040a` is not
implemented yet. In `$0408`, move the blocks and follow the floor around
the pits to the pressure switch.
Stepping on it reveals the chest. Face it from below and press Z (A)
to open it and collect the Small Key. The key is counted for this
dungeon only. Retrace the passage south and west: the Gels stay defeated
during this return, and their west shutter opens. Push against the locked
west door in `$040a` to spend the key and enter `$0409` through its
east shutter. From that entrance, three ordinary block pushes clear the
maze and reveal the staircase. Take it down to the side-view chamber,
collect the 30 Rupees, and climb back to the same staircase. The stair
remains open, placed blocks reset, and the Rupees stay in the wallet.
After the climb, solve the remaining block route to the floor button
and take the north shutter into `$0406`. The two Stalfos walk in their
original patterns and hurt Link on contact. The same L1 sword can defeat
them, with native ground recoil, smoke, and remembered enemy slots.
When their smoke clears, the ordinary pushblock unlocks. Move it to
open the east shutter and walk into the torch room at `$0407`.
The torches are already lit. Cross the center stair and use the north
steps to reach the past Maku Tree (`$0138`). Step off the landing before
using the same doorway to return. The saved-state preview lets Link
talk to the Maku Sprout and repeat her original line. The full rescue
scene plays end to end in the rescue replay, with the Sprout present
through combat and reacting to the original enemy-count cues. The opening admits the
unsaved Sprout, runs the original dialogue and Moblin hops, and
hands off to live combat when Link approaches. A separate combat
replay verifies the rest of the fight. It admits the
two Masked Moblins at their source positions, shows their original
movement, and proves one sword defeat. Shared enemy arrows are active
in that encounter; separate checks cover sidestepping, taking a hit,
and deflecting an arrow with the sword. The rescue battle replay
also fights both enemies and triggers the original warning and victory
lines. The connected rescue-gate replay follows the victory through the
scripted walk, original thank-you dialogue, gate opening, and return of
movement. The full departure replay adds the original goodbye and
takes Link back into past Lynna Village.
Before leaving `$0406`, take the optional Piece of Heart from the
northwest alcove; its pickup, held pose, and native textbox are playable.
Generate the room, Link, and textbox packs described above, plus the
pushblock and Keese captures:

```sh
python3 tools/capture_maku_push.py external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle
godot --path src/Oracle.Godot -- --game=ages --maku-past-road
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-past-road
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-past-interior
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-past-shutter
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-keese
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-keese-contact
python3 tests/trace_maku_path.py external/oracles-disasm/ages.gbc --past-doorway
python3 tests/trace_maku_path.py external/oracles-disasm/ages.gbc --past-interior
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-east
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-gels
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-gel-latch
python3 tests/trace_maku_path.py external/oracles-disasm/ages.gbc --past-east
python3 tools/capture_maku_push.py external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle --verify-east-route
```

### Test ordinary Masked Moblin admission

The generic room loads the original fixed Masked Moblin and uses the
same arrow phase as the Maku story encounter. The arrow replay pins a
test seed and pauses when the first native projectile appears.

```sh
python3 tests/trace_ordinary_archer.py external/oracles-disasm/ages.gbc
godot --path src/Oracle.Godot -- --game=ages --logical-room=0062 --play-room --room-actors --fixture-sword --fixture-drop-seed=4f3a --spawn-tile=37 --replay-room-arrow
```

Arrows, defeat smoke, and loot use the same room-local part slots.
This replay uses ordinary movement and sword inputs and pauses when
the defeated archer's heart appears while its arrow is still active.

```sh
godot --path src/Oracle.Godot -- --game=ages --logical-room=0062 --play-room --room-actors --fixture-sword --fixture-drop-seed=0001 --spawn-tile=24 --replay-room-part-overlap
```

The sword-bearing variant uses the same base patrol and pursuit engine
as the Darknut, with its own native chase timing. The fixed Moblin in
Seasons room `$00cc` can be fought with the preview's level-one sword.
The same fixed room engine admits both variants together in Ages
`$0441`. Its two swords initialize before any arrows occupy the shared
part slots. No mixed-room class is required.

```sh
python3 tools/capture_sword_moblins.py seasons external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle
python3 tests/trace_sword_moblins.py seasons external/oracles-disasm/seasons.gbc
godot --path src/Oracle.Godot -- --game=seasons --season=spring --logical-room=00cc --play-room --room-actors --spawn-tile=45
```

```sh
python3 tools/capture_sword_moblins.py ages external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle
python3 tests/trace_sword_moblins.py ages external/oracles-disasm/ages.gbc
godot --path src/Oracle.Godot -- --game=ages --logical-room=0441 --play-room --room-actors --spawn-tile=68 --replay-room-arrow
```

### Test ordinary Ages Tektites

The generic room loads fixed Tektites from the original object table.
The native position, jump height, landing, animation, and RNG agree
across three recorded runs. A ground-level sword can defeat a Tektite
but cannot reach the top of its leap.

```sh
python3 tools/capture_tektites.py external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle
python3 tests/trace_tektites.py external/oracles-disasm/ages.gbc
godot --path src/Oracle.Godot -- --game=ages --logical-room=0031 --play-room --room-actors --spawn-tile=36 --replay-tektite-leap
```

For a room mixing fixed and random placement, Ages `$0042` places two
red Sword Masked Moblins first, then rolls locations for two Tektites.
The same native order works with the earlier room defeat bits set.

```sh
python3 tools/capture_sword_moblins.py ages external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle --red
python3 tests/trace_mixed_tektites.py external/oracles-disasm/ages.gbc
godot --path src/Oracle.Godot -- --game=ages --logical-room=0042 --play-room --room-actors --spawn-tile=65 --replay-tektite-leap
```

### Test ordinary Ages Moldorms

The same fixed object spawns in Moonlit Grotto (`$0454`) and Skull
Dungeon (`$0492`). The head reflects off walls and both tails follow
its movement with their own native delay. In the Grotto test, four
level-one sword strikes match the original recoil, tail removal, and
enemy count through the end of the smoke puff. Random and mixed-enemy
Moldorm rooms are not admitted yet.

```sh
python3 tools/capture_moldorm.py external/oracles-disasm/ages.gbc --art src/Oracle.Godot/assets/oracle
python3 tools/capture_moldorm.py external/oracles-disasm/ages.gbc --combat
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --moldorm
godot --path src/Oracle.Godot -- --game=ages --logical-room=0454 --play-room --room-actors
```

### Test ordinary Ember Seeds and torch ignition

Both games use the same Seed Satchel flight and torch contact system.
Native checks cover a dry-floor throw toward a real torch, a miss, and
an idle update in Ages `$05a8` and Seasons `$0461`. The two hits each
consume one Ember Seed and light only the contacted torch. This slice
covers ordinary untimed torches; dark-room palette fades, other seed
types, water and pit behavior, and room puzzle rewards are separate.

```sh
python3 tools/verify_ember_torches.py ages external/oracles-disasm/ages.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/verify_ember_torches.py seasons external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --ember-torches
godot --path src/Oracle.Godot -- --game=ages --logical-room=05a8 --play-room --spawn-tile=66 --fixture-ember
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0461 --play-room --spawn-tile=4c --fixture-ember
```

Face up and press X. The fixture supplies the Satchel and two Ember
Seeds; it does not grant them through the story.

### Test ordinary lava recovery

The native terrain classifier admits lava independently of room identity.
After the splash and sinking animation, lava uses the same local recovery
as an ordinary pit: Link returns to the checkpoint, takes half a heart
of damage, and regains input. The two replays match 110 original updates
each, including the approach and movement after recovery.

```sh
python3 tools/verify_lava_fall.py ages external/oracles-disasm/ages.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/verify_lava_fall.py seasons external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --lava-fall
godot --path src/Oracle.Godot -- --game=ages --logical-room=046a --play-room --spawn-tile=64
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0106 --play-room --spawn-tile=43
```

Walk up into the lava from the selected dry tile. This covers ordinary
top-down sinking and recovery, not ring effects or special traversal.

### Test ordinary equipment assignment

The shared inventory keeps B, A and 16 storage slots in native grant
order. The equipment cursor wraps with the ROM's original offsets.
Assigning an ordinary item exchanges it with the chosen button, even
when a slot is empty. The room preview pauses while the menu is open.

```sh
python3 tools/verify_equipment_menu.py ages external/oracles-disasm/ages.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/verify_equipment_menu.py seasons external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --equipment-menu
godot --path src/Oracle.Godot -- --game=ages --logical-room=0010 --play-room --spawn-tile=11 --fixture-equipment
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0010 --play-room --spawn-tile=53 --fixture-equipment
```

Open the equipment screen with Enter or controller Start. Use arrows to
move and X/Z to assign to B/A. The fixture stocks ordinary items so
pressing X on the first storage slot equips the boomerang. This covers
the equipment grid, not the other inventory pages or seed/tune selectors.

### Test northbound minecart doors

A rail continuation requests the original door transition. The rail
changes first, then its collision after the six-update interleave. The
ordinary large-room scroll carries the occupied cart into the next room,
where the matching door closes behind it. The paired routes compare
approach, camera scroll, and onward cart movement with the original ROMs.

```sh
python3 tools/verify_rail_doors.py ages external/oracles-disasm/ages.gbc
python3 tools/verify_rail_doors.py seasons external/oracles-disasm/seasons.gbc
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --rail-doors
godot --path src/Oracle.Godot -- --game=ages --logical-room=0433 --play-room --spawn-tile=3d
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0415 --play-room --spawn-tile=28
```

Hold Left briefly to board. The verified routes reach Ages $042f and
Seasons $040f without dropping the rider. Other orientations, complete
minecart routes and interactions with enemies are separate.

### Test boarding and riding minecarts

The native dungeon-static object tables provide the cart positions.
Pushing against a cart mounts it after the original contact delay and
hop. One rail controller then interprets the original track table against
the room's current tiles. The two replays validate boarding and the
first in-room rail segment, including a corner in Ages. This does not
verify whole routes, minecart doors, or dismount timing.

```sh
python3 tools/verify_minecart.py ages external/oracles-disasm/ages.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/verify_minecart.py seasons external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --minecarts
godot --path src/Oracle.Godot -- --game=ages --logical-room=0478 --play-room --spawn-tile=97
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0415 --play-room --spawn-tile=28
```

Hold Up in Ages or Left in Seasons to board. No fixture places the cart.

### Test fixed Pieces of Heart

The two original room-object encodings feed the same ground pickup and
heart progression. The room flag prevents repeat collection. Each of the
four native counter presentations is captured in both games. A normal
piece refills health at the end of its message. On the fourth, the count
resets during the presentation, but maximum health only increases when
the player acknowledges the award.

```sh
python3 tools/verify_heart_pieces.py ages external/oracles-disasm/ages.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/verify_heart_pieces.py seasons external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --heart-pieces
godot --path src/Oracle.Godot -- --game=ages --logical-room=000d --play-room --spawn-tile=47 --fixture-heart-pieces=3
godot --path src/Oracle.Godot -- --game=seasons --logical-room=002d --play-room --spawn-tile=14 --fixture-heart-pieces=3
```

Move up in Ages or left in Seasons, then use Z or X at the prompt.
The fixture supplies three prior pieces and starts Link one heart below
full health, but the fourth piece is the native room object.

### Test dungeon crystal switches

The room object stream supplies crystal parts, their bit masks, and
linked tiles. The native replacement table supplies the off and on
tiles. A Level 1 boomerang hit flips the crystal and recalls the weapon;
the connected tile changes one update later. A second throw reverses
both. The paired dungeon replays verify this sequence in both games.

```sh
python3 tools/verify_crystal_switch.py ages external/oracles-disasm/ages.gbc
python3 tools/verify_crystal_switch.py seasons external/oracles-disasm/seasons.gbc
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --crystal-switches
godot --path src/Oracle.Godot -- --game=ages --logical-room=042f --play-room --spawn-tile=78 --fixture-boomerang
godot --path src/Oracle.Godot -- --game=seasons --logical-room=040f --play-room --spawn-tile=32 --fixture-boomerang
```

Tap Right and X together, wait for the boomerang to return, and press X
again. This covers ordinary dungeon crystals, not overworld switches or
other weapons.

### Test the Level 1 boomerang

Ages and Seasons share one returning projectile and the same native
terrain rules used by ranged seeds. Tests replay a full throw and an early
wall rebound in each game, checking fixed-point coordinates, return
state, and catch cooldown. This slice covers ordinary flight, not enemy
hits, switches, or the Seasons magic boomerang.

```sh
python3 tools/verify_boomerang.py ages external/oracles-disasm/ages.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/verify_boomerang.py seasons external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --boomerang
godot --path src/Oracle.Godot -- --game=ages --logical-room=0010 --play-room --spawn-tile=11 --fixture-boomerang
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0010 --play-room --spawn-tile=53 --fixture-boomerang
```

Tap Right and X together to throw east. The fixture supplies the ordinary
boomerang; it does not change item acquisition.

### Test ordinary Pegasus Seed movement

The Satchel selects between Ember and Pegasus Seeds. A Pegasus Seed
starts the original 480-update boost, makes ordinary walking 50% faster,
and does not consume another seed while the boost is active. Original
traces compare the complete boost and return to normal speed in each game.

```sh
python3 tools/verify_pegasus_seeds.py ages external/oracles-disasm/ages.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/verify_pegasus_seeds.py seasons external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --pegasus
godot --path src/Oracle.Godot -- --game=ages --logical-room=0010 --play-room --spawn-tile=11 --fixture-pegasus
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0010 --play-room --spawn-tile=53 --fixture-pegasus
```

Press X and move. The fixture supplies the Satchel, three Pegasus Seeds,
and the native activation cloud. This check covers ordinary dry ground,
not ring effects or the later footstep dust.

### Test Level 1 Roc's Feather jumps

The two games share a top-down jump controller with ROM-derived vertical
impulse, gravity and horizontal velocities. The replays cross one real
dungeon pit per game, compare all 62 position and elevation updates, and
check that simply walking into the same pit still falls.

```sh
python3 tools/verify_roc_feather.py ages external/oracles-disasm/ages.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/verify_roc_feather.py seasons external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --roc-feather
godot --path src/Oracle.Godot -- --game=ages --logical-room=0412 --play-room --spawn-tile=71 --fixture-feather
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0402 --play-room --spawn-tile=25 --fixture-feather
```

Hold right and press X to clear the pit. This proof includes the native
east-facing jump sprite. The Roc's Cape, side-view jumping and special
airborne interactions are separate.

### Test Pegasus-assisted Roc's Feather jumps

The same jump controller uses boosted walking speed at takeoff when Pegasus
is active. Ages and Seasons each have a native 62-update replay over a
two-tile gap, plus an unboosted attempt that falls short.

```sh
python3 tools/verify_pegasus_jump.py ages external/oracles-disasm/ages.gbc
python3 tools/verify_pegasus_jump.py seasons external/oracles-disasm/seasons.gbc
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --running-jump
godot --path src/Oracle.Godot -- --game=ages --logical-room=0412 --play-room --spawn-tile=95 --fixture-running-jump
godot --path src/Oracle.Godot -- --game=seasons --logical-room=042b --play-room --spawn-tile=63 --fixture-running-jump
```

Press Z to start the boost, then hold Right and press X to jump.

### Test ordinary flipper swimming

Ages and Seasons share one surface-swimming controller. The imported
movement table supplies the original velocities. Each game's tests walk
into two tiles of ordinary water, swim to shore, and repeat with a pause
and restart in the middle. They compare 110 updates per run for position
and the native dry, entry and swimming states.

```sh
python3 tools/verify_flippers.py ages external/oracles-disasm/ages.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/verify_flippers.py seasons external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --flippers
godot --path src/Oracle.Godot -- --game=ages --logical-room=0056 --play-room --spawn-tile=32 --fixture-flippers
godot --path src/Oracle.Godot -- --game=seasons --logical-room=002c --play-room --spawn-tile=35 --fixture-flippers
```

Walk right into the water and keep going to the opposite bank. The fixture
grants only the passive flippers. Verification covers ordinary surface
swimming and the east-facing sprite; it does not cover dives, button
boosts, dangerous water, the Mermaid Suit, or acquiring the flippers.

### Test cracked dungeon passages

The two sides of a cracked dungeon passage now use the same persistent
room-edge flags as key doors. The importer reads the original directional
flags and replacement tile. In Ages `$048d` to `$0487` and Seasons
`$0410` to `$040c`, native item update 118 opens the north passage and
sets the corresponding south flag in the neighboring room. The runtime
check walks both directions after opening it.

```sh
python3 tools/verify_cracked_passages.py ages external/oracles-disasm/ages.gbc
python3 tools/verify_cracked_passages.py seasons external/oracles-disasm/seasons.gbc
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --cracked-passages
godot --path src/Oracle.Godot -- --game=ages --logical-room=048d --play-room --spawn-tile=12 --fixture-bomb
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0410 --play-room --spawn-tile=17 --fixture-bomb
```

Face north, press X twice with a short pause between presses, and wait
for the passage to open. Walk through and back without using another item.
This covers paired dungeon passages, not overworld cave or story flags.

### Test ordinary Oracle bomb-item drops

Both games use the same inventory-item controller for lifting, stationary
release, bounce, fuse and burst. The importer supplies the native tile
sweep, and the room's existing break rules supply each replacement. The
two native traces include a successful bush replacement and the whole
151-update item lifecycle, with Link damage isolated from this check.

```sh
python3 tools/verify_oracle_bomb.py ages external/oracles-disasm/ages.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/verify_oracle_bomb.py seasons external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --oracle-bomb
godot --path src/Oracle.Godot -- --game=ages --logical-room=0006 --play-room --spawn-tile=52 --fixture-bomb
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0024 --play-room --spawn-tile=61 --fixture-bomb
```

Face north. Press X to bring out an item, then press X again while standing
still to drop it next to the bush. The fixture supplies the equipment and
three items. Directional throws, damage, hazards and scripted cracked
passages are not part of this check.

### Test ordinary outdoor digging

Both games use the same shovel action. The ROM supplies the directional
tool offset and which metatiles can be dug, with the original replacement
tile and collision for that room. Native replays verify that the tile
changes at update five, the dirt effect expires, and digging the same
spot again does not replace it or spawn more dirt.

```sh
python3 tools/verify_shovel.py ages external/oracles-disasm/ages.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/verify_shovel.py seasons external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --shovel
godot --path src/Oracle.Godot -- --game=ages --logical-room=00a3 --play-room --spawn-tile=44 --fixture-shovel
godot --path src/Oracle.Godot -- --game=seasons --logical-room=00c9 --play-room --spawn-tile=32 --fixture-shovel
```

Take a short step north and press X. This proves ordinary terrain digging
and north-facing presentation. Special dig triggers, Gasha maturity,
and the full loot distribution are separate.

### Test ordinary dungeon pot lifting

The Power Bracelet reads the same imported tile break rules in both games.
It replaces a lifted pot with the original floor tile and runs the shared
carry and drop sequence. Replays compare 51 input updates per ROM, including
the collision change, Link's movement, and the falling pot state.

```sh
python3 tools/verify_lifted_pots.py ages external/oracles-disasm/ages.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/verify_lifted_pots.py seasons external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --bracelet-pots
godot --path src/Oracle.Godot -- --game=ages --logical-room=0415 --play-room --spawn-tile=69 --fixture-bracelet
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0428 --play-room --spawn-tile=7c --fixture-bracelet
```

Walk north into the pot, hold Z, and pull down until Link is carrying it.
Let go, then press Z again without moving to drop it. The fixture grants
only the Bracelet. This check covers the north-facing grab, dry-floor
drop, and native lift and breaking sprites. Other grabbing directions,
directional carrying animations, thrown hits and pot contents are separate.

### Test ranged Ember Seeds

The Ages Seed Shooter and Seasons level-one Slingshot share ranged
Ember motion and torch contact. Each uses its original launch offsets,
terrain rules and impact behavior. Native replays check firing on release
in Ages, firing on press in Seasons, an Ages shot that lights a torch
after a wall bounce, and a Seasons shot that burns out against a wall
without lighting the torch.

```sh
python3 tools/verify_ranged_ember.py ages external/oracles-disasm/ages.gbc
python3 tools/verify_ranged_ember.py seasons external/oracles-disasm/seasons.gbc
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --ranged-ember
godot --path src/Oracle.Godot -- --game=ages --logical-room=05a8 --play-room --spawn-tile=76 --fixture-ranged-ember
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0464 --play-room --spawn-tile=32 --fixture-ranged-ember
```

Face up in Ages and hold then release X. Face right in Seasons and press X.
The fixture supplies equipment and two Ember Seeds, but the normal controls
must fire the seed and hit the torch. Launcher stance artwork, the Hyper
Slingshot, other seeds, enemy interactions and the full puzzle routes are
outside this check.

### Replay the two ranged torch puzzles

Start on ordinary dungeon floor with test-equipped launchers and five
Ember Seeds. Ages pushes the three east blocks into the pit and ricochets
two shots to reveal Moonlit Grotto's chest. Seasons boards in room
`$0465`, rides west to `$0464`, and lights three torches from the
moving cart to reveal the Dancing Dragon chest. The original and engine
agree on torch order, reveal timing, and the Seasons solved flag.
Mounted aiming is also verified in Ages: the shooter fires east while
the cart keeps moving west. These are puzzle replays, not tests of
collecting the chests or defeating the Grotto enemy roster.

```sh
python3 tools/verify_fired_torch_routes.py ages external/oracles-disasm/ages.gbc --replay-input /tmp/ages-torches.input
python3 tools/verify_fired_torch_routes.py seasons external/oracles-disasm/seasons.gbc --replay-input /tmp/seasons-torches.input
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --ranged-ember --minecarts
godot --path src/Oracle.Godot -- --game=ages --logical-room=0455 --play-room --room-actors --spawn-tile=7c --spawn-facing=3 --fixture-ranged-ember=5 --room-input-replay=/tmp/ages-torches.input
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0465 --play-room --room-actors --spawn-tile=94 --spawn-facing=3 --fixture-ranged-ember=5 --room-input-replay=/tmp/seasons-torches.input
```

### Collect a Gasha Seed from a chest

The same chest and inventory logic handles the Gasha Seed in Ages'
Moonlit Grotto and Seasons' Poison Moth's Lair. The original seed sprite
rises from the opened chest, then the original text appears and the seed
is added once. Checks include the original 9-to-10 stock change, the
99-seed cap, and seeing an open chest on re-entry. Planting and harvesting
are separate mechanics.

```sh
python3 tools/verify_gasha_chests.py ages external/oracles-disasm/ages.gbc --art-directory src/Oracle.Godot/assets/oracle --replay-input /tmp/ages-gasha.input
python3 tools/verify_gasha_chests.py seasons external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle --replay-input /tmp/seasons-gasha.input
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --gasha-chests
godot --path src/Oracle.Godot -- --game=ages --logical-room=0455 --play-room --room-actors --spawn-tile=7c --spawn-facing=3 --fixture-ranged-ember=5 --room-input-replay=/tmp/ages-gasha.input
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0444 --play-room --room-actors --spawn-tile=96 --spawn-facing=0 --room-input-replay=/tmp/seasons-gasha.input
```

### Plant a Gasha Seed

Exposed soft-soil spots come from the original `$b6` object records and
live room tiles. Both games show the original Yes/No prompt and refuse
planting without seeds. A confirmed Yes spends one seed and restores the
sprout on re-entry. No leaves the soil and inventory unchanged. Hidden
soil, tree growth and harvesting have separate behavior.

```sh
python3 tools/verify_gasha_planting.py ages external/oracles-disasm/ages.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/verify_gasha_planting.py seasons external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --gasha-planting
godot --path src/Oracle.Godot -- --game=ages --logical-room=0155 --play-room --room-actors --spawn-tile=22 --spawn-facing=3 --fixture-gasha-stock=10
godot --path src/Oracle.Godot -- --game=seasons --logical-room=001f --play-room --room-actors --spawn-tile=41 --spawn-facing=0 --fixture-gasha-stock=10
```

Walk west in Ages or north in Seasons, then press Z near the soil.
Left/Right changes the selection; X moves the cursor to No, and Z
confirms. The fixture stocks ten seeds; it does not plant them.

### Test torch-triggered chest reveals

The shared room interpreter reads the torch condition and reveal sequence
from the imported dungeon script. Ages Moonlit Grotto (`$0455`) waits
for two lit torches. Seasons Dancing Dragon Dungeon (`$0464`) waits
for three, sets its room flag, and remembers the solve on re-entry.
The checks cover the missing-torch case and make sure a collected
chest does not replay the reveal.

```sh
python3 tools/verify_torch_rewards.py ages external/oracles-disasm/ages.gbc
python3 tools/verify_torch_rewards.py seasons external/oracles-disasm/seasons.gbc
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --torch-rewards
godot --path src/Oracle.Godot -- --game=ages --logical-room=0455 --play-room --room-actors --spawn-tile=5c --fixture-torch-reveal=96,98
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0464 --play-room --room-actors --spawn-tile=94 --fixture-torch-reveal=34,37,88
```

The fixture lights the room's imported torches and holds the last one
until update 12, like the native probe. The engine's room script reveals
the actual chest on update 30 in Ages and 39 in Seasons. This proves the
reveal, not the playable route for shooting all torches or the Gasha Seed
award in Ages.

### Test ordinary dungeon turnstiles

Ages `$059c` and Seasons `$0426` use the same spinner controller. Both
colors and all four entry directions match each original ROM's 51-update
traces, including Link's rotation, forced exit, and color reversal.
Native room data provides the placement and color bit; the importer
extracts the turn geometry, animation clock, and per-dungeon initial states.
Story-driven relocation of the Moonlit Grotto spinner is separate.

```sh
python3 tools/verify_dungeon_spinners.py ages external/oracles-disasm/ages.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/verify_dungeon_spinners.py seasons external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --dungeon-spinners
godot --path src/Oracle.Godot -- --game=ages --logical-room=059c --play-room --spawn-tile=47
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0426 --play-room --spawn-tile=47
```

Wait briefly for initialization, then walk down into the turnstile.
The initial red turn sends Link right in Ages; the blue turn sends Link left
in the Seasons fixture.

### Test ordinary dungeon Boss Key doors

Ages room `$0412` and Seasons room `$0418` use the same push, hint, and
door state logic. Ordinary Small Key doors also run through this system
and are tested in both games. Without the matching dungeon's Boss Key, the door stays
locked and shows its original hint once per visit. Opening it does not
spend a Boss Key or a Small Key.

```sh
python3 tools/verify_dungeon_key_doors.py ages external/oracles-disasm/ages.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/verify_dungeon_key_doors.py seasons external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/capture_treasure_presentation.py ages external/oracles-disasm/ages.gbc 5100 src/Oracle.Godot/assets/oracle
python3 tools/capture_treasure_presentation.py ages external/oracles-disasm/ages.gbc 5101 src/Oracle.Godot/assets/oracle
python3 tools/capture_treasure_presentation.py seasons external/oracles-disasm/seasons.gbc 5100 src/Oracle.Godot/assets/oracle
python3 tools/capture_treasure_presentation.py seasons external/oracles-disasm/seasons.gbc 5101 src/Oracle.Godot/assets/oracle
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --boss-key-doors
godot --path src/Oracle.Godot -- --game=ages --logical-room=0412 --play-room --spawn-tile=7d --fixture-boss-key
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0418 --play-room --spawn-tile=17 --fixture-boss-key
```

Push right in Ages or up in Seasons. Remove `--fixture-boss-key` to
verify the lock and hint. The fixture equips the matching key for the
preview; it does not grant it through the story.

### Test ordinary dungeon Compass and Boss Key chests

The shared chest runner grants either item to the current dungeon,
keeps the original overhead or rising presentation, and restores the
open tile without granting again. Native tests cover five chests
across Ages and Seasons, including a separate guard that leaves the
Grotto orb-triggered Compass chest hidden until its room logic reveals it.

```sh
python3 tools/verify_dungeon_treasure.py ages external/oracles-disasm/ages.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/verify_dungeon_treasure.py seasons external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --dungeon-treasure
godot --path src/Oracle.Godot -- --game=ages --logical-room=0450 --play-room --room-actors --spawn-tile=38
godot --path src/Oracle.Godot -- --game=seasons --logical-room=044d --play-room --room-actors --spawn-tile=67
```

Walk up to the chest and press Z. This covers the awards, not the
dungeon map display or boss-door unlocking.

### Test Moonlit Grotto's four crystal switches

The room loader admits the same sword-sensitive part in all four
rooms. The compiled ROM scripts lock movement, shake the room, open
the original textbox, and save the room flag on dismissal. Completing
the group runs the separate native finale and sets its story flag.
The spinner and the rest of the surrounding dungeon progression are
not covered by this test.

```sh
python3 tools/capture_breakable_switches.py external/oracles-disasm/ages.gbc --art src/Oracle.Godot/assets/oracle
python3 tools/capture_maku_advice.py external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle --crystal-text-only
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --breakable-switches
godot --path src/Oracle.Godot -- --game=ages --logical-room=045d --play-room --room-actors --fixture-sword --spawn-tile=22
```

Face right and press X to break the first crystal. The L1 sword is
provided by the preview fixture, not through the story inventory.

### Test ordinary outdoor terrain cuts

Generate the native debris art and run the shared room preview. The Ages
fixture starts facing a bush; press X to cut it. The Seasons fixture
starts to the left of the bush; face right and press X. The level-one
sword is equipped only for the preview.

```sh
python3 tools/capture_link_swing.py external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle --game ages --debris-art
for season in spring summer autumn winter; do
    python3 tools/capture_link_swing.py external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle --debris-art --debris-season "$season"
done
python3 tools/capture_link_swing.py external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle --game ages --heart-art
python3 tools/capture_link_swing.py external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle --heart-art
for rupee in one five; do
    python3 tools/capture_link_swing.py external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle --game ages --rupee-art "$rupee"
    python3 tools/capture_link_swing.py external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle --rupee-art "$rupee"
done
godot --path src/Oracle.Godot -- --game=ages --logical-room=0063 --play-room --room-actors --fixture-sword --spawn-tile=47
godot --path src/Oracle.Godot -- --game=seasons --season=autumn --logical-room=001d --play-room --room-actors --fixture-sword --spawn-tile=56
# Fixed seed for the native random-heart hit. Face right and press X.
godot --path src/Oracle.Godot -- --game=ages --logical-room=0006 --play-room --room-actors --fixture-sword --fixture-drop-seed=011a --spawn-tile=22
# Fixed seed and one native Keese for the smoke-to-item transition. Face right and press X.
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0404 --play-room --room-actors --fixture-sword --fixture-defeated=16 --fixture-drop-seed=0001 --spawn-tile=13
```

### Test the Ages sword against Keese and Gels

`--maku-sword` equips the L1 sword for testing, not as a story
reward. It follows the same route into `$040a`. In that room, tap Z
to swing. Ordinary Keese take the hit, recoil and turn into the original
defeat puff. The headless check moves Link near an admitted Keese to
isolate the hit. The ordinary L1 swing also defeats grounded Gels in `$040b`
when they are not attached to Link. This does not award drops or unlock
the west door.

```sh
python3 tools/capture_link_swing.py external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle --game ages
godot --path src/Oracle.Godot -- --game=ages --maku-sword
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-keese-sword
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-gel-sword
python3 tests/trace_maku_path.py external/oracles-disasm/ages.gbc --past-gel-sword
python3 tests/trace_maku_path.py external/oracles-disasm/ages.gbc --past-gel-loot
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-gel-loot
godot --path src/Oracle.Godot -- --game=ages --replay-maku-gel-loot
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-gel-loot-route
godot --path src/Oracle.Godot -- --game=ages --replay-maku-gel-heart
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-gel-clear
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-pressure-chest
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-chest-key
python3 tests/trace_maku_path.py external/oracles-disasm/ages.gbc --past-chest-return src/Oracle.Godot/assets/oracle/ages-pressure-chest.orpc
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-chest-return
python3 tests/trace_maku_path.py external/oracles-disasm/ages.gbc --past-chest-return src/Oracle.Godot/assets/oracle/ages-pressure-chest.orpc --key-door
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-key-door
python3 tests/trace_maku_path.py external/oracles-disasm/ages.gbc --past-chest-return src/Oracle.Godot/assets/oracle/ages-pressure-chest.orpc --west-stairs
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-west-stairs
python3 tests/trace_maku_path.py external/oracles-disasm/ages.gbc --past-chest-return src/Oracle.Godot/assets/oracle/ages-pressure-chest.orpc --connected-reward
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-connected-rupees
python3 tests/trace_maku_path.py external/oracles-disasm/ages.gbc --past-chest-return src/Oracle.Godot/assets/oracle/ages-pressure-chest.orpc --north-switch
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-north-switch
python3 tests/trace_maku_path.py external/oracles-disasm/ages.gbc --past-chest-return src/Oracle.Godot/assets/oracle/ages-pressure-chest.orpc --stalfos
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-stalfos
python3 tests/trace_maku_path.py external/oracles-disasm/ages.gbc --past-chest-return src/Oracle.Godot/assets/oracle/ages-pressure-chest.orpc --stalfos-sword
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-stalfos-east
python3 tests/trace_maku_path.py external/oracles-disasm/ages.gbc --past-chest-return src/Oracle.Godot/assets/oracle/ages-pressure-chest.orpc --past-tree
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-past-tree
python3 tools/capture_maku_advice.py external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle --saved-sprout-only
python3 tests/trace_maku_path.py external/oracles-disasm/ages.gbc --past-chest-return src/Oracle.Godot/assets/oracle/ages-pressure-chest.orpc --saved-sprout
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-saved-sprout
godot --path src/Oracle.Godot -- --game=ages --logical-room=0138 --play-room --fixture-story-flags=12
python3 tests/trace_maku_path.py external/oracles-disasm/ages.gbc --past-chest-return src/Oracle.Godot/assets/oracle/ages-pressure-chest.orpc --south-gate
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-south-gate
python3 tests/trace_maku_path.py external/oracles-disasm/ages.gbc --past-chest-return src/Oracle.Godot/assets/oracle/ages-pressure-chest.orpc --masked-moblin
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-masked-moblin
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-arrows
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-arrow-hit
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-arrow-deflect
python3 tools/capture_maku_advice.py external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle --rescue-battle-only
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-rescue-battle
python3 tests/trace_maku_path.py external/oracles-disasm/ages.gbc --past-chest-return src/Oracle.Godot/assets/oracle/ages-pressure-chest.orpc --south-gate
python3 tools/capture_maku_advice.py external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle --rescue-gate-only
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-rescue-gate
godot --path src/Oracle.Godot -- --game=ages --replay-maku-rescue-gate  # full rescue, held as the gate opens
python3 tools/capture_maku_advice.py external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle --rescue-exit-only
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-rescue-exit
godot --path src/Oracle.Godot -- --game=ages --replay-maku-rescue-exit  # full rescue, held on the farewell
python3 tools/capture_maku_advice.py external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle --rescue-intro-only
python3 tests/trace_maku_path.py external/oracles-disasm/ages.gbc --past-chest-return src/Oracle.Godot/assets/oracle/ages-pressure-chest.orpc --masked-moblin
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-rescue-intro
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-rescue-intro-delayed
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-rescue-continuous
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-rescue-revisit
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-moblin-sword
python3 tools/capture_maku_advice.py external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle --heart-piece-only
python3 tests/trace_maku_path.py external/oracles-disasm/ages.gbc --past-chest-return src/Oracle.Godot/assets/oracle/ages-pressure-chest.orpc --heart-piece
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-heart-piece
python3 tests/trace_maku_path.py external/oracles-disasm/ages.gbc --past-gel-clear
```

### Exercise an imported encounter in the shared room player

Generate the rescue packs above, then launch the past Tree with the shared
room player's encounter and sword fixtures. The data selects the opening,
fight, reacting Sprout, closing script and the flag-gated walk to Lynna.

```sh
godot --path src/Oracle.Godot -- --game=ages --logical-room=0138 --play-room --room-actors --fixture-encounter --fixture-sword --spawn-tile=52
godot --headless --path src/Oracle.Godot -- --game=ages --logical-room=0138 --play-room --room-actors --check-encounter-opening
godot --headless --path src/Oracle.Godot -- --game=ages --logical-room=0138 --play-room --room-actors --check-encounter-opening-delayed
godot --headless --path src/Oracle.Godot -- --game=ages --logical-room=0138 --play-room --room-actors --check-encounter-continuous
godot --headless --path src/Oracle.Godot -- --game=ages --logical-room=0138 --play-room --room-actors --check-encounter-revisit
```

X swings the supplied sword in this shared-room fixture; Z or X advances text.
The revisit check walks back through the open gate and talks to the saved Sprout.

### Play the Maku Sprout rescue

Generate the Ages rescue assets with the commands above, then launch:

```sh
godot --path src/Oracle.Godot -- --game=ages --maku-rescue
```

This preview starts at the original stair arrival in the past Maku Tree
room. Use the arrow keys or D-pad to move, Z to swing the supplied L1 sword,
and Z or X to advance dialogue (controller A or B). After the opening lines,
walk up to trigger the challenge. The preview does not feed replay input or
write a save. This shortcut uses the shared room engine; the original
`--check-maku-rescue-*` commands remain available as reference diagnostics. After arriving in past Lynna Village,
head back north through the opened gate. The Sprout then has her ordinary
repeatable conversation. This state lasts for the session, not across launches.
The shared encounter runner uses room data to publish the opening tile change,
replace the scripted actors in order, and leave the observer in the room. The
room-keyed opening art pack is separate from the input traces used in checks.

### Play the Maku Road reward round trip

The Ages development fixture uses the shared room engine and starts in the
past Maku Road puzzle room `$0409`. Hold Right to move its original pushblock, then wait for the
stairs and walk north onto them. In side-view room `$0605`, climb down
the first ladder, cross right, climb up the second ladder, and head right
to the blue Rupee. Dismiss its original text with Z or X, then retrace the
route and climb out. The original stair remains open and the wallet keeps
the 30 Rupees; the block resets to its initial position.

```sh
python3 tools/capture_maku_push.py external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle --verify-reward-route
python3 tools/capture_maku_advice.py external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle
godot --path src/Oracle.Godot -- --game=ages --maku-push
godot --path src/Oracle.Godot -- --game=ages --maku-reward-ladders  # start at the ladder landing
godot --path src/Oracle.Godot -- --game=ages --maku-pit  # start near the ordinary pits in the same room
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-push
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-reward-route
godot --headless --path src/Oracle.Godot -- --game=ages --check-shared-stair-route
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --maku-push
```

The ROM traces check a continuous push, a released and restarted push,
and no input. The same movement code also matches a separate
northbound block in room `$0408`, with no stair script. Motion, changed floor and collision tiles, room flag,
smoke, and the arrival match the original. The stair script waits for
the block's trigger, not for the defeat of a visible enemy. The 843-tick
Godot replay exercises the descent, climb, pickup, both textbox gates and
the walk-off and reentry warp. It does not include native fades, warp audio,
or the dedicated ladder sprite animations.

### Collect the original Maku Road Rupee reward

The standalone Ages development fixture starts in logical side-view room
`$0605` (physical layout `$0405`) through the shared room engine, without
a top-down stair transition. Use `--maku-rupee` to start near the reward,
or `--maku-reward-ladders` to start at the ladder and climb to it. The
original `--check-maku-rupee` remains a reference diagnostic.

```sh
python3 tools/capture_maku_advice.py external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle
godot --path src/Oracle.Godot -- --game=ages --maku-rupee
godot --headless --path src/Oracle.Godot -- --game=ages --check-maku-rupee
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --maku-rupee
```

Walk right to collect the blue Rupee. The original notice pauses movement
until dismissed with Z or X. R reloads the room in the same session:
the wallet still holds 30 Rupees and the item does not respawn. The
verification compares original actor timing, position, item flag and
both textbox input gates. Save files and the route into this room are
outside the fixture.

### Enter Moonlit Grotto

The shared room player admits the thirty native room backgrounds and
collisions listed on Moonlit Grotto's two dungeon floors. Start outside
the entrance and press Up to reach the original walk-in, title, and
checkpoint. Press Z or X when the title waits for input. The south exit
returns to the same door without immediately warping back in.

```sh
python3 tools/capture_maku_advice.py external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle --moonlit-title-only
godot --path src/Oracle.Godot -- --game=ages --logical-room=00ba --play-room --spawn-tile=65
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --logical-doorway
```

This verifies room assets and the entrance/exit, not a complete dungeon run.
Crystal progression, the rotating room, and several native enemies still
need their gameplay systems.

### Walk through three spring Temple Remains rooms

Generate the background/collision captures and the Seasons Link walk pack.
From Seasons room `$0014`, hold Right to reach `$0015`, then Left to return.
To reach `$0024`, walk left to the staircase and continue Down across the
screen edge. Up returns to `$0014`. Arrow keys and the controller D-pad work. The
preview shows native ordinary Link idle, walking and wall-pushing poses.
Hold Up from the initial position to push against the north wall. Keep holding
Right after the crossing to enter an ordinary pit, or turn back quickly to
escape the pull. A fall damages Link and returns him to the room entrance. The staircase in
the west room can be climbed in both directions. Link slows on the steps
and stays in the same room.
Warp pits, recovery palette flashing, the game-over scene, movable blocks,
items and non-spring gameplay are not implemented here. The south room
shows the Darknut spawning, patrolling and chasing Link. Movement and
animation are verified against the ROM under a fixed room seed. The body
and sword can damage and knock back Link. Tap Z (or controller A) to
perform Link’s level-one sword swing. A front clash can recoil both
fighters without hurting the Darknut; a rear hit can damage it. A lethal
hit plays its short recoil and original smoke animation, and prevents immediate
respawn. The hold/charge/spin path, shields, random drops, and other items are
not implemented.

```sh
python3 tools/capture_link_walk.py external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle
python3 tools/capture_link_swing.py external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle
python3 tools/capture_link_swing.py external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle --trace
python3 tools/capture_link_swing.py external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle --duel front
python3 tools/capture_link_swing.py external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle --duel rear
python3 tools/capture_link_swing.py external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle --defeat
python3 tools/capture_temple_enemy.py external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle
python3 tools/capture_temple_enemy.py external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle --trace far
python3 tools/capture_temple_enemy.py external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle --trace near
python3 tools/capture_temple_enemy.py external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle --pair-art
python3 tools/capture_temple_enemy.py external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle --pair-trace
python3 tools/capture_temple_enemy.py external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle --contact sword
python3 tests/trace_temple_crossing.py external/oracles-disasm/seasons.gbc
python3 tests/trace_temple_crossing.py external/oracles-disasm/seasons.gbc --south
python3 tests/trace_temple_terrain.py external/oracles-disasm/seasons.gbc
python3 tests/trace_temple_terrain.py external/oracles-disasm/ages.gbc --game ages
python3 tests/trace_temple_terrain.py external/oracles-disasm/ages.gbc --game ages --sideview route
python3 tests/trace_temple_terrain.py external/oracles-disasm/ages.gbc --game ages --sideview fall
python3 tests/trace_temple_terrain.py external/oracles-disasm/seasons.gbc --stairs
dotnet run -c Release --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --temple-crossing --link-walk --temple-pit --temple-stairs --temple-enemy --link-swing
godot --headless --path src/Oracle.Godot -- --game=seasons --check-temple-crossing
godot --headless --path src/Oracle.Godot -- --game=seasons --check-temple-south
godot --path src/Oracle.Godot -- --game=seasons --temple-crossing
godot --path src/Oracle.Godot -- --game=seasons --temple-contact-preview
godot --path src/Oracle.Godot -- --game=seasons --temple-duel-front
godot --path src/Oracle.Godot -- --game=seasons --temple-duel-rear
godot --path src/Oracle.Godot -- --game=seasons --temple-defeat
```

The interactive `--temple-crossing` shortcut now opens the shared
logical-room preview at the same spring entrance, with the original Z
sword shortcut. The fixed native replay and duel checks remain
diagnostics, separate from ordinary play.

Use `--replay-temple-crossing` or `--replay-temple-south` to watch the east
and south round trips driven by the same input path. Native tests exercise
both approaches, 47 horizontal updates each way, and 39 vertical updates
each way. They do not compare live palette transitions or the full object pass.

Sprite checks compare 104 poses against the native PPU, plus facing and
movement traces, single- versus paired-wall probes, release and diagonal
sliding. Only the three-room spring preview uses these sprites.


The contact preview starts in the Darknut's lower corridor. This is a
fixture in the real room, not an additional route from the northern entrance.
The native contact verifier supports `body`, `sword`, `overlap` and `miss`.
The duel fixtures keep the Darknut initially facing east and isolate Link’s
outgoing swing in the lower corridor. In the front fixture, tap Left and Z
together. In the rear and defeat fixtures, tap Z. The defeat fixture starts
with a wounded Darknut to isolate the lethal hit. The normal preview retains patrol,
pursuit, and incoming contact damage.

### Play the Seasons first-sword chamber preview

Generate the native room and interaction packs from the pinned ROMs:

```sh
python3 tools/capture_room_backgrounds.py external/oracles-disasm/ages.gbc external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle
python3 tools/capture_maku_advice.py external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle --first-sword-only
godot --path src/Oracle.Godot -- --game=seasons --first-sword
godot --headless --path src/Oracle.Godot -- --game=seasons --check-first-sword
godot --path src/Oracle.Godot -- --game=seasons --replay-first-sword-keese
```

To inspect a base logical room instead of choosing a physical layout index,
use `--logical-room=GGII`. For example, Seasons room `0404` uses physical
layout `0504`. Ages accepts `--layout-swap`; Seasons accepts `--season=`.

```sh
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0404
python3 tools/verify_room_admission.py external/oracles-disasm/ages.gbc external/oracles-disasm/seasons.gbc
dotnet run --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --room-admission
```

This inspector shows the selected metatile layout, not a fully playable room.

With a captured tileset atlas, the same inspector assembles actual
background pixels from metatile IDs instead of loading a room image.
Capture each needed base tileset once, using a representative room:

```sh
python3 tools/capture_tileset_atlas.py seasons external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle 0014 0404
python3 tools/capture_tileset_atlas.py ages external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle 0402 0409
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0015 --atlas
dotnet run --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --tileset-atlas
```

The atlas capture also saves reusable collision and terrain properties.
For an ordinary base world build, first run `Oracle.Import` with both
ROMs, then generate the shared packs without a hand-picked room list:

```sh
python3 tools/capture_tileset_atlas.py ages external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle --all-base
python3 tools/capture_tileset_atlas.py seasons external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle --all-base
dotnet run --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --bulk-atlas
```

The bulk capture covers 2,184 Ages and 8,120 Seasons base variants,
including 88 Ages and 1,048 Seasons side-view variants. The importer
keeps dungeon-specific side-view graphics separate even when their
base tileset metadata matches. Generated packs stay local. Coverage here
means the base room can be composed, not that every room mechanic or
transition is implemented.

The Ages importer command `tools/capture_maku_push.py` also emits
`ages-floor-parts.orba`. This is the runtime artwork for the moving
block and reveal puff. The moving block sprite is selected by its
native tileset, and tile changes use the room's atlas. The old
`ages-maku-push.orpb` replay pack is only needed by the original
push fixture and regression checks.

Start the connected stair and Rupee preview with actors enabled (the room
script produces the stair):

```sh
/path/to/godot --path src/Oracle.Godot -- --game=ages --logical-room=0409 --play-room --room-actors --spawn-tile=29
```

Run the generic movement preview in any supported base room with both
files present. The preview scrolls through ordinary edges between loaded
group-0 rooms of the same tileset; authored and special exits wait for
their own handlers. Ordinary pits and stairs use the same movement
engine as the native Temple Remains fixtures. Room actors and scripts
can be enabled separately:

```sh
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0015 --play-room --spawn-tile=30
```

Add `--room-actors` to admit supported enemy objects from the catalog.
These fixtures exercise fixed and seeded random Keese placement through
the same loader:

```sh
python3 tools/capture_room_backgrounds.py external/oracles-disasm/ages.gbc external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle
python3 tools/capture_maku_push.py external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0404 --play-room --room-actors
godot --path src/Oracle.Godot -- --game=ages --logical-room=040a --play-room --room-actors
```

This preview uses the existing Keese proof packs for sprite artwork;
unsupported mixed encounters are not enabled. Supported Keese collisions
can damage and recoil Link. To start next to a Keese in the Seasons test
room, use `--spawn-tile=15`. For an explicitly equipped L1 test, launch
with `--fixture-sword --spawn-tile=24` and press X (controller B).
The default preview grants no equipment. Death/restart and saved
defeats are not yet enabled.

The same runner admits ordinary randomly placed Stalfos and runs the
imported enemy-clear chest script. The Seasons `$0419` fixture starts
with four enemies and reveals the chest 33 updates after the enemy
count reaches zero. With the generated item art and text, press Z
(controller A) from below the chest to open it and award the dungeon
map. The map is kept in the current room session; this is not the pause
map screen or a save-file change:

```sh
python3 tools/capture_tileset_atlas.py seasons external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle 0419
python3 tools/verify_random_stalfos.py external/oracles-disasm/seasons.gbc --art src/Oracle.Godot/assets/oracle/seasons-stalfos.orsa
python3 tools/verify_room_map_chest.py external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/capture_treasure_presentation.py seasons external/oracles-disasm/seasons.gbc 0418 src/Oracle.Godot/assets/oracle
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0419 --play-room --room-actors --fixture-sword
dotnet run --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --random-stalfos --logical-chest
```

For a chest-only input fixture, replace `--fixture-sword` with
`--fixture-defeated=1e --spawn-tile=67`. That starts with the four
tracked enemy slots already defeated instead of replaying the fight.

The ROM importer writes the general enemy spawn exclusions as `.orsp`.
Run `tools/verify_enemy_spawn_surfaces.py` with both ROM paths and the
generated directory to verify all profiles.

In the Seasons $0015 movement example with `--spawn-tile=30`, hold Left
to scroll into the adjacent room. To check the native map grid and the shared scroll traces:

```sh
python3 tools/verify_overworld_edges.py external/oracles-disasm/ages.gbc external/oracles-disasm/seasons.gbc
dotnet run --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --logical-scroll
```

The atlas from Seasons room `0014` also renders `0015` and `0024`
without separate room bitmaps. Room-specific graphics and animations
remain separate from base tileset composition.

Inside dungeons, the same room runner uses the imported 8×8 floor
grids, not consecutive room numbers. It handles ordinary same-floor,
same-tileset scrolls. These fixtures exercise both axes and both return
directions:

```sh
python3 tools/capture_tileset_atlas.py ages external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle 0402 0403
python3 tools/capture_tileset_atlas.py seasons external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle 056f 0570
python3 tools/verify_dungeon_layouts.py external/oracles-disasm/ages.gbc external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle
python3 tools/verify_dungeon_scrolls.py external/oracles-disasm/ages.gbc external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle
godot --path src/Oracle.Godot -- --game=ages --logical-room=0402 --play-room --spawn-tile=97
godot --path src/Oracle.Godot -- --game=seasons --logical-room=056f --play-room --spawn-tile=6d
dotnet run --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --logical-dungeon-scroll
```

Hold Down then Up in Ages, or Right then Left in Seasons. This covers
scrolling, not every room interaction. Ambiguous floor positions,
special map scripts, and mixed-tileset transitions are still excluded.

The common dungeon key-drop and chest-reveal scripts are compiled from the
original ROMs into the shared scene interpreter. They use the room object
catalog for where they run, not room-specific classes. To verify their
timing, cues, and the room's changed chest tiles against both ROMs:

```sh
python3 tools/verify_dungeon_scripts.py external/oracles-disasm/ages.gbc external/oracles-disasm/seasons.gbc
python3 tools/capture_tileset_atlas.py ages external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle 041e 0430
python3 tools/capture_tileset_atlas.py seasons external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle 041b 0414
dotnet run --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --dungeon-scripts
```

The shared warp catalog resolves explicit tile and vertical-edge requests
before a transition chooses how to move Link. The generic room runner
can use an ordinary, instant tile warp into the native bottom walk-in.
When both rooms' atlases and metatile data are available, the same code
handles the Ages $008d and winter Seasons $00d4 entries:

```sh
python3 tools/capture_tileset_atlas.py ages external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle 008d 0424
python3 tools/capture_tileset_atlas.py seasons external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle --season 3 00d4 0404
python3 tools/verify_warp_surfaces.py external/oracles-disasm/ages.gbc external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle
python3 tools/verify_instant_doorways.py external/oracles-disasm/ages.gbc external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle
godot --path src/Oracle.Godot -- --game=seasons --season=winter --logical-room=00d4 --play-room --spawn-tile=64
godot --path src/Oracle.Godot -- --game=ages --logical-room=008d --play-room --spawn-tile=36
dotnet run --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --logical-doorway
```

Hold Up to enter and Down to leave through the same door. Your arrival
on the outdoor doorway will not send you back inside until you first
step off its tile. The regression also uses the existing Seasons
`seasons-first-sword.orde` capture. Other edge directions, implicit
stairs, faded warps, and special entrances such as chimneys remain
separate.

The Maku Road and Hero's Cave
previews now use the imported destinations. To rerun both ROMs' warp
lookups and arrival checks:

```sh
python3 tools/verify_warp_catalog.py external/oracles-disasm/ages.gbc external/oracles-disasm/seasons.gbc
dotnet run --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --warp-catalog
```

The two games share a chest importer for placement, contents, and
treasure presentation. The catalog matches 4,096 lookups against the
original ROMs; scripts still decide when a hidden chest appears and what
happens after opening it. To reproduce the native lookup check:

```sh
python3 tools/verify_chest_catalog.py external/oracles-disasm/ages.gbc external/oracles-disasm/seasons.gbc
dotnet run --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --chest-catalog
```

Walk north with the arrow keys and press Z to open the chest. The preview
matches the original rise, sword award, spin sequence, and return to
winter Holodrum. The sword equips to B when both slots are empty: press
X (controller B) to swing after returning. Walk down off the doorway,
then north to re-enter the native Hero's Cave entrance room. The
entrance loads four fixed Keese from the shared object catalog and runs
the same flight system used by Ages. The development replay checks 400 seeded enemy updates from the
original game and uses its two sprite poses. The dungeon title, enemy
combat in this room and the connected puzzle route are not part of this
preview. The sword and room flag stay in the preview session; they are
not written to a save file.

### Ordinary heart-refill shops

The same shop visit reads shelf and keeper positions from imported room actors
and the heart refill's price and award from the native stock table. Picking up
and returning the shelf item, talking to the keeper with it, buying, declining,
and insufficient funds are covered in both Ages `025e` and Seasons `01a6`.
Seasons uses the original sword requirement. Paying ten rupees awards up to
three hearts through the existing wallet and vitality systems. Godot uses
pixel captures of the original keeper, stock, price prompt, and result messages.
These are representative ordinary shop visits, not the other stock, shop
intros, theft prevention, or a frame-for-frame replay of the shop scripts.

```sh
python3 tools/capture_tileset_atlas.py ages external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle 025e
python3 tools/capture_tileset_atlas.py seasons external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle 01a6
python3 tools/verify_shop_purchase.py ages external/oracles-disasm/ages.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/verify_shop_purchase.py seasons external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle
dotnet run --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --shop-purchase
godot --path src/Oracle.Godot -- --game=ages --logical-room=025e --play-room --fixture-shop
godot --path src/Oracle.Godot -- --game=seasons --logical-room=01a6 --play-room --fixture-shop
```

The preview starts by the heart shelf with 15 rupees and one heart of health.
Pick the heart up with Z or X. Approach the Ages keeper from below or the
Seasons keeper from the right, and press Z to talk. Use the arrow keys to
select an answer and Z to confirm.

### Ordinary ground Octoroks

The same fixed-enemy loader admits the red ground Octoroks placed by Ages and
Seasons. They use shared RNG and native top-down ground probes. Their stones
occupy the same room part slots as arrows and other transient objects and
reuse the ordinary rebound arc. A 205-update check in Ages `0064` and spring
Seasons `00d4` compares actor movement, facing, animation timing, the stone's
flight and tile rebound, plus separate ordinary contact checks. This covers
fixed red subtype 0 overworld cohorts, not other variants, random spawn
groups, or sword and shield deflection. Regenerate the actor motion packs with the
importer for the new top-down probe data.

```sh
python3 tools/capture_tileset_atlas.py ages external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle 0064
python3 tools/capture_tileset_atlas.py seasons external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle 00d4
python3 tools/verify_ground_octoroks.py ages external/oracles-disasm/ages.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/verify_ground_octoroks.py seasons external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle
dotnet run --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --ground-octoroks
godot --path src/Oracle.Godot -- --game=ages --logical-room=0064 --play-room --room-actors --spawn-tile=68 --fixture-actor-seed=5070
godot --path src/Oracle.Godot -- --game=seasons --logical-room=00d4 --play-room --room-actors --spawn-tile=68 --fixture-actor-seed=5070
```

### Ordinary wooden shield

Hold the equipped wooden shield button on the ground to project a small
guard in Link's facing direction. The same guard in Ages and Seasons can
deflect an ordinary Octorok stone before it touches Link. The stone reverses
into the shared bounce arc without harming or moving Link. Facing away or
releasing the shield lets the same stone hit; swimming prevents raising the
shield. This slice covers that projectile interaction and the raised stance,
not other shield tiers or all enemy attacks.

```sh
python3 tools/verify_wooden_shield.py ages external/oracles-disasm/ages.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/verify_wooden_shield.py seasons external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle
dotnet run --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --wooden-shield
godot --path src/Oracle.Godot -- --game=ages --logical-room=0064 --play-room --room-actors --fixture-wooden-shield --spawn-tile=56 --fixture-actor-seed=5070
godot --path src/Oracle.Godot -- --game=seasons --logical-room=00d4 --play-room --room-actors --fixture-wooden-shield --spawn-tile=12 --fixture-actor-seed=7007
```

The preview equips the shield on B. In Ages walk down, then a few steps
right and face left. In Seasons walk eight pixels right. Hold X as the
original room actors fire. Both starts use ordinary walkable tiles.

### Ember Seed tree resupply

Cut an ordinary Ember tree with a sword and carry a Seed Satchel to knock
the three fruits down. They hop toward Link and add six seeds each, up to
the satchel's native capacity. Both games use the same fruit, reward, and
regrowth code, with their own imported tree placements and season data.
A depleted tree regrows when Link returns after visiting eight distinct
eligible rooms. In Seasons the verified Ember tree blooms in winter.
The check covers repeat harvest in Ages `0078` and winter Seasons `00f8`,
not the first-time tutorial text or the other seed types.

```sh
python3 tools/capture_tileset_atlas.py ages external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle 0078
python3 tools/capture_tileset_atlas.py seasons external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle --season 3 00f8
python3 tools/verify_ember_tree.py ages external/oracles-disasm/ages.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/verify_ember_tree.py seasons external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle
dotnet run --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --ember-tree
godot --path src/Oracle.Godot -- --game=ages --logical-room=0078 --play-room --room-actors --fixture-sword --fixture-seed-tree=5058
godot --path src/Oracle.Godot -- --game=seasons --season=winter --logical-room=00f8 --play-room --room-actors --fixture-sword --fixture-seed-tree=5038
```

With the fixture, walk north to the tree, then press X to swing. Link starts
with three Ember Seeds and
both the sword and satchel. The three seeds in the tree are not fixture
objects: their positions come from the original rooms.

### Ordinary sign reading

The original sign tables are imported for both games. One rule handles
walking up to a sign and pressing A: read its room text from below, or show
the original message when approached from the wrong side. Unmapped signs
use the native fallback. The existing textbox system handles the original
pages, dismissal, and reading the same sign again. Ship only source; cook
the 33 Ages and 30 Seasons sign texts, plus their fallbacks, locally.

```sh
python3 tools/capture_tileset_atlas.py ages external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle 002a
python3 tools/capture_tileset_atlas.py seasons external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle 004d
python3 tools/verify_room_signs.py ages external/oracles-disasm/ages.gbc --art-directory src/Oracle.Godot/assets/oracle --all-text
python3 tools/verify_room_signs.py seasons external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle --all-text
dotnet run --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --room-signs
godot --path src/Oracle.Godot -- --game=ages --logical-room=002a --play-room --spawn-tile=45
godot --path src/Oracle.Godot -- --game=seasons --logical-room=004d --play-room --spawn-tile=62
```

Walk north until Link reaches the sign, then press Z. Z or X advances
the textbox. Both example rooms start on ordinary ground.

### Mystery Seeds and owl hints

The ordinary satchel launch and flight are shared with Ember Seeds. A
Mystery Seed contacting a real imported owl part wakes it, spends one
seed, and displays the part's native hint after its original pause. The
verified routes walk up from clear floor in Ages `0437` and Seasons
`043e` and compare the entire 61-update interaction. This slice includes the
two captured hints and owl art, not other Mystery Seed effects or the
entire sparkle animation.

```sh
python3 tools/capture_tileset_atlas.py ages external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle 0437
python3 tools/capture_tileset_atlas.py seasons external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle 043e
python3 tools/verify_owl_mystery_seed.py ages external/oracles-disasm/ages.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/verify_owl_mystery_seed.py seasons external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle
dotnet run --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --owl-hints
godot --path src/Oracle.Godot -- --game=ages --logical-room=0437 --play-room --spawn-tile=42 --fixture-mystery
godot --path src/Oracle.Godot -- --game=seasons --logical-room=043e --play-room --spawn-tile=77 --fixture-mystery
```

Walk north one tile, then press X to throw. The fixture supplies the
satchel and seeds; the statues and hints come from the original games.

### Dungeon Map and Compass visibility

The dungeon map uses the original 8×8 floor layouts and room property
bytes from both games. Visiting a room reveals its shape and exits, a Map
reveals unvisited rooms and floors, and a Compass marks unclaimed chests
and the boss. The paired checks compare 2,048 native map cells per game
across inventory and visitation states. They also check floor browsing.
The Godot preview uses the original graphics for the Wing Dungeon in
Ages and Poison Moth's Lair in Seasons; it does not yet reproduce the
original scrolling animation or provide artwork for every dungeon.

```sh
python3 tools/capture_tileset_atlas.py ages external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle 0434
python3 tools/capture_tileset_atlas.py seasons external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle 043f
python3 tools/verify_dungeon_map.py ages external/oracles-disasm/ages.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/verify_dungeon_map.py seasons external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle
dotnet run --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --dungeon-map
godot --path src/Oracle.Godot -- --game=ages --logical-room=0434 --play-room --spawn-tile=34 --fixture-dungeon-map
godot --path src/Oracle.Godot -- --game=seasons --logical-room=043f --play-room --spawn-tile=34 --fixture-dungeon-map
```

M opens and closes the preview map, and Up/Down browses the floors. The
fixture gives Link the Map and Compass for this dungeon. Without that
fixture, the preview reads the inventory's actual Map and Compass state.

### Ordinary overworld map

Both games share the map controls and room-visit flags. Present-day Ages
browses a 14×14 grid; Seasons browses a 16×16 grid. The cursor wraps, and
browsing does not mark a room visited. The map uses the original artwork
and reveals cells as rooms are entered. Seasons also uses the original
Subrosian room flag for the sword-upgrade icon. Past Ages and the
Subrosia map, story markers, and location popups are not yet displayed.

```sh
python3 tools/capture_tileset_atlas.py ages external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle 0055
python3 tools/capture_tileset_atlas.py seasons external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle 001f
python3 tools/verify_overworld_map.py ages external/oracles-disasm/ages.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/verify_overworld_map.py seasons external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle
dotnet run --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --overworld-map
godot --path src/Oracle.Godot -- --game=ages --logical-room=0055 --play-room --spawn-tile=45 --fixture-overworld-map
godot --path src/Oracle.Godot -- --game=seasons --logical-room=001f --play-room --spawn-tile=47 --fixture-overworld-map
```

Walk right on ordinary ground, then press M to open the map. Browse
with the arrows; press M again to return. The fixture preloads nearby
room visits for the capture. Omit it to start with just the current room
revealed and record further visits through normal travel.

### Ordinary Satchel Gale Seed travel

One shared routine drops the seed, checks the tornado's contact with
Link, and lifts him into the destination map. The original seed tree
tables supply the menu order and landing tiles. Only visited trees
are offered, and the Ages scent tree must also be planted. The paired
checks follow the original 140-update cast, menu selection, and
63-update dry landing. The map uses native markers and choice text.

```sh
python3 tools/verify_gale_travel.py ages external/oracles-disasm/ages.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/verify_gale_travel.py seasons external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle
dotnet run --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --gale-travel
godot --path src/Oracle.Godot -- --game=ages --logical-room=0055 --play-room --spawn-tile=45 --fixture-gale=13,78,c1
godot --path src/Oracle.Godot -- --game=seasons --logical-room=001f --play-room --spawn-tile=47 --fixture-gale=10,67,f8
```

Generate the ordinary overworld map artwork as above. The play fixtures
equip the Satchel, grant two Gale Seeds, and seed the named prior visits.
Walk Right on the ground, drop one seed with X, select the last marked
tree, and press Z twice to warp to it. This covers present-day Ages
and ordinary Seasons overworld travel from dry ground, not the ranged
seed variants or hazardous arrivals. Link's spin, collapse graphics,
and the time-spaced map fade are not yet matched frame-for-frame.

### Ordinary top-down ice movement

The shared walking engine reads the native ice terrain flag and applies
fixed-point momentum. Link coasts when the D-pad is released, turns
gradually, brakes before reversing, and still uses the regular wall
probes. The native and managed tests compare 568 updates across legal
approaches, release, reversal, diagonal turns, walls, and dry exits.
This does not yet cover cracked ice breaking, side-view ice, the
Snowshoe Ring, or every item interaction while sliding.

```sh
python3 tools/verify_ice_movement.py ages external/oracles-disasm/ages.gbc
python3 tools/verify_ice_movement.py seasons external/oracles-disasm/seasons.gbc
python3 tools/capture_tileset_atlas.py ages external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle 0590
python3 tools/capture_tileset_atlas.py seasons external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle 0578
dotnet run --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --ice-movement
godot --path src/Oracle.Godot -- --game=ages --logical-room=0590 --play-room --spawn-tile=52
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0578 --play-room --spawn-tile=23
```

With the normal ROM import complete, start on the dry tile, walk right
for about a third of a second, then release the D-pad. No equipment,
terrain change, or staged slide is required.

### Ordinary top-down conveyor belts

A conveyor reads the room's native terrain type and applies its
half-speed push before the normal walking update. It can carry Link
with no D-pad input, and pushing against it combines both movements.
The paired checks match 138 original updates, including a change of
belt direction in Seasons. Water currents and the Quicksand Ring
are not covered by this test.

```sh
python3 tools/verify_conveyor_motion.py ages external/oracles-disasm/ages.gbc
python3 tools/verify_conveyor_motion.py seasons external/oracles-disasm/seasons.gbc
python3 tools/capture_tileset_atlas.py ages external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle 0456
python3 tools/capture_tileset_atlas.py seasons external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle 0450
dotnet run --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --conveyors
godot --path src/Oracle.Godot -- --game=ages --logical-room=0456 --play-room --spawn-tile=75
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0450 --play-room --spawn-tile=46
```

Walk down to the belt in Ages or up to the belt in Seasons, then
release the D-pad. No equipment or staged movement is needed.

### Blue blade traps

The fixed-enemy importer supplies the placements. A shared trap actor
checks alignment and room collisions, charges toward the center of the
room, and retracts before a 16-update cooldown. The native and headless
tests cover a normal walk-in and retreat in each game, plus a blocked
trigger lane, body contact, and the edge of the contact box. These non-counting hazards can run even if a room
has unsupported enemies; they don't make it count as cleared. Other
blade trap subtypes and the other enemies in these test rooms are not
covered here.

Regenerate the standard ROM packs for the updated actor velocity table,
then capture the room atlases and the trap sprite from both originals:

```sh
python3 tools/verify_blade_traps.py ages external/oracles-disasm/ages.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/verify_blade_traps.py seasons external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/capture_tileset_atlas.py ages external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle 0470
python3 tools/capture_tileset_atlas.py seasons external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle 040e
dotnet run --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --blade-traps
godot --path src/Oracle.Godot -- --game=ages --logical-room=0470 --play-room --room-actors --spawn-tile=33
godot --path src/Oracle.Godot -- --game=seasons --logical-room=040e --play-room --room-actors --spawn-tile=44
```

From either dry start, nudge left briefly to trigger the pair of traps,
then step right to retreat. No equipment is needed.

### Ordinary floor spikes

Imported spike tiles apply damage before movement. Link recoils against
his previous movement angle, and can cross spikes without another hit
during the brief protection period. Both ROM checks also cover the
stationary case: Link takes damage without being pushed. These checks
cover the ordinary grounded behavior without rings or mounts.

```sh
python3 tools/verify_floor_spikes.py ages external/oracles-disasm/ages.gbc
python3 tools/verify_floor_spikes.py seasons external/oracles-disasm/seasons.gbc
python3 tools/capture_tileset_atlas.py ages external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle 049a
python3 tools/capture_tileset_atlas.py seasons external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle 0429
dotnet run --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --floor-spikes
godot --path src/Oracle.Godot -- --game=ages --logical-room=049a --play-room --spawn-tile=48
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0429 --play-room --spawn-tile=44
```

Walk right from the dry tile. The first hit reduces the preview's
health from 12 to 10 and recoils toward the dry tile. No equipment,
enemy contact, or change to the original room terrain is needed.

### Ordinary cracked dungeon floors

The shared ground sampler counts updates on the imported cracked tile.
Leaving early clears the count. At 32 updates, the current room visit
replaces that tile's art, collision, and surface with a pit, then hands
Link to the ordinary fall and local recovery code. A collapse doesn't
change the original room layout. The ROM checks also cover leaving
and returning before the collapse. Roc's Ring is outside this test.

```sh
python3 tools/verify_cracked_floor.py ages external/oracles-disasm/ages.gbc
python3 tools/verify_cracked_floor.py seasons external/oracles-disasm/seasons.gbc
python3 tools/capture_tileset_atlas.py ages external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle 0478
python3 tools/capture_tileset_atlas.py seasons external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle 0420
dotnet run --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --cracked-floor
godot --path src/Oracle.Godot -- --game=ages --logical-room=0478 --play-room --spawn-tile=4c
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0420 --play-room --spawn-tile=19
```

From either dry start, walk right for about a quarter of a second,
then release the D-pad and wait on the crack. No equipment is needed.

### Fixed spiked beetles

Ages and Seasons load the same beetle actor from fixed enemy placements.
It wanders, accelerates when aligned with Link, and flips when it charges
the wooden shield. The shield pushes Link back without damage. The
paired original traces also check the bounce and return to upright,
and separate contact probes distinguish a sword glancing off the shell
from defeating the overturned beetle. This does not cover random beetle
groups, shovel flips, or other shield levels.

Regenerate the standard ROM packs for the expanded actor velocity table,
then capture both rooms and the native sprites:

```sh
python3 tools/verify_spiked_beetles.py ages external/oracles-disasm/ages.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/verify_spiked_beetles.py seasons external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/capture_tileset_atlas.py ages external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle 0444
python3 tools/capture_tileset_atlas.py seasons external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle 0443
dotnet run --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --spiked-beetles
godot --path src/Oracle.Godot -- --game=ages --logical-room=0444 --play-room --room-actors --spawn-tile=55 --fixture-wooden-shield --fixture-actor-seed=5070
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0443 --play-room --room-actors --spawn-tile=87 --fixture-wooden-shield --fixture-actor-seed=5070
```

Nudge up in Ages or left in Seasons, then hold X to raise the
test-equipped wooden shield. The tests seed the room RNG for comparison.

### Fixed Pols Voice and bomb contact

The same fixed Pols Voice actor loads in Moonlit Grotto and the
Seasons dungeon. It uses the original short and long hops. The
ordinary bomb now reads its expanding hitbox from the native animation
table and checks both Link and Pols Voice, including elevation and edge
contact. The paired checks drop a real inventory bomb and reproduce
Link's recoil, the enemy hit, and the handoff to the ordinary defeat
animation. This does not add instrument attacks or bomb reactions for
other enemies.

Regenerate the standard ROM packs for the updated bomb tables, then
capture the native poses and room atlases:

```sh
python3 tools/verify_pols_voice.py ages external/oracles-disasm/ages.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/verify_pols_voice.py seasons external/oracles-disasm/seasons.gbc --art-directory src/Oracle.Godot/assets/oracle
python3 tools/capture_tileset_atlas.py ages external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle 0457
python3 tools/capture_tileset_atlas.py seasons external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle 0459
dotnet run --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --pols-voice --oracle-bomb
godot --path src/Oracle.Godot -- --game=ages --logical-room=0457 --play-room --room-actors --spawn-tile=58 --spawn-facing=1 --fixture-bomb --fixture-actor-seed=5070
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0459 --play-room --room-actors --spawn-tile=56 --spawn-facing=1 --fixture-bomb --fixture-actor-seed=5070
```

The spawn flags place Link on the original dry tile facing right.
Press X to pull out a test-equipped bomb, then press X again to drop
it. The deterministic check presses it again 23 updates after the
first press. Standing next to the explosion can hurt Link.

### Clear both Pols Voice rooms

The full encounter replays plant and drop two bombs in each game.
The ordinary enemy count falls only after each defeat puff, not when
the explosion hits. In Ages, the imported north shutter closes at
the start, then opens after the second count change. The original shows
the open tile six updates before it becomes passable. The replay walks
up to the fence for a view of that shutter, not through the exit.

```sh
python3 tools/verify_pols_voice.py ages external/oracles-disasm/ages.gbc --room-clear --replay-input /tmp/ages-room-clear.input
python3 tools/verify_pols_voice.py seasons external/oracles-disasm/seasons.gbc --room-clear --replay-input /tmp/seasons-room-clear.input
dotnet run --project tests/Oracle.Checks -- src/Oracle.Godot/assets/oracle --pols-room-clear
godot --path src/Oracle.Godot -- --game=ages --logical-room=0457 --play-room --room-actors --spawn-tile=58 --spawn-facing=1 --fixture-bomb --fixture-actor-seed=5070 --room-input-replay=/tmp/ages-room-clear.input
godot --path src/Oracle.Godot -- --game=seasons --logical-room=0459 --play-room --room-actors --spawn-tile=56 --spawn-facing=1 --fixture-bomb --fixture-actor-seed=5070 --room-input-replay=/tmp/seasons-room-clear.input
```

The optional room input trace feeds one byte per update into ordinary
walking and item handling: the D-pad occupies the high four bits, and
A/B use bits 0/1. It does not change enemy states, open doors, or move
Link directly. Live controls resume when the trace ends. The two
fixtures start on dry floor with test-equipped bombs and a seeded RNG.
