# Architecture and evidence

## Dependency boundary

- **Oracle.Core** has no Godot dependency. It owns game identity, layout
  addresses and the versioned content contract. It receives data, never reads
  the disassembly or invokes host services.
- **Oracle.Import** is a host tool. Each producer decodes one source domain.
  The room producer follows the pointer table by ordinal and honors multiple
  labels at one payload address. An unknown directive fails with a source
  position rather than inventing a layout or silently skipping one.
- **Oracle.Godot** is an adapter. It opens generated content and presents
  data; it does not import it. The diagnostic grid neither implements the
  original tile renderer nor interprets collision.
- **Tests** prove domain contracts and selected host behavior independently.
  Tests do not subclass the application. The ROM verifier does not call the
  importer or production content codec.

The layout format consists of ASCII `ORLY`, one version byte (1), one game
byte (Ages 1, Seasons 2), then room bytes in group/index order. Each group
contains 256 entries. Ages has four small and two large groups; Seasons
has five small and two large groups. Small layouts store a compact 10×8
array of metatile IDs; large layouts store 16×11 bytes with the last column
not playable. Expanding compact source arrays to the machine's live
16-byte-stride small-room state is a future simulation responsibility.
Neither runtime nor test invents a fallback for a missing group or pack.

## Where source lives

- `src/Oracle.Core` groups shared code by mechanic: world and transitions,
  movement, combat, puzzles, items, scripting, dialogue and presentation.
- `Routes` holds the preview route assemblers. They compose the shared
  systems; a new room should not introduce a second copy of a mechanic.
- `Reference` holds readers for ROM evidence where a capture is separate
  from the rules it proves. Replays consume the evidence; gameplay does not.
- Godot keeps the layout scene entry point at the project root and groups
  reusable rendering, development previews and replay drivers separately.
  The importer separates its source readers from compilation, and the
  console checks follow the system under test.

## Shared mechanics and room rules

The ROM is the behavioral reference, not the software architecture. Capture
fixtures name the room or scenario they prove. Runtime mechanics take data and
inputs, and do not branch on fixture names or depend on captured timelines.
If the ROM shares a system, share it here too. Give differences an explicit
data or policy boundary and keep original room traces as regression tests.
Unique room interactions should compose those systems rather than copy them.

The first `SceneScript` program runs the rescue’s departure dialogue. The
importer verifies the original branch and bounds, then records typed wait,
position, text, and end instructions. The interpreter owns sequencing and
one program counter per instance; existing textboxes, movement and warps
still own their own behavior. Each blocking instruction yields on the
gameplay update loop, so an input gate or a branch cannot collapse two
native beats into one. This is a small supported instruction set, not yet
a general interpreter for every ROM opcode.

The Seasons scripted chest uses the same interpreter and ordinary chest
contact. Its script starts the post-text treasure presentation, waits
for the original delayed room flag, then hands off to a direct room
transition. Sprite artwork is imported separately from the program.
The return uses source-backed landing coordinates and the original
white fade schedule; it does not persist inventory to disk.

The present Tree’s ordinary advice runs in the same interpreter but is
started by the shared NPC interaction instead of a cutscene. The imported
script publishes the map hint and opens the text in the same update. The
textbox can still wait for a page turn, and the original talk action can
start the same program again after it closes. The map hint is an explicit
effect delivered to the host, not a generic write to emulated memory.

Battle dialogue also runs as instructions. The battle engine supplies the
enemy count from before the defeat particles update, as in the original.
The script branches on that sample, yields before the selected target, and
handles both the last-enemy warning and an immediate two-enemy clear. The
closing program uses typed host effects to lock control, start a room tile
sequence, and publish story flags; its movement step calls the existing
axis walker instead of changing positions in the interpreter. Explicit
yields keep the native gate and dialogue timing. A room-encounter visit
owns dialogue priority, completion signals, and transition locking;
the room route supplies ordered update slots and callbacks for effects.

The opening program publishes cues and waits for actor landing, Link's
approach and both actors' readiness. The cutscene actors still own hops,
poses and facing; the interpreter does not synthesize movement or read
captured inputs. The immediate condition used for Link's approach
publishes the cue on that same update, whereas a landing wait yields.
Both the normal and the intentionally delayed approaches are checked
against the original.

A floor block is a shared actor. The room supplies its source tile, allowed
direction, and replacement tiles. `PushBlock` owns the pressure gate,
8.8 slide, and response to contact with the moving actor. It publishes metatile
and collision edits through `RoomTileState`, the same room-local state used
by the bracelet fixture. The reserved actor collection runs in both
the generic logical room and the story walker, without moving Link twice.
Physical layout and native metatile tables supply each ordinary block's
allowed directions and replacements. A native block trigger discovered
in the room objects keeps its tile out of the free-push path unless its
room loads the matching controller. The ordinary one-trigger room with
no other enemies uses the same block-trigger state in the generic engine
and story walkthrough. It opens the combat shutter only after the
block's native delay. An ordinary block trigger may instead follow the
enemy gates in native object order: it waits until both the real enemies
and their counted defeat effects are gone before letting Link push.
Unknown counts never release the block. Ordinary one-trigger stair
puzzles can use the same
pseudo-enemy count as input to the shared script interpreter.

`StairPuzzleWalk` receives the room's layout, block and trigger records rather
than naming a particular room. `SideViewStairLink` resolves the descent and
reciprocal exit from the warp tables. `SideRoomRewardRoute` composes that
passage with side-view movement and reward persistence. Godot's named
fixture selects the scenario and draws native artwork. The native traces
verify the right-moving block and stairs in `$0409`. The general room
walker also matches the north-moving block in `$0408` and the
all-direction block on the eastward route from `$040a`. These are dry,
standard-weight floor blocks, not proof of every special block, hazard,
or weight variant.

The room script pack indexes programs by original interaction, subtype,
and the native dungeon index when the interaction's dispatch table needs
it. A subtype in one dungeon does not imply the same script elsewhere.
The common interpreter runs the native staircase script: wait on admission,
await zero enemies, set the persistent room bit, spawn the puff, then write
the metatile. Both the story stair adapter and generic room use those
opcodes. The generic walker can reveal and restore the tile, descend
into the side-view chamber, and climb back out using the reciprocal
native warp. On the way back the floor block reloads, the stair stays
revealed and the entered-warp latch prevents immediate re-entry.
The side-view reward is admitted from the native script and object placement.
The original treasure descriptor and room text resource determine the amount,
pickup behavior, and dialogue. Both hosts use the ground pickup and textbox
controllers; the generic visit also preserves the shared wallet and room
flag when it returns to the top-down world.

Bulk base room capture includes side-view layouts. Side-view atlas keys
include the original dungeon/collision byte, because the loader can emit
different pattern banks for the same nominal visual tileset. Properties
are still shared by native layout and collision profile; the importer
refuses conflicting payloads for a shared key.

Ordinary fixed-position Stalfos use the same group controller as the
story route and the generic walk. Native room object order supplies
their slots; a defeated slot does not renumber later actors. They use
the current room collision buffer, the common body/sword hit checks,
and the existing defeat and drop timing. The story route and generic room runner
dispatch those contacts through the same room actor collection. Sword clashes
queue recoil there for the next weapon update; the hosts still control when
to run the contact pass relative to room interactions. Encounters that mix unmodeled
producers do not report a cleared room.

The logical room walker and story route use the same dungeon door admission.
A room supplies lock, entry, enemy-count and trigger placements. The shared
visit prepares the receiving collision and controllers before a same-floor
scroll. Controllers are retained on arrival, and directional unlocks persist
in the session's dungeon inventory. The native
west doorway proves the pressure latch, key spend, delayed passability and
receiving shutter; a return trip tests restoration without a second key.
Ordinary Ages enemy-count shutters also use the shared room engine. The
importer reads the four directional controller templates. The room's
native interaction records provide each door's position and direction.
Both story and generic room modes use the same controller. It waits until
Link clears the entrance, then counts enemies through the end of their
defeat puffs. Unknown producers never count as a cleared room. Other
shutter subtypes and ambiguous floor aliases are separate.

The story route and generic walker store room progress in the same
session model keyed by the logical group and room, never the physical
layout alias. Native script bits restore revealed tiles. The chest's
one-shot state is recorded separately because bit `$20` can also mean
that a ground treasure was collected. Both walkers now construct a
fresh side-view visit from the same imported geometry and reward;
the stored flag prevents a second reward, while the room's movable
block resets on return. This is session progress, not a save format.

## Evidence and future implementation

The independent comparison in `tests/verify_layouts_from_rom.py` follows
`loadRoomLayout` in `code/bank0.s` and decodes each compression mode from
the compiled ROM. It uses checksum-verified local ROM files and the
corresponding WLA symbols. The initial layout audit recorded upstream revision
`dfaba5238b102fa2b70f737a977a32219ba80c6b`. The current setup uses the
`external/oracles-disasm` submodule revision and checksums from
`tools/build_reference_roms.sh`. Both layout comparisons pass with stock
WLA-DX 10.6 and `BUILD_VANILLA=true`. The Seasons verifier expects the
stock-linker empty-fill build rather than the physical cartridge hash. They
are not emulator execution or a proof of gameplay parity.

```sh
python3 tests/verify_layouts_from_rom.py ages external/oracles-disasm/ages.gbc src/Oracle.Godot/assets/oracle/ages.orly
python3 tests/verify_layouts_from_rom.py seasons external/oracles-disasm/seasons.gbc src/Oracle.Godot/assets/oracle/seasons.orly
```

Use executed ROM traces for behavior; use compiled ROM and disassembly
for static content and source interpretation. Preserve order and integer
widths, not the previous application's APIs. Carry forward tests as
externally observed requirements, not snapshots of old internal objects.

Next, select a logical room and its tileset for each game, render those
rooms from source graphics, and prove transition/admission at a concrete
boundary. Only then add the fixed-step simulation. Host input is an immutable
per-tick value, simulation owns frame phases and native slots, and Godot
consumes presentation snapshots. Trace the first ordered native scenario
before choosing an actor API. Introduce script, contact and state owners
from their native lifetimes rather than a catch-all entity service.
Use explicit title/save actions and separate versioned save outputs; do not
write existing application save locations during development.

## Representative room admission

The version 9 `ORAD` pack covers representative logical entrances: Ages
`$0038` (Maku Tree rescue/layout-swap) and Seasons `$0014` (first Temple
Remains screen, four seasons, with/without lava), plus the Ages Lynna City
neighbor, the first Maku Path interior, and Seasons spring destinations. The adapter still accepts
physical layouts directly. The new logical path selects the physical layout
and exposes the eight resolved tileset fields; it does not draw that tileset
or apply persistent mutations to the selected room.

The compiled import checks each ROM against its pinned checksum before reading
`roomTilesetsGroupTable` and `tilesetData`. The Seasons lava path additionally
reads `templeRemainsSeasons` and the offset table in `loadTilesetAndRoomLayout`.
The Ages rescue and layout-swap choices follow `getAdjustedRoomGroup` and
`checkTilesetOverride@checkMakuTreeSaved` in `code/ages/loadTilesetData.s`.
The tests compare exact tileset bytes and layout addresses traced from the
reference ROM. Explicit input flag combinations are test states, not proof
that a combination is reachable in ordinary play.

## Static room backgrounds

The optional capture tool runs the pinned ROM's normal room-load routines in
PyBoy from a controlled state. The original room loader produces tiles, attributes,
graphics, and palettes, including room-specific changes and the initialized
animation frame. The tool writes only generated data; the ROM remains unmodified
and no retail save is read or written.

Version 1 `ORBG` files contain magic, version, game, physical layout group
and index, variant, mapping, graphics, and palette IDs. The payload is a
20×16 compact tile map, the matching attributes, two 4,096-byte CGB VRAM banks
covering `$8800–$97ff`, and 64 bytes of BG palette data. The C# reader refuses
a mismatched entry or wrong size. The C# renderer handles signed tile indices,
bank selection, flips, 2bpp and RGB555. Godot only displays the resulting
nearest-neighbor texture.

The test captures copy the native maps and palettes into the emulated display
and compare its RGB bytes with the engine-neutral renderer for all 12 supported
states. This is pixel equivalence for a static 160×128 background without
scrolling, sprites, the HUD, fades, or later animation ticks. It is not a
claim that whole frames match during play.

## Ordinary ground walking

`GroundWalking.Step` handles one normal, unboosted native update in a
top-down room with four-bit quadrant collision values. It samples eight
points with the native row stride, applies Ages' wall-mask normalization,
then resolves tile-edge slides, per-axis blocking and signed 8.8 movement.
The caller supplies the angle and collision bytes. It does not own input
decoding, terrain-dependent speed, special collisions, animation, actors
or screen transfers. Unsupported sampled collision bytes are refused.

The `ORWK` v6 pack contains magic/version/game, the 32 direction masks,
32 slide hints, input and probe tables, and 32 little-endian pairs of Y and X offsets per supported speed. The importer
reads from the pinned compiled tables and shares ROM validation with the
entrance importer. The PyBoy oracle calls the native speed, wall and position
routines, independently verifying the table interpretation and the fixed
point results. Synthetic collision layouts exercise those routines without
copying any retail game maps into tests.

The Godot probe is a headless integration check of the same wall sequence.
It calls the core exactly once per fixed 60 Hz update. It is not a playable
control loop and does not change saves.


## Ordinary Link sprite and wall-pushing

The version 3 `ORLW` pack holds palette zero and eight sequences: four
facings each for ordinary walking and wall-pushing. Each sequence stores
two native OAM entries and four VRAM tiles per animation step, with its step
duration and loop start. Three additional records contain the visible fall poses. The renderer decodes 8×16 CGB objects,
honors tile flips and leaves color zero transparent. The sprite crop excludes
the original 16-pixel HUD.

`LinkWalkPose` uses one clock for both sets. Movement samples the wall mask
before moving; the sprite choice uses that mask together with Link's new
facing and held input. The original sprite loader requires both probes for
that side, not simply a blocked axis. A diagonal can therefore keep the
push pose while sliding. A screen transition pauses the ordinary animation
clock and skips pushing. Nothing here moves interactable blocks or draws
multiple actors in native OAM order.


## Ordinary pits

The native room capture resolves the active tile type table against the
loaded layout and writes it separately as version 1 `ORTR`. Its identity
header is the same as the background and collision captures. Collision
probes still use the wall map; Link samples terrain five pixels below his
origin. Movement uses the native pit-speed table only during the pull.

The shared `OrdinaryPit` samples the supplied room terrain, applies the
pull, and controls when steering stops and resumes. It centers the fall,
returns Link to the supplied local respawn point, and applies damage through
`LinkVitality`. `GroundWalking` handles both directional probes and the pit
speed table. Rooms own their entrances, cameras, objects, and transitions;
the pit code does not know which scene or game is running.

Independent ROM traces cover 166 ticks in Seasons Temple Remains `$0015`
and 153 in Ages Maku Road `$0409`, including damage, control lock, and backing
out on a second approach. Maku Road uses the same pit behavior during ordinary
play in its pushblock fixture. `--maku-pit` is a convenient test spawn in the
same room, not an actual entrance. Warp pits and palette flashing are separate.


## Ordinary stairs

The spring Temple Remains west-room staircase is terrain type `$06`, not a
warp tile. The same Y+5 terrain sample selects the native half-speed movement
table while preserving normal directional probes. A 191-tick native trace
covers approach, descent, idle on flat ground, and ascent; its 62 stair ticks
use the slower table. Warp stairs and ladders are separate behaviors.


## Present and past Maku Road doorway

Lynna Village's rescued-story map is logical `$0148` with physical layout
`$0348`. Its door opens room `$040d`, rather than the present city door's
`$0404`. Both sides of the past door are verified against original compiled
warp records. Both eras use the same partial-door aperture, entered-tile
latch, walk-in/out clock, movement, camera, and title playback. The past
title is native text `$020d`; its independent capture matches the present
title's artwork and timing. The 74-tick route proof starts below the
village door, not at a new story or map entrance. It walks into the
original room and returns to `($18,$28)` facing down.


The same dungeon scroll engine resolves both era layouts through
`DungeonFloor`, imported directly as the original 8×8 rooms rather than
assuming consecutive room IDs. Past rooms `$040d` and `$040c` share the
same 44-tick vertical scroll and preserve camera/VRAM origin and entrance
title state on return. Topology does not bypass room collisions or closed
shutters. In `$040c`, the north-only floor block uses the same motion and
30-update enemy-gate trigger as the stairs puzzle. The generic
`BlockShutter` consumes a rule from imported room data. The importer takes
the block and shutter positions from the original interactions, and the
push direction and replacement tiles from the original block tables. No
room class is needed to connect those mechanics. The shutter draws the
open tile first, then clears its collision six updates later. The native
250-tick proof also needs the detour around the settled block; the 517-tick
Godot replay goes from Lynna Village into `$040a`.

The native random-enemy object record there has flags `$64` and enemy ID
`$32`: three ordinary Keese, not fixed actor placements. One room RNG
drives their shuffled placement and flight in slot order. The exact RNG
primitive is also used by the Darknut. Tests compare all three actors
over 650 updates: seeded admission, 8.8 coordinates, flight angle,
timers, rest/deceleration, boundary reflection, and sprite poses.
The preview uses a known seed. Keese contact uses the imported body
dimensions and damage response, half-open hitboxes and angle selection
shared with the Darknut, and the same Link vitality and recoil. An
18-update hit and an 18-update boundary miss match the original.
The contact replay places Link beside an admitted Keese to isolate the
hit; it is not an alternate map entrance. Link's death handling and
the west key door remain separate.

The L1 sword test equips Link explicitly. It uses the same tap and blade
geometry as Seasons with separately captured Ages artwork. Keese recoil
ignores floor solidity, unlike the Darknut's ground recoil; both use
`EnemyDefeatPuff` for the shared 19-update death part. A 60-update
native comparison covers the hit, recoil, smoke, and delayed count
decrement. The actual sword acquisition, random drops, and persistent
defeat flags are outside this fixture.


The logical room walker and story floor-block host share the same ground
update: sample the floor, apply pit pull, probe walls, move Link, and then
advance the moving floor block. Pit recovery also uses the same update in
both hosts. Story and room-script code retain their own input locks and
decide what a completed push changes.

Ordinary floor blocks are discovered by matching physical layout tiles
against the imported metatile definitions. Direction masks, floor and
settled replacements come from the ROM; the engine locks the selected
face only when a push starts and uses one moving-block slot per room.
The `$040a` east route compares 289 original Link, block and collision
updates. It uses the same block actor and ROM-captured art as the
`$040c` shutter, without the shutter script. Large-room horizontal and
vertical scrolling share position and camera math with the small-room
scroll engine. The original east crossing takes 56 updates and lands at
`($09,$52)` in `$040b`. The entered west shutter is already substituted
by the original room loader. Register-level horizontal tile streaming is
outside this proof.

The shared logical room walker and story route both admit and advance Gels
through the same group controller. Gels in `$040b` use the same shuffled room admission and shared RNG as
Keese, with an additional source-backed solid and forbidden-metatile
filter. `ActorMotion` shares the side-profile probe table and fixed-point
velocities between flight and ground actors. Gels use ground collision
when inching and can cross holes during a hop. Their wait, inch, crouch,
hop and landing states match 512 updates per actor in a stationary
target fixture, including the four captured movement poses. On contact,
the Gel uses the shared half-open hitbox geometry without dealing damage.
The attached Gel publishes shared control restrictions for the next Link
update and preserves its fractional position under Link. The attachment
animation, moving every other update, accelerated release on newly pressed
buttons, and hop-off all match native hit, boundary-miss and button-pulse
traces. A Gel takes sword damage through the shared blade overlap. Unlike
Keese, it does not recoil. It advances one final AI update before the
shared defeat puff takes over, and remains in the room enemy count until
that part ends. Original isolated and connected sword tests verify both
paths. Dungeon shutters in both rooms use the same art and collision
transition engine. The imported enemy controllers in `$040b` wait for Link to leave
the entry tile, update his local checkpoint, and shut until all three
Gels are gone, including their smoke. The full route matches the 282
original enemy, tile, collision, position and checkpoint updates, followed
by a 44-update scroll to `$0408`. Ordinary sword sound and defeat drop
selection consume the original RNG draws, and the low sword height can
catch a Gel near landing. Item drops, hardware-interleaved shutter
pixels, and story equipment remain separate.

In `$0408`, the generic pushblock stops leaving a solid floor tile when
its destination is a pit. The shared room walker and the connected story
route both bind latching button parts from OROB and the dungeon's native
interaction $20 subtype 0 from ORSC. The script compares the exact trigger
byte from the preceding floor-part update, then shows a puff and publishes
the chest tile and collision. The previous room-specific entrance-pack
recipe and its second reveal runner are no longer used. This currently
covers latching buttons pressed by Link; hold-down buttons and other
trigger producers are not inferred. The stair
and chest scripts use one shared puff: their 19 CGB frames are
byte-identical when Link is hidden during capture. Tests compare all 576
native updates on the three-block route, including the switch at update
543 and the chest's appearance at 562. The falling-block effect is
outside this slice.

`TreasureChest` handles the ordinary A-button probe and item rise.
The native chest table supplies the coordinate and treasure variant;
the award callback updates shared per-dungeon `DungeonKeys`. Room code
does not decide how to open a chest, or when to award the item. The
textbox uses the same `NativeTextbox` as title and Rupee text, including
the original explicit `stop` gate. The open tile and key sprite use
native CGB captures.

After walking around the puzzle blocks, a new A press from below opens
tile `$57` at room tick 1345. At tick 1378 the key count increases and
the textbox opens. The Godot replay compares all 802 approach and award
samples after the reveal fixture and dismisses all three textbox gates.
Open chests are remembered within the running session. Other treasure
awards, wrong-side text, key spending, and save serialization remain
outside this slice.


### Returning through cleared rooms

`RoomEnemyMemory` follows the native eight-room ring. Its keys are the
low room byte, visits don't refresh insertion age, and the original
slots 1–7 are marked when defeated actors spawn smoke, not when first
hit. Random placement skips remembered slots before sampling tiles.
Enemies flagged as unremembered do not occupy a memory slot. This
changes admission, not the Gel or Keese's movement.

The connected chest return walks 422 updates through the pressure room
and scrolls south for 44. The Gel room loads with mask `$0e` and zero
Gels; the usual shutter controllers reopen the west door. After another
188 walking updates and a 56-update west scroll, all three undefeated
Keese still spawn. The Godot replay compares Link, camera, shutter
tiles and collision, enemy counts, and the retained key against the
native path.

The ordinary west key door uses the imported directional tile definition
and the same timed door controller as block and enemy shutters. A sustained
cardinal push spends one key from the current dungeon and sets both
room-edge flags. Its open tile appears one update after the spend; six
updates later its collision clears. Both sides use the same verified
open metatile art as ordinary shutters. The opposite tile is an entry
shutter, not a second key lock: the native loader temporarily opens it
when Link arrives through it. The connected replay matches another 244
updates of approach and unlocking plus the 56-update scroll into `$0409`,
including key OBJ height. The no-key message and hardware-interleaved
door graphics are separate.

### Revealing the staircase from the real west entrance

The earlier north shutter in `$040c` also uses ordinary floor-block
motion, the imported block trigger, and the shared enemy-gated shutter.
There is no separate room controller or entrance-pack puzzle table.
The original 250 room updates and the connected 517-update route still
serve as regression fixtures.

The connected route and generic room loader both use ORSP for ground-enemy
spawn surfaces and OROB and ORES for block gates and enemy shutters. The
entrance pack no longer carries a second copy of those rules.

Both room runtimes resolve trigger-controlled shutter placements from
OROB interaction $1e subtypes $04–$07 and apply the shared direction
rules imported in ORES v2. Both ROMs supply their native indexed script
pointers; Seasons uses the same controller, not an Ages table copied
into a new pack. Seven starting phases in each ROM compare 420 updates
of opener art, collision, reclosure and reopening. The generic room
loader also exercises the actual Seasons `$047d` switch and shutter.
Each visit admits latching floor-button parts
once and supplies the same preceding-update trigger byte to shutters and
reward scripts. Floor parts do not depend on a reward script, and their
placements do not live in the stair recipe. Hold-down button variants
use the same dispatcher. They release on the first update after Link
steps off, or 28 updates after a covering room metatile is removed.
Airborne Link cannot press the button. The original pressed tile is
restored after cover leaves without drawing it over the occupant.
Native tests compare 114 part updates per ROM and exercise the real
Ages `$0422` switch and door. Seasons' alternate actor contact and
unimplemented movable-object producers are outside this slice.

The block-stair binding uses the ordered OROB trigger and the ORSC
script's persistent tile effect, so it does not duplicate the block
coordinate, stair coordinate, metatile, or timer in the entrance pack.
The isolated fixture and connected story route use that same binding.
The entry shutter's ordinary controller
waits until Link has cleared its proximity, updates his checkpoint at
room tick 17, and closes at 26. The connected route, isolated fixture and
generic room walker use the same floor-block trigger. That trigger owns
the movement lock, temporary block metatile, and pseudo-enemy count.
The stair script runs in the common interpreter and uses the same puff
art as other tile reveals.

The connected Godot replay follows actual entry at `($e7,$52)`. It
pushes `$38` east, `$28` north, then the puzzle block `$2a` east;
the original gate drops at 334 and the stair tile appears at 353. All
353 samples compare the moving block, each relevant tile and collision,
Link and camera, checkpoint, and reveal.

The connected descent uses the same stair aperture and side-room exit
as the isolated tests. The reward walk takes its starting position,
facing, and reward as data; it no longer assumes Maku Road or a test
spawn. On pickup, the native text pauses the camera in the frame it
opens. The ladder return uses the original 17 source updates plus one
arrival update. The top-down session keeps its keys and wallet, restores
the solved stair, resets temporary block movement, and suppresses descent
until Link steps off the landing. The connected playback compares 526
original approach, traversal, pickup, and return samples; the separate
native text pack verifies the input gates. No save-file persistence is
implied.

### Post-reward floor switch and north exit

The following 712-update route reuses ordinary block movement and the
same latching button as the chest puzzle. The button sets trigger bit 0
on update 605. Both original trigger shutters show the open tile four
updates later, and collision clears six updates after that. The native
button pixels are identical to the chest-room capture.

The 44-update north scroll settles at `($78,$a6)` in `$0406`. Its
original background, south entrance substitution, east shutter, and
two fixed-position Stalfos records are imported separately.

Ordinary Stalfos use the shared fixed-point actor motion but reflect
from walls and holes before moving. Their movement interval, heading
selection, and two native CGB poses match 256 updates at each of two
seeds. The fixture records both the original arrival seed and the
connected build's current seed, then samples the ROM with each. The
build does not reset its RNG for this room. Their body collision uses
the same hitbox and Link recoil systems as Keese; original hit and
boundary-miss traces cover eighteen updates each. Sword damage,
enemy defeat, and the destination's block gate remain separate.



## Dry side-view movement

`SideViewWalking` shares fixed-point steps and wall probes with ordinary
top-down movement. It reads the center and eight-pixel-below terrain from
`RoomTerrain` and owns ladder contact, the platform lip, and gravity.
Room code owns warps, textbox timing, camera, and rewards separately.

Both the isolated Rupee approach and the start at the genuine `$0605`
landing use the same movement and reward code. Independent native traces
verify 492 movement updates through the two ladders, pickup and climb back,
and 253 updates for walking off a ladder and falling with horizontal
momentum. Water, ice, jumps, hazard responses and the native ladder sprite
animation are separate from this dry movement slice.

The connected Maku Road route composes that chamber with the top-down
pushblock room. The original records select a north edge to group 4
selector 8, then a short position entry on the opposite stair. The north
exit uses the same fixed-speed vertical warp walk as the other doors.
A new room visit resets the block's tile state without resetting the
open stair or wallet. The entered-stair latch suppresses instant reentry.
The standalone and connected reward share the same textbox session
and presentation; the route itself owns only room changes.


## Small-room scrolling

The spring Temple Remains preview admits only the verified east and south
neighbors of `$0014`, and the corresponding returns. The renderer clips
the admitted rooms' backgrounds against the shared camera rectangle; only
the two rooms on the active scroll axis overlap it. The original loader
resolved each destination and supplied the background and collision captures.

Both axes use five setup updates, four screen pixels per camera update, and
two finishing updates. The original advances Link by $60 in 8.8 coordinates
on each horizontal movement update and $80 vertically. The vertical trace
includes the hardware SCY offset for the 16-pixel HUD. Input is locked until
the destination position becomes room-local.


## Shared breakable terrain

The importer reads the original breakable-tile lists for all six
collision profiles, followed by each game's operation masks, effects,
drop selectors and replacement tiles. `ORBK` keeps those tables separate
from individual room layouts. A native non-mutating query checks all
256 metatiles and 20 operations in each profile, 61,440 queries total.

The shared outdoor L1 sword now changes supported plain tiles on the
third swing phase (update seven). Ages `$0063` cuts `$c8` to `$3a`;
Seasons `$001d` cuts `$e5` to `$04`. In both traces, the tile and
collision change together; the source layout is not edited. This first
slice handles explicit replacements without drops, puzzle effects or
terrain changes. The same cut spawns the native grass interaction one
update before its first visible frame. Eight poses run for four updates
each; the last pose is held for the terminal update and disappears on
update 41. The `ORDB` capture contains original grass OBJ pixels for Ages
and each Seasons season. Cut audio, indoors, and other tools remain
separate. An imported fixed drop producer can also respond to a changed
tile independently of the terrain's random drop selector.

`ORIR` imports the enemy and terrain drop descriptors, eight native
probability masks, item sets, and the Seasons Subrosia remap. A native
matrix checks the selected item and final RNG state for 73,216 rolls
across both games. The connected Ages route reads the same tables
when advancing encounter RNG, rather than importing a second list of
probability masks into the entrance pack. Ages `$0006` exercises both a successful random heart
and a miss. The random heart allocates on the strike update and begins
bouncing on the next part update. One- and five-Rupee outcomes
use the same item-part motion and the room session's wallet, with original
sprites and native payout traces in Ages `$0006` and Seasons `$0068`.
Other item kinds are not wired into this allocator.
Shared enemy defeats now reserve a smoke part and turn it into eligible
loot in the same slot instead of allocating a second part. The original
Darknut trace shows the sword occupying slot zero through recoil, so the
smoke and its heart both use slot one even after slot zero is free. The
ordinary Keese sword route also exercises the shared transform. Native
parts outside the modeled swords, smoke and pickups are not yet
represented in this pool. The connected Maku Road and generic room runtimes share
the same loot-session coordinator; it owns slot allocation, the item
tick, native roll rules, and payout to a shared visit wallet. The
connected Gel capture with drop eligibility enabled confirms the first
Rupee initializes in slot zero on room update 73 and is collected on
update 92. A second Gel's heart inherits its seven-pixel height on
update 180. The enabled-drop replay compares all active part slots,
positions, height, visibility and wallet values for 282 updates, then
repeats the native north scroll. The earlier rescue reference replays
keep their original, drop-disabled fixture state.

## Ordinary leaping enemies

Ages fixed Tektites use imported subtype placement, native leap
velocity and artwork, and the same 8.8 elevation step as Gel jumps
and rebounding enemy arrows. The generic room runner draws the
original pose at the current height. Ages rooms `$0031` and `$0119`
verify two cooldown profiles, both leap sizes, wall reflection,
landing, and shared room RNG across 1,920 updates. Native close
contact hits at height minus seven and misses at minus eight. A
grounded level-one tap in `$0031` verifies recoil, smoke, and the
delayed count; a high leap is outside the sword's reach. The same
room scheduler admits fixed red Sword Masked Moblins and random
Tektites in original object order in Ages `$0040`, `$0042` and
`$0060`. It reserves fixed positions before rolling random spawns
and keeps the defeat ordinals even when actors are skipped. Four
native traces cover three approach directions and a masked revisit.
Other hazard or item reactions and unsupported placement modes remain separate.

## Ordinary and script-admitted archers

The story and generic room runtimes share cardinal archer movement,
projectile allocation, updates, and sword and body contact order.
Ages `$0062` admits one Masked Moblin from the original fixed object
list. Three native 384-update traces cover movement, attack decisions,
RNG, and arrow flight and bounce. Other native archer subtypes and
mixed enemy allocations are not inferred from that room.

The ordinary Sword Masked Moblin and Darknut use the same sword patrol,
wall probing and linked weapon shape. Their chase speeds and turning
cadences come from the respective native behavior. The fixed Seasons
`$00cc` Moblin matches native body versus sword contact, front clash,
rear damage, and the sword-slot handoff to defeat smoke. Ages `$0441`
uses one fixed cohort for both enemy types, in imported placement order.
It verifies the shared RNG, movement, linked swords and arrows for two
384-update traces. Body contacts resolve in actor order and precede the
collision pass over the shared part slots. The room still refuses
encounters with unsupported enemy producers.

## Darknut in southern Temple Remains

The generic Seasons room loader admits the Darknut from its OROB actor
record and season mask. It shares the existing species movement, sword
guard and hit model with the reference fixture. Fixed Darknuts and
item-drop producers are independent actors in their original slot order.
The Darknut never advances RNG on behalf of another actor. The original
red pair in Seasons `$04cc` shares one RNG in slot order, and its 384-frame
motion trace covers both actors. Capture data supplies motion and art,
not placement. Mixed encounters involving unsupported enemy families
and simultaneous multi-enemy sword outcomes are not inferred.

The reusable `$59` producer remembers its metatile, then requests an
item part after that tile changes and the item is available. If no part
slot is free it retries; only a successful allocation marks the original
placement for room re-entry. Four native traces cover Seasons `$0024`
and `$05b3`, including availability, a full part pool, and the original
counts and RNG. The core accepts inventory and allocation callbacks.
The supported heart producer now allocates a shared item part on dry
outdoor ground. Ages `$0063` supplies short op `$fa` records; Seasons
`$001d` places the same `$59` actor explicitly. Both rooms use
uncounted producers and the same part system. The sword cuts on update seven
and the original producer allocates its heart on update eight. The drop uses
native bounce, pickup height, half-rate flicker and expiry in both ROMs.
The preview draws original OBJ pixels and collects four internal health
units. Other drop kinds, hazards, ring effects and arbitration with
other native part pools are still separate.

`capture_temple_enemy.py` runs the original room object loader with all
four season settings and verifies slot re-admission. It initializes the
Darknut body and sword part and captures two frames per facing with the
original CGB pixels. `ORDE` version 5 includes the captured spawn records (including the logical
placement bit, distinct from the physical slot),
probe offsets, hole-blocking stripes, angle tables, velocities and eight
render poses. No generated game data is tracked in Git.

The isolated preview starts each visit with a controlled RNG seed and
accounts for the room's two usual enemy initialization draws. Far and
near Link fixtures compare 384 ticks each against native positions, patrol
and pursuit states, timers, facing, animation clocks and RNG. Other
enemies, items, global RNG ownership, and sprite handling
during scrolling are not covered here.


## Ordinary enemy contact

The capture reads the Darknut body and sword radii and damage from
initialized object slots. It also reads the sword offsets, orientation
radii and contact response timings from the native tables. The ordinary
contact pass tests the body first and the sword second, using the native
half-open collision bounds. It queues damage at the end of the current
tick and applies it before Link moves next tick. `LinkVitality` owns the
shared health used by both pits and enemy contact.

Four native close-range fixtures isolate body, sword, overlap and a
boundary miss. Across 200 ticks they compare the pending damage, applied
health, brief protection, knockback angle, timer and 8.8 coordinates. The
Godot contact setup places Link in the isolated lower corridor, not at a
new travel entrance. Shields, player attacks, palette flashing, sound,
and enemy defeat are still outside this slice.


## Basic sword swing

The L1 tap fixture sets the native inventory and feeds A-button presses
through the original object and item passes. The parent sword selects
four motion-locked phases lasting three, three, eight and three ticks.
A new press can restart the swing in a different facing; otherwise Link
resumes movement on the tick the swing ends. The 46-tick fixture compares
direction, movement, restart and release against the original routines.

`ORSW` version 2 contains the 16 native composite body-and-sword poses
and their native blade offsets, radii, and damage. No extracted data is
tracked in Git. Godot maps Z and controller A to the same tap. Charged
swings, held poses, and damage rules for other actors remain separate.

## Darknut sword duel

Each tick advances Link, applies any recoil waiting on his weapon,
updates the enemy body and sword part, and then resolves contacts. The
Darknut body can block based on its facing. Its sword can clash even
after a successful body hit, so the two results are not mutually
exclusive. The actor reads native guard-angle masks, damage protection
timings, and short recoil speed. The front and rear corridor fixtures
match 32 original ticks of health and both positions and recoil
counters.

## Ordinary Darknut defeat

A lethal rear swing cancels the clash, leaves the body in its enemy slot
while it recoils, then swaps it for a seven-frame, 19-tick smoke part at
the final position. `ORDP` contains both palette phases of the original
PPU poses, captured by the same tool as the sword. The finish is verified
against the native part and enemy passes in a 41-tick wounded-enemy
fixture. The tested RNG state produces no random drop.

The preview remembers the defeated logical placement bit on room revisit.
Revisiting a room does not refresh its entry in the eight-room ring:
after eight other new rooms, the Darknut can spawn again. The native
loader trace checks both cases. The current three-room preview cannot
exercise eviction through normal travel. The nearby `$59` actor waits
for a tile at its position to change; it is not the Darknut’s drop.
Random drop selection, kill counters, death audio and other enemy types
are not ported.


## Ages: rescued Maku Tree passage

The main branch's Maku flower regression exercises the north edge of
Lynna City and observes entry, arrival and re-entry. This slice ports
the route itself. Native group 0 edge sources `$06`/`$07` select
`$00:48`/`$00:38`, regardless of the incoming horizontal half. The
importer verifies those records in the pinned ROM. The past room bit
selects the rescued Maku Tree layout, while the separate save flag opens
the barriers in the present screens. The Lynna City capture initializes
the native shared palette before loading its tileset.

The PyBoy trace compares approaches, source walk-off (17 logic ticks),
destination walk-on (29), and both settled positions/respawn coordinates.
The Godot round trip reproduces 116 traced logic ticks and draws Link
from the Ages capture. Backgrounds are single frames from the native
loader. Other NPCs, the normal HUD, fade and palette scheduling remain out
of scope.

The native interaction pass admits the present Maku Tree (`$87:$00`) and
spawns its flower (`$86:$00`) at the same coordinate, `$50,$40`.
The flower has higher OAM priority than the expression below it. The
importer captures their visible composite on the original PPU, and records
the duration and loop of each pose. It verifies the native parent–child
references, flower bounds, both animation loops, removal in Lynna City and
reset on re-entry. Godot loads these visuals as soon as the Maku room is
admitted, including during automatic entry, and clears them when the next
room is loaded. State 4 and state 7 match 400 and 56 idle ticks respectively;
state 7 advice remains unimplemented.

### Maku state 4 advice

The supported unlinked advice uses the native interaction radius of eight
pixels (strict bound), measured at a point ten pixels ahead of Link.
The native A edge writes map advice byte `$03` and opens text `$0503`.
The importer advances the original textbox with the pinned default text
speed, captures the PPU output at each publication, and records the
two page waits and the final close. It also verifies the native arrow's
alternate image. The compressed generated pack `ORDG` is never committed.

The preview keeps movement locked through the closing frame and preserves
the map hint in memory, not in a save. The 428-frame publication sequence,
blinking page cursor and input gates are checked against the native capture.
This is one complete repeatable dialogue fixture at normal reveal speed,
not a shared text decoder or a port of the advice script engine. Text-speed
settings, reveal acceleration, sound and the remaining story states are
not yet supported.


## Ages: first large Maku Path room

The original Lynna City left entrance at tile `$21` resolves to
group 4 warp selector 0, room `$0404`. The native harness walks into
the door, checks the instant source transition, and follows 29 destination
updates to centered arrival at `($78,$95)`. The standalone Godot
preview starts there; the main Ages route connects it to the city.

The large version 2 `ORBG` capture stores 30×22 hardware tiles without the
32-tile ROM row padding; version 1 small rooms are unchanged. Four
overlapping native PPU viewports agree across all shared pixels and cover
the full 240×176 image. The indoor camera follows one pixel per axis per
update, clamped to `[0,80] × [0,48]` for the 160×128 viewport. Tests compare
151 native walking/camera updates and a separate 220-update easing trace.
The connected route also verifies the 188-tick city approach across the
ordinary stairs, the automatic walk-in with its settled camera, the
21-tick interior approach and 17-tick walk-off. The west door is a
position warp on its partially solid tile; the return is an edge warp
that admits Link at `($18,$28)` facing south. The native entered-tile
flag prevents reopening the doorway until Link leaves that tile.
The 840-case native grid tests its exact aperture in both flag states.
The 321-tick Godot replay covers the three rooms and both legs
of the doorway. It excludes the original palette and tile-upload
scheduling during loading. Dungeon actors remain unimplemented.


### First large-room scroll

The Maku Path's original dungeon map chooses room `$0403` north of
`$0404`, not an overworld-coordinate offset. The pinned records share a
tileset, but the importer captures each room's full background and
collision separately. The adjacent textures draw 176 pixels apart.

Each direction has four setup ticks, 32 motion ticks and eight finishing
ticks. The camera moves four pixels per motion tick while Link moves
half a pixel. At completion Link's local origin moves by 176 pixels,
and the hardware tilemap's retained origin wraps modulo 256. The tests
match both 44-tick traces including Link's 8.8 coordinates, the camera,
the scroll registers and control handoff. The connected Godot replay
approaches from the Maku Tree and re-enters the dungeon entrance from the
north. Drawn tilemaps are still static captures: the full native
per-row graphics upload pipeline and dungeon actors are not ported.


### Dungeon entrance title and checkpoint

The native entrance interaction `$12:$00` initializes during the walk-in
from the city. Contact at `($78,$95)` consumes the actor, opens text
`$0200` (the US ROM's “Maku Road”) and records the dungeon checkpoint.
An ordinary scroll from `$0403` does not rearm the title; leaving through
the city door and entering again does. The standalone room preview starts
after entry and does not trigger it. The statue spawner finds no eye tiles
in this room and produces no sprites.

The title and Maku advice share one native textbox importer and playback
clock. The title begins eight pixels into the gameplay field vertically
and its ordinary reveal and close span 87 updates, plus any time waiting
for input. The checkpoint remains in memory after the next room scroll;
the shared save format and death flow are not yet implemented.


### Enemy damage, block triggers, and room exits

The Stalfos fight in Ages `$0406` uses the ordinary L1 swing, shared
enemy damage and recoil clocks, and the same defeat puff and recent-room
memory as other enemies. Ground recoil stops against a wall while a
flying enemy can pass through room solids. A body hit signals a
one-update pause to the Stalfos, even as Link starts recoiling.

The pinned object record supplies the block position and enemy-count
threshold. The shared block trigger contributes one enemy to the room
count; it restores the original pushable block when both Stalfos are
gone, then releases its own count 30 updates after the block moves.
The same shutter and scroll systems take Link east into `$0407`.
The connected proof checks 350 in-room updates and 56 scroll updates.
The ROM fixture equips L1 explicitly; this is not story equipment
progression or a port of the torch interaction in the next room.


The generic room walker, connected story route and isolated reward fixture
use the same two-update descent and the same side-view visit for movement,
native textbox blocking, and upward departure. Reentering a chamber resets the movement state without
clearing its collected item or wallet.

The connected route no longer keeps separate enemy placement rows in
the entrance pack. It resolves ordered OROB groups for Keese and Gels
and fixed Stalfos from the same object catalog as the generic loader.
Those encounters share `RoomEnemyActors` for movement, weapon contact,
restrictions, and defeat memory. The route preserves its visit-relative
Keese clock and the absolute clock used by Gel attachment and smoke.
Scripted story actors remain separate.

### Fixed ground treasure

The Piece of Heart in `$0406` and the side-view 30 Rupee reward share
the ordinary ground treasure contact, collection flag, and presentation
request. Both the shared room loader and the connected story route
read positions of Ages interaction $dc subtype $07 from OROB. The importer
validates that the original producer grants treasure $2b subtype $00;
there is no separate hall placement in ORAD. The optional branch after
Stalfos combat matches 387 in-room updates, including the half-open hit
boundary and the camera freeze on award. The held Link and heart sprites
are native captures; the shared textbox retains the timed heart meter
animation rather than treating it as repeated input gates. The piece
count and one-time pickup flag are in memory. Four-piece container
conversion and save persistence are not yet covered.


### Position warps between the past Tree and Maku Road

Present and past Tree doors use the same sourced position-warp records,
collision-dependent aperture, fractional-coordinate transfer, and landing
tile suppression. The past Tree resolves logical `$0138` to the original
physical group 2 layout, not to the present tree's artwork. Large rooms
receive their own imported terrain; the center stair in `$0407` slows
ordinary walking before the north warp opens.

The ordinary logical-room runner resolves both explicit tile destinations
directly from the bulk ORWP/ORWS tables. It shares the one-update source
handoff and fractional landing with the story route, and restores facing
from the destination metatile. Landing suppresses the entered tile until
Link leaves it, and room actors receive the explicit landing tile rather
than an invented scroll direction. Random placement uses the same shuffled
tile stream, fixed reservations, and defeat slots as scroll admission; a
warp rejects candidates less than three tiles away on both axes. Native
offscreen positions use the northward-scroll bounds. The diagnostic
`--fixture-warp-arrival=08` with `--game=ages --logical-room=0525
--play-room --room-actors --fixture-drop-seed=99b3` starts after the
original destination record. It verifies the first Keese positions
without pretending to execute the side-view source transition. Hardware
fades and the unsaved rescue scene in the logical-room preview are separate.

The connected proof covers 237 walking updates to the north stair,
its immediate source handoff, the native landing and facing, and the
return after leaving the suppressed doorway. It verifies both logical
warp modes, including the return's fade request, but excludes hardware
fades and story actors from the movement-only sequence.

The side-view stair runner also admits stairs already present in the
room layout, not only stairs exposed by a room script. Ages `$0525`
connects to `$0710` using the ordinary warp tile, and only the native
left exit quadrant returns up the ladder. A 78-update native movement
trace verifies both handoffs and preserved fractional coordinates.
The return admits the top-down actors using the real landing tile.
The corridor also admits its three ordinary Keese from the same
layout, placement rules, RNG stream, and flight model used above ground.
The pinned ROM matches 650 actor updates covering launch, movement,
animation, and boundary reflection. Ordinary body contact uses the shared
hitbox and health state. Link's side-view movement flattens knockback to
the horizontal axis and advances its clock twice as fast while falling,
without stopping gravity. Ladder, vertical, falling, and miss cases match
96 native updates. The diagnostic `--replay-room-side-contact` on
Ages `$0525` with `--play-room --room-actors` descends the ordinary stair
and pauses after the real corridor hit. Ordinary side-view sword taps
reuse the inventory, swing clock, hitboxes, and Keese defeat sequence.
Standing and ladder strikes and a miss match 180 native updates; other
weapons, special sword moves, and side-view drops are still pending.


### Ordinary NPC conversations and solid actors

The present Tree and saved Sprout share the ordinary A-button probe:
test a point ten pixels ahead of Link against the native strict-radius
rectangle. The Sprout's source object supplies her position, and the
saved branch of her original script supplies the radii and conversation.
The native fixture verifies the probe in all four directions and matches
the actual walking approach, two rejected presses, and repeat conversation.

NPCs and moving blocks both resolve solid actor contact along the lesser
pixel overlap without changing fractional coordinates. NPC art and text
are native captures; ordinary modal dialogue still uses the shared native
textbox. The logical-room runner admits ordinary NPCs by the source room
and their required story flag. It resolves sprite and dialogue resources
by the placement's room, position and text ID and shares the same contact
geometry as the story route. The generic saved-state preview deliberately
sets flag `$12`; without it, the saved Sprout does not appear. This does
not simulate the earlier Moblin rescue or open the story gate. The generic
approach matches 88 native updates, including a rejected wrong-facing
press and reopening after the original 59-update textbox.

The present Tree expression capture stays specific to its original art,
but playback is not a Tree actor: the common pose timeline expands
native frame delays, loops from the imported start position, and resets
when a room admits the sprite again. The same timeline evaluates the
per-update poses of stationary NPCs.


### Timed gates and conditional south exit

A sourced timed tile sequence distinguishes interleaved artwork from
metatile and collision writes. The past Tree gate publishes four
visual stages over 91 updates; the middle tiles become passable on
update 31, the outer tiles on 91. Each stage uses the same native reveal
puff already shared by stairs and chests. The final stage marks the
room flag. Both the story route and the logical room runner use
`RoomTileSequenceVisit` to apply writes, draw shake values from the room RNG,
and restore the logical open tiles without replaying the animation. The
interpreter still decides when to start a sequence; merely admitting a room
does not run its story event.

The post-battle probe explicitly starts the same gate interaction the
rescue script would allocate. After it opens, the source edge record
admits past Lynna Village using the existing vertical walk-off and walk-in
clock; the probe verifies 120 native updates after the gate. The rescue
battle and preceding/following cutscene dialogue remain separate work.


### Cardinal archer movement and combat

The Masked Moblin uses the shared native four-probe ground motion,
body contact, sword damage, ground recoil, and defeat puff. The
cardinal patrol follows the original walk and eight-update pause;
turns keep or restart the directional animation as the ROM does.
The importer reads the two cutscene placements and the enemy-conversion
helper rather than treating them as permanent room spawns.

The native proofs cover 320 movement updates in each of two encounter
streams and one 64-update sword defeat starting from the actual Tree
arrival. The surrounding rescue script is not yet part of the
encounter preview.

Enemy arrows use room-local part slots, independent of the archer.
Room arrows, enemy smoke and ground loot share the native 16-slot,
lowest-free allocator. Actor allocations finish before active
projectiles advance; when smoke becomes loot it keeps its slot.
A native ordinary Masked Moblin trace checks a bouncing arrow in slot
0 while smoke occupies slot 1 and becomes a heart there. This does
not claim allocation parity for other part types.
The arrow inherits the source actor's whole-pixel position and then
adds its directional muzzle offset. It initializes before moving,
checks the tile at its current position, and advances at native speed
`$200`. It can leave the screen or rebound from a wall. A sword
collision queues the same rebound on the next update; contact queues
Link's shared health and recoil reaction and removes the arrow on the
next update. The rebound reverses course at speed `$40`, applies
gravity, cycles through four original poses, and ends after 32 updates.

The ORAR fixture checks 100 original updates each for a continuous
sidestep from the Tree entrance, a direct hit, and a sword collision.
The latter two start from explicit test positions. The deflection run
also verifies a second simultaneous arrow from the other archer.
Shield contact and the distinct subtype 1 startup are not covered.


### Enemy-count dialogue

The encounter catalog imports the rescue battle's dialogue identifiers
and delays from the original controller. The shared encounter dialogue
clock can warn when one actor remains or go straight to the clear line
when both are gone. It listens to the native defeat-part count rather
than counting visible sprites. It does not own actor placement, combat,
textbox drawing, or the gate.

The ORBD proof runs the original controller on three enemy-count inputs:
separate kills, simultaneous kills, and the second kill during the
warning delay. The connected replay takes the actual stairs, defeats both Moblins, and
opens and closes the original warning and victory lines. The 243-update
proof includes both native damage and recoil reactions, the last recoil
update accepting movement, and the enemy counts dropping after the smoke
effects. The connected aftermath adds 324 original gameplay updates from
victory to the return of movement. The shared aftermath controller locks
input, follows the native axis waypoints without discarding fractional
position, requests the two native textboxes and existing timed gate,
and publishes the story index and map-advice result. The opening
choreography and broader saved-world effects are not part of this
replay. The development textbox fixture leaves the player name blank.

The departure controller watches the original interior rectangle after
movement resumes, defers the goodbye to the next update, and releases
transitions only after that line closes. The same edge transition and
room loader then take Link into past Lynna Village. The ORRE proof
covers all 112 gameplay updates from the aftermath to arrival, including
the locked approach, textbox request, and the original walk-off and
walk-in.


### Unsaved encounter opening

The opening fixture starts after the original staircase arrival.
The unsaved story state admits the Sprout and both Moblin actors.
The encounter opening composes the shared reveal puff, room tile
publication, native fixed-point hop, and native textbox system.
The approach tests exercise the original collision trigger with immediate
and delayed player input. They check 381 and 437 gameplay updates:
the actors finish their current hop, turn toward Link, play the
challenge, and convert to live enemies on consecutive updates. The
first enemy initializes before the second is available, preserving
the order in which the shared combat code draws random numbers.
The delayed proof compares the two down-facing pose phases without
requiring their alternate sprite variants. The remainder of the
fight is still verified by the separate combat replay.


### Continuous rescue replay

The continuous replay traverses the actual staircase, starts the
unsaved opening, fights the converted enemies, and leaves through
the shared departure path. It does not initialize a replacement
fight, reset Link's position, or reseed the running engine at the
handoff. ORRC checks 744 post-handoff gameplay updates and the
preceding ORRI trace checks the opening. The shared gate now consumes
the native two-axis shake random draws; the proof checks the room
random stream through the last gate stage. Both story flags also
carry through arrival in Lynna. The Sprout remains a separate room
actor after handoff. The source enemy-count cues drive her reaction
timing, the shared contact geometry handles her solid body, and ORSP
checks her own 744-update sprite and presence trace alongside ORRC.
Save-file persistence is outside this proof.

## Story cutaways

The existing scene interpreter sequences both games' original dialogue and
stage cues. Cutaways supply indexed tile planes, the CGB camera and palette
timeline, and separate actor tracks. They do not replace the active room or
run a second game-specific interpreter. When scenery animates, ORSB v3
stores each distinct variant as changed 8×8 tiles against the base plane;
older static ORSB v2 packs still load. The importer can fold a tile-aligned
scanline change into a plane before export, as in the Ages cutaways. Godot
updates one stage texture as the imported plane or palette changes. Story
progress and the actual return to gameplay remain separate script effects.
