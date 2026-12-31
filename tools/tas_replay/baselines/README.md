# Reviewed CI coverage floors

The binary gzip files are immutable known-field masks, not game state
captures. Their headers reference the input plan, ROM/movie fingerprints,
BIOS fingerprint, clocks and field schema. Each logical update stores one
little-endian bitset per physical slot in the declared pool/address order.
Bit 0 means occupancy is compared, the remaining bits correspond to the
declared live fields. The files contain no original ROM values.

| Game | Supported CI LCD prefix | Native updates | Unknown slot observations at review | Source |
| --- | ---: | ---: | ---: | --- |
| Ages | 283,174 | 269,495 | 1,793,121 | [Verified native Link special dispatch coverage](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52301527443), before Veran Warp corruption |
| Seasons | 7,402 | 7,191 | 85,709 | [Verified Link dispatch state coverage](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52297679866) |

The reviewed expansion adds only D000 height, animation counter and
animation parameter bits: 767,013 additional payload comparisons in Ages
and 11,403 in Seasons. Every prior bit is retained, independently verified
against the original masks, and both complete replay horizons have zero
compared mismatches.

The subsequent Ages producer expansion adds 653,481 verified payload
comparisons from actual enemy identity, state, counter, fixed position,
visibility and captured tile; tile remains unknown before initialization.
Total compared payloads: 10,460,152 Ages and 31,275 Seasons. Every prior
bit remains set; the Seasons floor is unchanged.

The next expansion compares live Goron and Seasons opening actor IDs,
subids, authored variants and authoritative native dance/troupe state.
Verified 317,648 new Ages and 91,696 new Seasons payload comparisons;
current totals 10,777,800 and 122,971 respectively. Both actual masks
retain every previous bit and have zero compared mismatches.

The next shared pupil and energy-bead expansion adds 272,352 verified
Ages payload comparisons after correcting pupil scroll-mode admission.
Total compared payloads: 11,050,152 Ages and 122,971 Seasons (unchanged).
All prior bits remain set; both replay horizons have zero compared mismatches.

The subsequent shared shutter expansion adds 472,732 verified Ages fields
from actual identity, state/substate, counters, angle, speed, visibility
and converted XY (after state zero). Current comparison totals are
11,522,884 Ages and 122,971 Seasons (unchanged); all previous bits retained.

The common Keese expansion adds 128,550 verified Ages payload comparisons
from actual movement state, timers, angle, speed and height; the turning
variant is covered by targeted both-ROM validation. Current totals
11,651,434 Ages and 122,971 Seasons (unchanged); every prior bit retained.

The Ages time portal expansion adds 142,047 verified payload comparisons:
live ID, subid, state, fixed XY, visibility and the temporary portal's
captured packed position. Native cutscene placement, always-update
admission and incoming state-zero dispatch are restored. Current totals
11,793,481 Ages and 122,971 Seasons (unchanged); every prior bit retained.

The common Zol expansion adds 126,204 verified Ages payload comparisons
from actual native state, counters, angle, speed, height, stun and green
emergence latch. The native no-knockback weapon branch now consumes the
correct species hit status; direct both-ROM fixtures exercise green and
red variants. Current totals 11,919,685 Ages and 122,971 Seasons
(unchanged); every prior bit retained.

The common enemy sword PART expansion adds 63,530 verified Ages payload
comparisons from actual identity, state, parent ID, fixed position,
visibility, invincibility and recoil angle/counter. The source-linked
initialization and both-ROM sword combat fixtures prove these fields.
Current totals 11,983,215 Ages and 122,971 Seasons (unchanged); every
prior bit retained.

The common ground button PART expansion adds 85,824 verified Ages payload
comparisons: live identity, state, counter1, pressure var30, position,
visibility, and the trigger index var03 after state zero. Both-ROM
pressure/release fixtures cover the actual trigger latch. Current totals
12,069,039 Ages and 122,971 Seasons (unchanged); every prior bit retained.

The Ages rescue actor expansion adds 144,938 verified payload comparisons:
live actor identity, state/substate, fixed XY/Z and visibility, plus the
monkeys' index and actual counter1/2. Their turn timer is a separate
native alias; the full rescue ROM fixture independently checks it.
Current totals 12,213,977 Ages and 122,971 Seasons (unchanged); every
prior bit retained.

The shared Link collision register expansion adds 1,278,355 verified Ages
payload comparisons and 19,005 Seasons payload comparisons: live D000
fractional damage, contact latch, invincibility, recoil angle and duration.
All prior bits remain set; both actual masks were compared row by row with
identical reference/plan headers. Current totals: 13,492,332 Ages and
141,976 Seasons. Both full supported horizons and all standard CI jobs
pass on e53a2be, with zero compared mismatches.

The shared Link physical dispatch-ID expansion adds 247,268 verified
Ages payload comparisons and 3,417 Seasons payload comparisons, solely
from the actual live D000 special-object ID. Native deferred external
cutscene ID handoffs now retain identity through source fades and consume
the pending request at the following Link visit. General unrepresented
cutscene controllers remain unknown. Both masks retain all prior bits;
current totals are 13,739,600 Ages and 145,393 Seasons, with both replay
and standard validation green on d739145.

The shared Link state-dispatch expansion adds 202,596 verified Ages
payload comparisons and 686 Seasons payload comparisons, solely actual
D000 state. Source state-zero room loads, summoned warp, Patch's native
state08 request and deferred special-object ID override are represented.
All previous bits are retained, independently checked against both CI
artifacts. Current totals: 13,942,196 Ages and 146,079 Seasons.
Both TAS horizons and all standard jobs pass on b438cb3.

The active Link substate and counter expansion adds 18,172 verified
D000.substate and 697 D000.counter1 payload comparisons in Ages. The
Seasons supported prefix does not visit these handlers; both-ROM targeted
fixtures verify the shared active forced-state dispatch. Current totals
are 13,961,065 Ages and 146,079 Seasons. All previous bits retained; both
TAS replays and all standard jobs pass on 2863b44.

The special dispatch/timed state expansion adds 2,041 verified Ages
payload comparisons (1,121 substate, 307 each subid/state, 240 counter1
and 66 var03). The original Gale item publishes Link substate two at the
actual menu-opening visit. Existing direct ROM fixtures verify the live
cutscene path, Tokay, Ambi, Palace toss and collapse state registers.
All previous bits retained; totals are 13,963,106 Ages and 146,079
Seasons, both supported TAS replays and all standard jobs green on
f3cf90a.

The native Link planar movement expansion adds 243,954 Ages payload
comparisons (121,977 angle and 121,977 speed) and 618 Seasons comparisons
(309 each). Both TAS replays have zero compared mismatches on 0c040a9
(run 52309655110). Actual movement handlers, source retained registers,
miniboss dispatch masks, cutscene ID handoffs and NPC post-movement
contact own these fields. Independently verified identical headers and
all prior bits. Current totals: 14,207,060 Ages and 146,697 Seasons.

The native Goron dance actor expansion adds 477,987 Ages payloads:
60,698 each enabled/X/Y, 60,696 each visible/visible flags/animation
counter/parameter, and 53,109 full support-dancer Z. The actor owns its
actual slot enabled lifecycle, copying Link's Z and preserving source
animation dispatch through dance-state handoff and screen scrolling.
Both TAS and all standard jobs pass on 5a19caa (52315699979,
52315700070). All prior bits and reference headers verified identical;
totals are 14,685,047 Ages and 146,697 Seasons.

The shared Keese native animation player exposes 42,850 more Ages
payload comparisons (21,425 each counter and parameter). Both TAS
replays pass on eba0a97 (52316758830); the Seasons prefix does not
contain Keese. All previous bits and reference headers retained.
Current totals: 14,727,897 Ages and 146,697 Seasons. Both-ROM targeted
validation now lets enemyStandardUpdate publish initial animation
instead of prematurely calling enemySetAnimation in its reference
constructor.

The shared Zol, Tektite, Water Tektite and Goponga Flower source
animation clocks add 67,466 Ages payloads (33,733 each counter and
parameter). Actual common animation state is independently compared
in both ROMs from allocation through live movement, hit and script
states. Both TAS and all standard jobs pass on cdae0b4 (52319001768,
52319001769). All prior bits and headers retained; 14,795,363 Ages and
146,697 Seasons payloads.

The next nine shared enemy animation clocks (Stalfos, Arrow Moblin,
Rope, Leever, Hardhat Beetle, Spiked Beetle, Whisp, Sword Enemy, Octorok)
add 129,150 Ages payload comparisons, 64,575 each counter and parameter.
Native direction-change restart ownership was corrected for Rope and
Octorok; both ROM fixtures exercise the actual direction transitions.
Both TAS and all standard jobs pass on cc4c6c4 (52322004610, 52322004668).
Identical reference headers and all prior bits verified independently;
totals are 14,924,513 Ages and 146,697 Seasons.

Wizzrobe, Spiny Beetle parent, Bubble and Candle publish their actual
native animation clock and parameter. Both TAS and all standard jobs
passed on 99a46e6 (52323817334, 52323817360). Ages adds 42,208
payload comparisons (21,104 each); all previous bits and reference headers
verified, totals 14,966,721 Ages and 146,697 Seasons.

Stalfos, Tektite and Arrow Moblin actual native speed and the Rope
variant-specific state, angle, direction, speed, counters, Z and stun
registers add 118,127 Ages payload comparisons. Link's real enabled
allocation, clear, summon and warp lifecycle adds 255,671 Ages and
3,801 Seasons observations. Both TAS jobs pass on 29585fc (52325865677).
The extended D6 falling-Rope fixture now seeds and advances the actual
native camera independently: its original missing hCameraY accounted
for the initial Z mismatch; neither the actor nor comparison is weakened.
All standard jobs pass on e24919f (52327125465, validation-only edit).
All previous mask bits and reference headers retained; 15,340,519 Ages
and 150,498 Seasons payload comparisons.

Ordinary grounded item-lock movement now publishes the actual input
angle and native speed reset, adding 7,944 Ages comparisons (3,972 each).
Both-ROM Bomb lift and Shovel fixtures exercise the live lock path.
Both TAS and all standard jobs pass on ca09d0b (52328093774, 52328093761).
Identical reference headers and all prior bits verified; totals 15,348,463
Ages and 150,498 Seasons.

Side-view and surface swim movement use the actual shared motion
registers. Grounded side-view movement now resets native speed when
its position update is blocked. Both-ROM traversal and swimming
fixtures verify the source registers. Both TAS jobs and all standard jobs
pass on 90bdfa5 (52329321439, 52329321483); +11,014 Ages comparisons,
5,507 each angle and speed. Identical headers and previous bits;
15,359,477 Ages and 150,498 Seasons payload comparisons.

The physical ITEM_BOMB now publishes its real subtype, state, fixed XYZ,
visibility, fuse/explosion clock and thrown speed. Holding copies the current
post-Link animation frame, and throwing uses the last published physical
position before the late carry copy is disabled. Airborne top-down Link motion
publishes the live angle/speed. Both-ROM lift, turn-and-throw and movement
fixtures; both TAS jobs and all 20 standard jobs passed on 12a149f
(52332826027, 52332826018). Identical headers and all prior bits verified;
+63,141 Ages payload comparisons, totals 15,422,618 Ages and 150,498 Seasons.

The physical spinner arrow INTERAC $7d:$02 publishes the live followed
angle, initialization state, full XY, animation clock/parameter and its
native visibility byte. Native scroll culling clears the entire visible byte
while the outgoing actor remains allocated. Both-ROM actual arrow and scroll
fixtures: both TAS jobs pass on 78a35af (52336450953), all standard jobs pass
on the fixture-only correction d0a304b (52337209916). Identical headers
and all prior bits verified; +59,080 Ages payload comparisons, total
15,481,698 Ages and 150,498 Seasons.

INTERAC $16 stationary minecart publishes its actual bound native
registers: enabled/identity, state/boarding counter, direction/angle,
full XYZ, visibility flags and static animation clock/parameter. Both-ROM
allocation and actual boarding protection fixtures compare the live capture.
Both TAS and all standard jobs pass on 88170b3 (52338285571, 52338285681).
Identical headers and all prior bits verified; +81,116 Ages payload
comparisons (5,794 each of 14 fields), totals 15,562,814 Ages and
150,498 Seasons.

King Moblin boss and minion bomb PART $3f/$47 now publish physical
identity, state, angle/speed, full XYZ, visibility flags and animation;
the large bomb also publishes its fuse/flash clocks. The reserved bracelet
ITEM state-zero visit copies its actual angle once to the related PART.
Ages original-ROM bomb motion and release/bounce fixtures prove the real
two-owner handoff. Both TAS and all standard jobs pass on 3908d5e
(52341110432, 52341110358). Identical headers and all prior bits verified;
+107,846 Ages payload comparisons, total 15,670,660 Ages and 150,498 Seasons.

The common floating image and Ages time portals publish actual frame
countdown/parameter; portal allocation sets enabled before state zero,
retains the placed always-update flag and clears the retiring slot.
Both-ROM floating-image fixtures and Ages original portal watchdog,
preload and animation fixtures verify the live physical fields. Both
TAS and all standard jobs pass on aab2fb8 (52344329484, 52344329469).
Identical reference headers and all prior bits verified; +111,697 Ages
payload comparisons, totals 15,782,357 Ages and 150,498 Seasons.

The source normal Link palette and disabled-object return gates retain
previously published physical angle and speed. Both-ROM real motion and
palette-freeze fixtures verify the registers before, during and after
the freeze. Both TAS and all standard jobs pass on 29f00f9
(52345512636, 52345512641). Identical header and prior bits verified;
+366 Ages comparisons (183 each), totals 15,782,723 Ages and 150,498 Seasons.

The native text admission gate retains the preceding actual Link motion
while text is active, adding 1,705 angle and speed comparisons each in
Ages and 100 each in Seasons. The physical minecart collision ITEM $1d
adds 4,434 Ages comparisons each for enabled, subtype, state, full XYZ,
visibility, health and hit signal. Both-ROM text and cart fixtures verify
real native input, birth and separate item-slot visits. Both TAS and all
standard jobs green on 3d18e28 (52346375045, 52346375130); identical
headers and all prior bits verified. Totals 15,826,039 Ages and 150,698
Seasons (+43,316 and +200).

The common ordinary statue pupil INTERAC $e2:$02 adds 17,236 Ages
comparisons each for actual enabled lifecycle, visibility byte, static
animation countdown and parameter. Both-ROM allocation, state-zero
graphics, draw rejection and scroll retirement fixtures verify the owner.
Both TAS jobs pass on cbac3a2 (52347217111); all standard jobs pass
on the fixture-only correction 1d1d34e (52348049912). Identical header
and all prior bits verified; +68,944 Ages, total 15,894,983 Ages and
150,698 Seasons.

The sword parent and physical child now expose actual subtype/button/
charge registers and birth direction/angle/visibility. Real both-ROM
contact, restart, return-to-held poke, charge and forced-spin fixtures
verify that the contact remains on the physical child until the native
terminal visit; the forced fixture establishes prior real motion.
Both TAS and all standard jobs pass on f8c4fe1 (52349704831, 52349704455).
Identical header and prior bits verified; +44,759 Ages comparisons,
totals 15,939,742 Ages and 150,698 Seasons.

The common dungeon interpreter and blue energy bead now expose live
physical registers, including the first admitted bead graphics visit,
visibility and direction. Both-ROM bead allocation, delay, flight and
retirement fixtures and original dungeon script fixtures pass. Both TAS
and all standard jobs pass on f724743 (52352202728, 52352202578).
Identical headers and all prior bits verified; +155,081 Ages comparisons,
totals 16,094,823 Ages and 150,698 Seasons.

The Ages colored cube flame INTERAC $1a publishes allocation, state,
position, native visibility flags and animation clocks. Its actual room
parser and isolated source-handler fixtures cover pending position,
initialization, palette changes, hidden and resumed animation. Both TAS
and all standard jobs pass on 0d37d63 (52353472562, 52353472656).
Identical headers and all prior bits verified; +45,500 Ages comparisons,
totals 16,140,323 Ages and 150,698 Seasons.

The shared dungeon door controller now binds its native enabled byte
at allocation, preserves outgoing $02 until the scheduled deletion and
clears the physical slot on retirement. Both-ROM layout/door lifecycle
and Ages actual scroll fixtures verify these registers. Both TAS and
all standard jobs pass on 4c13dc9 (52354892636, 52354893267).
Identical headers and all prior bits verified; +43,784 Ages comparisons,
totals 16,184,107 Ages and 150,698 Seasons.

The Ages Palace possession and rescue actors publish actual physical
identity, state, XYZ, Ambi/ghost countdown, ghost motion and guard index.
Ambi's counter1 retains the real interpreter wait clock or explicit
turning countdown depending on native state. Both native Palace
fixtures (actual slot order) and both TAS/all standard jobs pass on
1c82081 (52356692405, 52356692424). Identical header and prior bits
verified; +67,343 Ages comparisons, totals 16,251,450 Ages and 150,698
Seasons.

The shared Pegasus dust ITEM $1a publishes its native visibility byte;
the shared Moldorm ENEMY $4f publishes spawner identity/state, actual
head turn/animation and tail link/displacement-buffer clocks. Both-ROM
scroll/actor fixtures and Ages dust source fixtures pass, both TAS and
all standard jobs green on 320a347 (52357599639, 52357599685). Identical
headers and prior bits verified; +158,880 Ages field comparisons,
totals 16,410,330 Ages and 150,698 Seasons.

The shared ENEMY item-drop producer $59 now binds the actual parser
placement index in enabled, preserves low-bit scroll lifecycle and
clears the physical page on retirement. Both-ROM counted/uncounted
source fixtures and Ages native $fa/multiple placement indices and
full PART pool retry fixtures pass. Both TAS and all standard jobs
green on fe7e10e (52358534181, 52358534149). Identical headers and
prior bits verified; +81,723 Ages field comparisons, totals 16,492,053
Ages and 150,698 Seasons.

The common Bracelet and Bomb parent item allocation priority now
matches at all observed physical slots. Both-ROM held-input,
wall/lift/throw and Bomb fixtures plus Ages lever-state fixtures prove
actual parent state/button publication. TAS requires subtype identity
before admitting those additional payload comparisons. Both TAS and
all standard jobs pass on 07e2079 (52359533333, 52359533565).
Identical headers and prior bits verified; +9,531 Ages comparisons,
totals 16,501,584 Ages and 150,698 Seasons.

The source-cleared parent subtype is now published for the common
Bracelet/Bomb/Shovel/Satchel/Slingshot/Hook handlers. Actual enabled,
state and Bracelet button registers can be strictly compared once the
identity is complete. Both-ROM and Ages-native item fixtures, both TAS
and all standard jobs pass on 4cce49a (52360514249, 52360514453).
Identical headers and prior bits verified; +34,935 Ages comparisons,
totals 16,536,519 Ages and 150,698 Seasons.

The common Link adjacent-wall register ($33) is published only on
actual movement/known no-write dispatches. Ages Black Tower layout-only
doorway clearing now preserves collision RAM, as the original handler
does. Both-ROM wall-probe fixtures and the Ages doorway source fixture
pass; both TAS and all standard jobs green on 6e46d85 (52362655357,
52362655341). Identical headers and every prior bit verified; +130,999
Ages and +409 Seasons comparisons, totals 16,667,518 and 151,107.

The shared side-view and swimming handlers now compare the actual
adjacent-wall register, including the side-view refresh after vertical
movement and before horizontal movement. Both TAS jobs passed on 108cf3b
(52363693028); both-ROM movement fixtures and all standard jobs passed
after a validation-only compilation fix on 4df98dc (52364253846).
Identical headers and every prior bit verified; +5,678 Ages comparisons,
totals 16,673,196 Ages and 151,107 Seasons.

The shared Link handler retains its known actual wall probe through
source front-object/tile carry returns and instrument early returns,
independently of planar motion. Both-ROM chest and Flute fixtures,
both TAS and all standard jobs pass on c723184 (52365165185,
52365165212). Identical headers and every prior bit verified; +15,345
Ages and +213 Seasons comparisons, totals 16,688,541 and 151,320.

The common sword parent publishes actual allocation priority, animation
countdown and parameter from its native imported cursor. The child
consumes the bit6 tile marker in the actual post-object visit. Both-ROM
normal, charge, forced-spin and Double-Edged combat fixtures pass;
both TAS and all standard jobs green on 675f357 (52367051593,
52367051577). Identical headers and every prior bit verified; +21,825
Ages comparisons, totals 16,710,366 Ages and 151,320 Seasons.

The common Link body visibility byte is published on actual state00,
normal ground, top-down swimming/diving and side-swimming entry writes.
INTERAC$7e writes $82 immediately on portal contact before Link adopts
state08. Both-ROM body and portal contact fixtures, both TAS and all
standard jobs pass on c598ca7 (52368928247, 52368928327).
Identical headers and every prior bit verified; +118,149 Ages and
+309 Seasons comparisons, totals 16,828,515 and 151,629.

The common Link visibility register retains its known actual value
across palette/text/disabled, front-object/tile and instrument returns
and state08 control; state08 exit sets only visible bit7. Both TAS jobs
pass on befadab (52370690817); both-ROM fixtures and all standard jobs
pass after the original Flute fixture seed correction on 7afe034
(52371611745), with identical production code. Identical headers and
every prior bit verified; +34,895 Ages and +313 Seasons comparisons,
totals 16,863,410 and 151,942.

The native late rider post copies the animal visibility byte masked by
$83, or clears terrain bit6 on the known Link byte for minecart/raft.
Raft's tail writes $c3 to D1, not D0. Both-ROM source fixtures and
real minecart track/raft visits, both TAS and all standard jobs pass
on ad69140 (52373353329, 52373353576). Identical headers and every
prior coverage bit verified; +5,966 Ages comparisons, totals
16,869,376 Ages and 151,942 Seasons.

Normal top-down airborne visits retain Link's previously published
physical visibility register until a native writer supersedes it.
Both-ROM dive-to-Feather fixtures compare actual c3 through the jump.
Both TAS and all standard jobs pass on fb5c7b3 (52374170607,
52374170627); identical headers and every prior bit verified,
+3,640 Ages comparisons, totals 16,873,016 Ages and 151,942 Seasons.

Normal side-view dry, airborne, ladder and active swimming movement
retains the actual prior physical visibility byte; swim state1 writes
its own c1. Both-ROM shared side-view fixtures compare actual bytes.
Both TAS and all standard jobs pass on 7ebc12a (52375029280,
52375029274); identical headers and every prior bit verified,
+1,417 Ages comparisons, totals 16,874,433 Ages and 151,942 Seasons.

Top-down locked swimming entry retains the actual previous visibility
byte; landing into water dispatches swimming before the normal c1
write. Both-ROM dive-to-Feather and water reentry fixtures pass.
Both TAS and all standard jobs pass on f675e3a (52375834924,
52375834890); identical headers and every prior bit verified,
+328 Ages comparisons, totals 16,874,761 Ages and 151,942 Seasons.

Placed Keese, Stalfos and the shared arrow Moblin family publish the
real enabled byte with the killable placement index. Common outgoing
marking preserves the index; deletion clears the physical byte and
ownership before reuse. Both-ROM original parser and Stalfos dispatch
fixtures, both TAS and all standard jobs pass on 84c2cb0 (52376688142,
52376688161); identical headers and every prior bit verified,
+45,359 Ages comparisons, totals 16,920,120 Ages and 151,942 Seasons.

Extend actual room-placed enabled registers to Tektite, Water Tektite,
Goponga Flower, Rope, Octorok, Peahat, Wizzrobe, Whisp and Arm Mimic.
Both-ROM actual parser, scroll/deletion and live common enemy visits,
both TAS and all standard jobs pass on bd82e41 (52377528697,
52377528663); identical headers and every prior bit verified,
+59,059 Ages comparisons, totals 16,979,179 Ages and 151,942 Seasons.

Placed Zol/Gel publish actual enabled; red Zol splitting transfers
the whole actual parent byte into each admitted Gel before retiring
the parent. Both-ROM actual parser/split fixtures, both TAS and all
standard jobs pass on 95c2066 (52378312092, 52378312103);
identical headers and every prior bit verified, +17,222 Ages comparisons,
totals 16,996,401 Ages and 151,942 Seasons.

Moldorm spawners publish the actual placed enabled byte, copy that
byte only to the dynamic head, and leave the counted tails with the
source allocator's $01. Both-ROM original parser and physical
spawner/head/tail visits, both TAS and all standard jobs pass on
b419f02 (52379257351, 52379257387); identical headers and every prior
bit verified, +16,352 Ages comparisons, totals 17,012,753 Ages and
151,942 Seasons.

Compare the actual bound native enabled byte of the reviewed Goron,
Elder, gallery NPC and Troy interaction handlers, including their
source allocation and retirement. Original Goron punch and Elder
admission fixtures, both TAS and all standard jobs pass on 4768876
(52380022808, 52380022798); identical headers and every prior bit
verified, +26,384 Ages comparisons, totals 17,039,137 Ages and
151,942 Seasons.

Common ground-button PART allocations publish their actual enabled
byte, retain the original outgoing-room deletion marker, and clear
ownership on one-shot deletion and physical slot reuse. Original
Ages button and Seasons Green Joy Ring fixtures, both TAS and all
standard jobs pass on 14216b9 (52381076914, 52381076882); identical
headers and every prior bit verified, +9,538 Ages comparisons,
totals 17,048,675 Ages and 151,942 Seasons.

Source-owned owl statue, lightable torch, dark-room handler and
tree-seed PART slots now compare actual allocation/retirement flags
and the individually proven identity, movement and state fields.
Both-ROM owl, torch and tree-seed source fixtures, both TAS and all
standard jobs pass on 23ce65f (52381822607, 52381822625);
identical headers and every prior bit verified, +97,849 Ages comparisons,
totals 17,146,524 Ages and 151,942 Seasons.

Tokay interaction actors publish the real bound enabled byte from
allocation through source subid-specific always-update admission,
scroll and deletion, without broadening native dispatch.
Ages Tokay admission and scroll fixtures, both TAS and all standard
jobs pass on aa328bc (52382616266, 52382616284); every prior bit
verified, +27,017 Ages comparisons, totals 17,173,541 Ages and
151,942 Seasons.

Native enemy-death PART identity, state, high XYZ, initialized
visibility and animation timer now compare across the full TAS.
Initial candidate 16d5cb8 uncovered 60 Crow/Ghini height and
coordinate mismatches; 3cbab23 copies original unprojected high XYZ.
Both-ROM Crow/Ghini/Floormaster death and Ages handoff fixtures,
both TAS and all standard jobs pass (52384298681, 52384298475);
every prior bit verified, +19,152 Ages comparisons, totals
17,192,693 Ages and 151,942 Seasons.

Known source enemy deaths now copy the actual enabled low bits into
their allocated death puff; objectReplaceWithID retains those bits
on the replacement item drop before the first admitted visit.
Both-ROM Floormaster and Ages Moblin handoff fixtures; both TAS and
all standard jobs pass on e063703 (52385105741, 52385105683;
standard retry after a transient Godot finalizer diagnostic).
Every prior bit verified, +3,948 Ages comparisons, totals
17,196,641 Ages and 151,942 Seasons.

Respawnable bush PART identity/state/counter/hit and actual
enabled allocation, plus reviewed item-drop producer, tile break
and bush drop allocations now compare their real physical bytes.
Both-ROM original producer, breakable and scanner fixtures, both TAS
and all standard jobs pass on e00b3ea (52386722051, 52386721820);
every prior bit verified, +4,962 Ages comparisons, totals
17,201,603 Ages and 151,942 Seasons.

The ordinary Bomb child publishes its actual physical enabled
byte through allocation, pickup, release, explosion and deletion;
the owner-guarded writer cannot clear a successor in a reused page.
Both-ROM Bomb lifecycle and dynamic-slot regressions, both TAS and
all standard jobs pass on 2566ad9 (52388085673, 52388085662);
every prior bit verified, +6,504 Ages comparisons, totals
17,208,107 Ages and 151,942 Seasons.

Enemy sword, arrow, rock, Moblin boomerang and Wizzrobe
PART allocations expose actual physical enabled bytes; rock
identity/state/position/counter/angle/visibility/contact and arrow
initialized animation are now compared. Both-ROM original projectile
fixtures, both TAS and all standard jobs pass on 21ff6ab (52390071003,
52390071103); every prior bit verified, +27,683 Ages comparisons,
totals 17,235,790 Ages and 151,942 Seasons.

Normal Link's actual retained D002/D003/D005 identity/substate fields
now compare in the represented state01 handler. Actual landing,
companion ID transition, and room-pack reload boundaries correct
the exposed substate differences. Both-ROM original handler fixtures,
both TAS and all standard jobs pass on 915512e (52393038442,
52393038568); every previous bit verified, +524,985 Ages and +1,896
Seasons, totals 17,760,775 Ages and 153,838 Seasons.

The next schema explicitly appends signed native speed_z ($14-$15).
The reviewed 915512e masks have been migrated using append_coverage_fields:
both headers retain the exact prior identity, schema and physical addresses,
apart from the appended field; every decompressed coverage row is
byte-for-byte identical. The new bit is unset until independently
verified by a zero-mismatch capture. Prior per-field floors remain
unchanged (16,908,672 Ages / 408,000 Seasons occupancy observations,
17,760,775 / 153,838 payload comparisons).

Verified signed vertical speed for actual thrown Bomb child and
bouncing/grounded ItemDrop owners on 61cea56 (52393778096,
52393778402): both TAS and all standard jobs green, every prior
bit retained. +9,041 Ages payload fields, totals 17,769,816 Ages /
153,838 Seasons (no newly comparable speedZ owner was reached by
the current Seasons prefix).

The next schema explicitly appends collision_radius_y ($26)
and collision_radius_x ($27). Both reviewed 61cea56 masks were
migrated with append_coverage_fields; exact identity and all previous
decompressed row bytes are unchanged, with the two new bits unset.
The scope begins with live initialized Keese, Ghini and Arrow Moblin
contact radii, plus the actual source arrow PART contact rectangle.
Link's represented airborne and ledge velocity owners additionally
extend the already-reviewed speed_z field.

Verified live collision radii and additional Link velocity on
e66c14c (52395601008, 52395599713). The one native arrow allocation
update exposed early initialization of both radius bytes; the shared
projectile lifecycle now publishes properties on its first admitted
dispatch. Both-ROM allocation/flight and airborne/ledge fixtures,
both TAS and all standard jobs green, every prior bit retained.
+83,375 Ages comparisons, totals 17,853,191 Ages / 153,838 Seasons.

The next schema appends collision_type ($24) and collision_mode ($25),
using the remaining two bits of the existing uint32 coverage row.
Both exact reviewed e66c14c masks were migrated with
append_coverage_fields; headers retain identity and address order with
only the appended field names, all decompressed coverage rows are
byte-for-byte identical, and new bits are unset. Actual sword,
punch, Shooter and Octogon collision types, plus the source-proven
enemy collision modes, now provide strict candidate observations.

Verified collision identity and live collision modes on 28be017
(TAS 52400082776) and the fixture-only follow-up f62f40a
(standard 52400786471). Source sword collision mode/latch fixes,
Octogon state-zero health and the seed's body/shell contact admission
are independently validated. +90,281 Ages comparisons, totals
17,943,472 Ages / 153,838 Seasons. Both full supported horizons pass,
all standard jobs pass, and every prior physical mask bit is retained.

This schema appends the raw damage byte ($28), widening each independent
physical address mask from uint32 to uint64. Both verified 28be017 masks
were migrated offline with append_coverage_fields. The headers differ only
in schema number and appended field name; each of the 16,908,672 Ages and
408,000 Seasons physical occupancy observations (including every payload bit)
retains its numeric mask, and the new high bit is unset. The exact replay
horizons, identities, address order and payload counts are unchanged.
The new comparisons come from actual live weapon and enemy damage inputs.

Verified the widened mask and raw damage fields on b27cf5e
(TAS 52401623095, standard 52401623121): +36,165 Ages payload
comparisons, totals 17,979,637 Ages / 153,838 Seasons, both exact
horizons zero compared mismatches and all standard jobs green.
Every previous physical bit is retained.

This schema appends related_obj1 ($16–17) and related_obj2 ($18–19).
Both exact reviewed b27cf5e masks were migrated with
append_coverage_fields; headers retain identity and address order with
only these two appended names. All decompressed row bytes are
byte-for-byte identical and new high bits are unset. Actual live related
page addresses come from original sword, punch and Shooter allocations,
Moldorm tail parent slots, and Ages Candle explosion allocation.

Verified actual related-object addresses on 8551601
(TAS 52402519855, standard 52402519880): +26,770 Ages
payload comparisons, totals 18,006,407 Ages / 153,838 Seasons.
Both exact original-ROM replays and all standard jobs pass; every prior
bit was independently verified and retained. The next batch exposes the
live Octogon body/shell state, counters, motion, animation parameter,
damage and related slot from its actual state machine and allocation.

Verified Octogon body/shell live fields on ed11d21 (TAS
52403192177, standard 52403192204): +31,392 Ages comparisons,
totals 18,037,799 Ages / 153,838 Seasons, both exact horizons
and every standard job green. Every prior bit retained. The next
batch publishes actual shared Link state-zero contact radii and compares
the original fixed page after live initialization.

Verified actual Link state-zero collision radii on b5a7bbe
(TAS 52403844084, standard 52403844058): +341,128 Ages and
+1,264 Seasons payload comparisons; totals 18,378,927 Ages /
155,102 Seasons. Both exact replay horizons and every standard job
green, all prior bits independently verified and retained.
The next batch compares the actual Link pending damage register at $25,
the same physical byte as ENEMY/PART collisionMode; no duplicated bit
or expanded schema for the alias.

Verified actual Link pending damage byte $25 on b343c29 (TAS
52404904319, standard 52404904221): +255,671 Ages and +3,801
Seasons comparisons, totals 18,634,598 Ages / 158,903 Seasons.
Both exact original-ROM replays and all standard jobs pass, all prior
bits retained. The next batch records a real item-drop carrier address
as written by collisionEffect24 and the attached state3 cached item ID.

Verified item-drop carrier addresses and cached ID on e1813ea
(TAS 52405778345, standard 52405778308). Neither published replay in
the supported prefix reaches the attached item-drop path; both masks
are byte-for-byte identical to the prior reviewed floors. Targeted
both-ROM collisionEffect24 and first state3 dispatch fixtures prove the
new live fields without claiming extra TAS observations.

This schema appends animation_pointer ($22–23), the complete ROM-bank
animation cursor. Both actual reviewed e1813ea masks were migrated with
append_coverage_fields; headers retain identity/address order and all
decompressed row bytes are identical, with the new high bit unset.
The first actual producer is LinkNativeAnimationDatabase's live $d022/23
register, not an inferred pointer from the rendered graphic.

Verified the live Link animation pointer ($22–23) on ac96765
(TAS 52406504094, standard 52406504112): +255,671 Ages and
+3,801 Seasons payload comparisons; totals 18,890,269 Ages /
162,704 Seasons, both exact horizons and all standard jobs green.
Every prior bit independently verified and retained.
Verified the common enemy raw collision identity and enable bit ($24)
on 9feb73d (TAS 52408660964, standard 52408661009): +35,116 Ages,
no extra Seasons observations; totals 18,925,385 and 162,704 respectively.
The native collision enable flag remains separate from the draw-culling
visibility flag; both actual reviewed masks retain every prior bit.
Verified the actual Keese animation source cursor ($22–23) on 680aafa
(TAS 52410040977, standard 52410040979): +21,359 Ages comparisons,
no extra Seasons observations; totals 18,946,744 and 162,704 respectively.
Both actual reviewed masks retain every prior bit. Source-derived cursor
tables are the only added import assets, verified in both games.
Verified shared projectile speed, signed vertical velocity and live
Part collision identity/enable ($10, $14–15, $24) on d8f5676
(TAS 52410668690, standard 52410668698): +12,690 Ages fields,
no new Seasons observations; totals 18,959,434 and 162,704 respectively.
Both actual reviewed masks preserve every previous bit. Verified Octorok parent movement speed and contact properties on
bbb562b (TAS 52412141922, standard 52412141972): +56,511 Ages,
total 19,015,945 Ages and 162,704 Seasons, no prior coverage loss.
This schema appends var31, var32, var34–37 ($31–32, $34–37);
both actual reviewed bbb562b masks were migrated with append_coverage_fields,
header identity preserved and every decompressed row byte identical
(new high bits unset). The first producer exposes the six remaining actual
ITEM_DUST cloud registers, completing its two live four-byte records
without duplicating previously covered var30 and var33.
Verified all eight live Pegasus cloud registers on ca43e47
(TAS 52412854044, standard 52412854061): +376,902 Ages fields,
total 19,392,847 Ages and 162,704 Seasons, no prior coverage loss.
Verified raw collision properties of shared Zol, Tektite, Water Tektite
and Goponga Flower handlers on adaa819 (TAS 52414480491, standard
52414480512): +167,960 Ages fields, total 19,560,807 Ages and
162,704 Seasons, no prior coverage loss.
This schema appends live OAM flags ($1c) and tile-index base ($1d);
both actual reviewed adaa819 masks were migrated with append_coverage_fields,
header identity preserved and every decompressed row byte identical
(new high bits unset). The first producer exposes the actual live ITEM_DUST
rendering flags and tile base; no inferred backup-flag alias.
Verified live Pegasus dust OAM flags/tile base on a74558b
(TAS 52415764375, standard 52415764429): +125,634 Ages fields,
total 19,686,441 Ages and 162,704 Seasons, no prior coverage loss.
This schema appends $3d (var3d), the retained enemy initialization RNG
or live scent-attraction byte, not the stale diagnostic seed. Both reviewed
a74558b masks migrated losslessly with append_coverage_fields; headers
retain identity/order, row bytes identical and new high bit unset.
Actual owners scope the field to item-drop producers and Octorok/archer
scent handling. Octorok also publishes its actual decision mask ($32).
Verified these scoped live registers on 666bee4 (TAS 52417151893,
standard 52417151858): +113,811 Ages fields, total 19,800,252
Ages and 162,704 Seasons, no prior coverage loss.
Verified actual Zol/Tektite vertical velocity and the Tektite gravity/
minimum waiting threshold on 71b9c50 (TAS 52418537728, standard
52418537623): +61,508 Ages fields, total 19,861,760 Ages and
162,704 Seasons, no prior coverage loss. Native landing clamps height
while retaining the impact velocity; the shared motion helper now does so.
Verified actual retained initialization RNG in seven shared source
handlers on f74a962 (TAS 52419232862, standard 52419232584):
+55,137 Ages fields, total 19,916,897 Ages and 162,704 Seasons.
Every previous bit retained. The next batch imports the actual Pegasus
dust ITEM source animation cursor, comparing the live $22–23 word;
independent before/after importer verification retained every previous
asset except the two manifest additions for the two new cursor tables.
Verified the actual Pegasus dust item animation cursor on 1f41b3a
(TAS 52483436260, standard 52483436265): +62,817 Ages fields,
19,979,714 Ages and 162,704 Seasons, no prior coverage loss.
The next batch exposes the actual signed enemy velocity registers of
Stalfos, arrow Moblins and Ghini (including retained stun registers).
Verified on ffec7c3 (TAS 52485176906, standard 52485176985) after
correcting the active Gale controller ownership of the actual speedZ:
+26,491 Ages fields, total 20,006,205 Ages and 162,704 Seasons;
all 33 previous Stalfos velocity differences eliminated, no coverage loss.
The next batch publishes source-owned Link collision type writes ($24),
separately from composite collision admission.
Verified in 6a6e13c (TAS 52486879881, standard 52486879904):
+138,856 Ages and +456 Seasons fields, total 20,145,061 and
163,160 respectively. All prior bits (including the first raw
collision candidate) retained, no mismatches.
The next batch exposes the imported actual Link OAM tile base and
post-Link native invincibility palette flags ($1d/$1c).
Verified on 1702c5b (TAS 52487740667, standard 52487740660):
+407,150 Ages and +1,341 Seasons fields, total 20,552,211 and
164,501, all prior bits retained and zero mismatches.
The next batch exposes the actual Graceful Goron active dance
substate, countdown, fixed height and signed vertical velocity.
Verified on 7c55437 (TAS 52489409250, standard 52489409460):
+25,168 Ages fields, total 20,577,379 Ages and 164,501 Seasons,
all 488 countdown mismatches resolved by the source interpreter owner.
No prior coverage loss. Next batch binds the actual deferred NPC
allocation byte and Bird script SET/RES of the always-update bit.
Verified on f2b2136 (TAS 52490188540, standard 52490188532):
+29,940 Ages fields, total 20,607,319 Ages and 164,501 Seasons,
all prior bits retained and zero mismatches.
Append the independent Link OAM flags backup ($1b) to the strict
schema, migrating exact reviewed masks from 45 to 46 bits with
identical row bytes and the new high bit unset.
Verified on d71eff7 (TAS 52491175507, standard 52491175465):
+170,564 Ages and +632 Seasons fields, total 20,777,883 and
165,133 respectively. Every prior bit retained, zero mismatches.
Next batch exposes existing Seasons troupe native allocation and
script-owned substate/countdown, position and animation clocks.
Verified on dfcb951 (TAS 52493008126) and e97fe61
(standard 52493881102, fixture-only unsigned coordinate assertion):
+115,902 Seasons fields, total 20,777,883 Ages and 281,035 Seasons.
All 149 fractional-X differences resolved by retaining the source
shaking-origin alias in xl; every prior bit retained.
Next batch compares actual Stalfos and Peahat collision geometry,
raw type/mode, and the Peahat source damage byte.
Verified on ba80653 (TAS 52494648145, standard 52494648657):
+92,662 Ages fields, total 20,870,545 Ages and 281,035 Seasons.
All prior bits retained, zero mismatches.
Next batch exposes the actual script-initialized Goron dance hall
body radii and Graceful Goron state1 script counter1.
Verified on 6a7a5fa (TAS 52495428817, standard 52495428881):
+122,687 Ages fields, total 20,993,232 Ages and 281,035 Seasons.
All prior bits retained, zero mismatches.
Next batch compares the existing Seasons imprisonment actor
allocation, native handler/substate, counters, position and animation.
Verified on 46ff3fa (TAS 52497168307, standard 52497168326):
+77,098 Seasons fields, total 20,993,232 Ages and 358,133 Seasons.
All 587 position/height differences fixed with source high-byte
coordinate writes, actual hidden allocation and native height clock.
Every prior bit retained. Next batch compares shared active Link
swimming and flipper stroke counter1 and the flipper state $35.
Verified on a275d7d (TAS 52497996037, standard 52497996017):
+6,035 Ages fields, total 20,999,267 Ages and 358,133 Seasons.
All prior bits retained, zero mismatches.
Append actual $11 target speed, $12 phase, and $13 interval to
the strict schema; exact reviewed masks migrated losslessly from
46 to 49 bits with unchanged rows and new fields unset. Compare
the actual active top-down and side-view Flippers convergence owners.
Verified on 0e9d666 (TAS 52498918503, standard 52498918524):
+9,348 Ages fields, total 21,008,615 Ages and 358,133 Seasons.
Every prior bit retained, zero mismatches.
Verified on a2b6cc5 (TAS 52500460065, standard 52500459998):
+28,764 Ages fields, total 21,037,379 Ages and 358,133 Seasons.
Actual placed and temporary portal collision radii, every prior bit retained.
Verified on 4a23736 (TAS 52501184204, standard 52501184169):
+207,710 Ages and +610 Seasons fields, total 21,245,089 / 358,743.
Actual admitted ground velocity target, terrain mode and active convergence, every prior bit retained.
Verified on 8c74bf9 (TAS 52502246316, standard 52502246166):
+43,146 Ages fields, total 21,288,235 Ages and 358,743 Seasons.
Actual portal OAM flags, backup and native animation pointers, every prior bit retained.
Verified on 86fb7a4 (TAS 52503017521, standard 52503017525):
+38,994 Ages fields, total 21,327,229 Ages and 358,743 Seasons.
Actual ground registers retained through source no-write gates, every prior bit retained.
Verified on 4b411a0 (TAS 52503902633, standard 52503902567):
+121,392 Ages fields, total 21,448,621 Ages and 358,743 Seasons.
Actual instructor and support dancer facing/cooldown, every prior bit retained.
Verified on 06baea7 (TAS 52506022124, standard 52506022069):
+55,450 Ages fields, total 21,504,071 Ages and 358,743 Seasons.
Octorok and five shared enemies actual native animation cursors, every prior bit retained.

Verified replay on 2dfc94c (TAS 52506918530):
+13,704 Ages fields, total 21,517,775 Ages and 358,743 Seasons.
Actual script-published NPC collision radii, every prior bit retained.
Standard source ownership audit required explicit game selection at call sites;
that correction is included with the next candidate.

Verified on 8c68ac1 (TAS 52508970165, standard 52508970288):
+14,655 Ages fields, total 21,532,430 Ages and 358,743 Seasons.
Actual NPC facing cooldown and angle; incoming Tokay state-zero dispatch
now matches the original restricted scroll pass. Every prior bit retained.

Verified on a5b0c18 (TAS 52510120173, standard 52510120180):
+21,160 Ages fields, total 21,553,590 Ages and 358,743 Seasons.
Actual Rope and shared archer native animation cursors, every prior bit retained.

Verified on b7fea5a (TAS 52510982012, standard 52510981948):
+16,900 Ages fields, total 21,570,490 Ages and 358,743 Seasons.
Actual Ghini, Peahat and Wizzrobe native animation cursors, every prior bit retained.

Verified on a29a7cd (TAS 52511691646, standard 52511691641):
+121,392 Ages fields, total 21,691,882 Ages and 358,743 Seasons.
Actual instructor and support dancer raw OAM flags and graphics backup, every prior bit retained.

Verified on 2b97d3a (TAS 52512477925, standard 52512477991):
+60,696 Ages fields, total 21,752,578 Ages and 358,743 Seasons.
Actual instructor/support dancer source animation cursors, every prior bit retained.

Verified on 9cc528e (TAS 52513278417, standard 52513278545):
+52,024 Ages fields, total 21,804,602 Ages and 358,743 Seasons.
Actual retained Link collision radii and OAM flags/backup in state08, every prior bit retained.

Verified on e153321 (TAS 52514078214, standard 52514078249):
+14,075 Ages fields, total 21,818,677 Ages and 358,743 Seasons.
Actual Link state08 wall clear/retention, every prior bit retained.

Verified on 9b69f5c (TAS 52514888660, standard 52514888560):
+88,973 Ages fields, total 21,907,650 Ages and 358,743 Seasons.
Actual Flipper state register and source-retained value, every prior bit retained.

Verified on 80bab86 (TAS 52515636623, standard 52515636665):
+23,513 Ages fields, total 21,931,163 Ages and 358,743 Seasons.
Actual placed and temporary portal visible flags, every prior bit retained.

Verified on 47f5865 (TAS 52516485588, standard 52516485539):
+2,290 Ages fields, total 21,933,453 Ages and 358,743 Seasons.
Actual side-view ground target/terrain and ice convergence, every prior bit retained.

Verified on 99d80b4 (TAS 52517282323, standard fixture-only correction 434409e / 52518885591):
+8,978 Ages fields, total 21,942,431 Ages and 358,743 Seasons.
Actual script-published NPC A-button latch, every prior bit retained.

Verified on bd8171d (TAS 52520572518, standard 52520572573):
+511,342 Ages and +7,602 Seasons fields, total 22,453,773 Ages and 366,345 Seasons.
Actual native Link animation mode and base graphics frame, every prior bit retained.

Verified on 4f8b82e (TAS 52522516566, standard 52522516457):
+207,706 Ages and +1,092 Seasons fields, total 22,661,479 Ages and 367,437 Seasons.
Actual native WALK graphics variant; original dispatch guard and mounted wall-probe fix, every prior bit retained.

Verified on 1dd6bd3 (TAS 52524442737, standard 52524442740):
+3,502 Ages fields, total 22,664,981 Ages and 367,437 Seasons.
Actual native dive/bubble timer and object clear reset, every prior bit retained.

Verified on 108e3f5 (TAS 52525219845, standard 52525219865):
+60,012 Ages fields, total 22,724,993 Ages and 367,437 Seasons.
Actual native Goron dance interaction latch, every prior bit retained.

Verified on a84ee1f (TAS 52526109380, standard 52526109343):
+41,225 Ages fields, total 22,766,218 Ages and 367,437 Seasons.
Actual blue energy bead movement origin/mode and sparkle velocity, every prior bit retained.

Verified on 80e8443 (TAS 52527698542, standard 52527698463):
+16,746 Ages fields, total 22,782,964 Ages and 367,437 Seasons.
Actual live combat stun countdowns and relevant trigger door masks, every prior bit retained.

Verified on 3a893e7 (TAS 52528596470, standard 52528596526):
+17,455 Ages fields, total 22,800,419 Ages and 367,437 Seasons.
Actual terminal sparkle animation cursors, every prior bit retained.

Verified on dc4d35c (TAS 52529388274, standard 52529388256):
+12,968 Ages fields, total 22,813,387 Ages and 367,437 Seasons.
Actual energy bead source animation cursors, every prior bit retained.

Verified on 785672d (TAS 52530259938, standard 52530260018):
+5,488 Ages fields, total 22,818,875 Ages and 367,437 Seasons.
Actual live Link relation to carried Bomb or lifted metatile, every prior bit retained.

Verified on 5abf85e (TAS 52531153317, standard 52531153260):
+1,113 Ages fields, total 22,819,988 Ages and 367,437 Seasons.
Actual live Link relation to held Dimitri, Tokay meat and rooster pickup, every prior bit retained.

Verified on 733a424 (TAS 52532013183, fixture-only standard correction 565ef4b / 52532812837):
+4,913 Ages fields, total 22,824,901 Ages and 367,437 Seasons.
Actual live combat stun for Boomerang Moblin, Lynel, Fire Keese and Iron Mask; every prior bit retained.

Verified on d8f0421 (TAS 52534594760, standard 52534594867):
+21,359 Ages fields, total 22,846,260 Ages and 367,437 Seasons.
Actual Keese seed status, stun and fixed height; distinct ITEM seed and PART flame lifecycles.
Every prior bit retained. The source applicability audit is diagnostic only.

Verified on 4d4e2db (TAS 52535563996, standard 52535564039):
+8,229 Ages fields, total 22,854,489 Ages and 367,437 Seasons.
Actual native Impa reserved and always-update flags, every prior bit retained.

Verified on 72e629d (TAS 52536308481, standard 52536308506):
+46,960 Ages and +160 Seasons fields, total 22,901,449 Ages and 367,597 Seasons.
Actual stationary puff, grass, rock and snow identity, lifecycle and animation; every prior bit retained.

Verified on f3339bf (TAS 52537314922, standard 52537314938):
+24,768 Ages fields, total 22,926,217 Ages and 367,597 Seasons.
Actual native tile-change watcher identity, packed tile and flag, and initial tile snapshot.
Every previous comparison retained.

Verified on cf14f56 (TAS 52538067528, fixture-only standard ba407f8 / 52539038680):
+87,051 Ages fields, total 23,013,268 Ages and 367,597 Seasons.
Actual native spinner parent and arrow lifecycle and animation; every prior bit retained.

Verified on 914a368 (TAS 52539749143, standard 52539749160):
+116,686 Ages fields, total 23,129,954 Ages and 367,597 Seasons.
Native essence lifecycle, movement, script phases, pedestal and glow physical relationship.
All previous comparison bits retained.

Verified on fdacb5d (TAS 52541718818, standard 52541718807):
+33,511 Ages fields, total 23,163,465 Ages and 367,597 Seasons.
Actual rescue monkey allocation, visibility, palette, animation and airborne velocity.
All 213 palette mismatches corrected and every previous comparison bit retained.

Verified on 1a30b84 (TAS 52542769905, standard 52542769895):
+78,486 Ages fields, total 23,241,951 Ages and 367,597 Seasons.
Actual lever and connection physical identity, pull registers, collision, animation
and related object addresses. Every prior comparison bit retained.

Verified on fe4ac94 (TAS 52543629567, standard 52543629524):
+78,676 Ages fields, total 23,320,627 Ages and 367,597 Seasons.
Actual shutter collision radii, 39,338 observations per axis. The Smasher
held-enemy pointer is proven in the native pickup fixture, not the TAS route.
Every prior comparison bit retained.

This schema appends $3e (var3e), the source shutter packed tile selector
and shared combat reaction byte. The verified fe4ac94 masks are migrated
losslessly with append_coverage_fields: header identity retained, all
decompressed row bytes unchanged, new high bit unset. Other unrepresented
or irrelevant $3e aliases remain unscored.

Verified on 168443f (TAS 52544697351, standard 52544697490):
+72,341 Ages fields, total 23,392,968 Ages and 367,597 Seasons.
Used $3e packed shutter tile and the actual Keese/Octorok/Blade Trap
combat reaction flags. All previous comparison bits retained.

Verified on b1366e8 (TAS 52545740287, standard 52545740278):
+64,880 Ages fields, total 23,457,848 Ages and 367,597 Seasons.
Actual admitted Mermaid movement impulse and shared combat reaction flags
for Rope, Ghini, archers, Stalfos, Tektite, Water Tektite and Peahat.
All previous comparison bits retained.

Verified on e8cd7dd (TAS 52548556148, standard 52548556184):
+37,880 Ages fields, total 23,495,728 Ages and 367,597 Seasons.
Actual initial full graphics flags (palette and VRAM bank) for floating images
and statue pupils, pupil lifecycle and admitted side-view Mermaid impulse.
All prior comparison bits retained. Applicability audit separately identifies
1,060,178 further proven inapplicable observations.

Verified on 7626aed (TAS 52549757650, standard 52549757821):
+5,268 Ages fields, total 23,500,996 Ages and 367,597 Seasons.
Actual Tokay cook return-to-start handshake and Big Bang animation gate.
Every prior comparison bit retained.

Verified on e008641 (TAS 52550704478, standard 52550704522):
+33,308 Ages fields, total 23,534,304 Ages and 367,597 Seasons.
Actual remote Maku confetti spawn timer, component speed/acceleration and
map-text era selector, both eras verified in original-ROM fixtures.
Every prior comparison bit retained; unused $3e map scratch excluded only
from the diagnostic applicability target.

Verified on 2befbab (TAS 52551922931, standard 52551922791):
+21,425 Ages fields, total 23,555,729 Ages and 367,597 Seasons.
Keese native visibility/priority and retained room during Link background
scroll (both ROM fixtures). Every previous comparison bit retained.
The diagnostic audit separately excludes 1,058,460 inert producer observations.

Verified on 9932709 (TAS 52552887982, standard 52552888004):
+7,891 Ages fields, total 23,563,620 Ages and 367,597 Seasons.
Actual Rope fall/stun vertical velocity and scent cadence, both-ROM fixtures.
Every prior comparison bit retained. Diagnostic script-pointer alias
classification corrected and inert door fields separated.

Verified on 8f3f796 (TAS 52554103773, standard 52554103596):
+52,577 Ages fields, total 23,616,197 Ages and 367,597 Seasons.
Supporting Gorons' actual imported native script cursor, with call, text
hold and return verified against the original. Every prior bit retained.

Verified on 726b8bf (TAS 52555877859, standard 52555877870):
+33,099 Ages fields, total 23,649,296 Ages and 367,597 Seasons.
Actual ordinary NPC script continuation from original ROM command addresses,
with native registration, dialogue hold and return verified. Every prior bit retained.

Verified on cc7a884 (TAS 52557218203, standard 52557218293):
+7,476 Ages fields, total 23,656,772 Ages and 367,597 Seasons.
Actual held-tile and debris selectors, live supporting Goron return word;
75,584 irrelevant static-animation observations separately classified.
Every prior comparison bit retained.

Verified on d6306ef (TAS 52558237056, standard 52558237030):
+28,956 Ages fields, total 23,685,728 Ages and 367,597 Seasons.
Actual sword child signed damage, arc index and both collision radii, shared
original-ROM sword fixtures. Every prior comparison bit retained.

Verified on d1992e2 (TAS 52559476215, standard 52559476356):
+21,681 Ages fields, total 23,707,409 Ages and 367,597 Seasons.
Actual sword contact XYZ including retained birth fractions and native raised
floor geometry; 194,520 inert energy-bead observations separately classified.
Every prior comparison bit retained. The next schema appends actual $3f
frame priority, with identical existing row bytes and the new bit clear.

Verified on 00f550e (TAS 52560485076, standard 52560485042):
+290,833 Ages and +763 Seasons fields, total 23,998,242 Ages and 368,360 Seasons.
Actual Link and parent animation priority, sword parent source cursor, mode
and base frame. Every prior comparison bit retained. The next schema
appends full $2a sword-contact flags with identical existing row bytes
and the new bit clear.

The longer Seasons diagnostic at the original 170,000 LCD horizon has a
known first gameplay mismatch at native update index 7,191, later HUD and
object-slot differences, and input admission failure at index 65,180.
The initial CI gate stops before the first difference; it does not certify
later gameplay. Extend the horizon only after correcting and verifying
that route. A future source change that improves available field coverage
may raise the floor after reviewing a complete, zero-compared-mismatch
capture. Do not remove bits or shorten a floor simply to make CI pass.

The reviewed sword contact and recoil expansion on 07df077 adds 16,010
Ages payload comparisons: live complete contact flags, charged flash
counter and pending recoil. The source spin lifetime and actual PART
contact flags resolve all 430 discrepancies; both complete replay
horizons have zero compared mismatches and both actual masks retain
every prior bit. Current totals 24,014,252 Ages and 368,360 Seasons
(unchanged). The exact reviewed [TAS run](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52564356320)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52564356209)
both passed. The Seasons mask is unchanged.

The reviewed state08 Link motion expansion on f8c3af3 adds 8,935 Ages
payload comparisons from known preceding planar angle/speed and native
collision type. The original-ROM forced spin, state08 and same-room
gallery contact/no-contact held-sword fixtures all pass. Both reviewed
masks retain every prior bit; zero mismatches at both replay horizons.
Current totals 24,023,187 Ages and 368,360 Seasons (unchanged).
[TAS run](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52565424459)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52565424491)
both succeeded. The Seasons mask is unchanged.

The reviewed lever lifecycle expansion on 739625b adds 5,986 Ages
payload comparisons from the actual native grab, retraction, motion and
sound-latch owners. The original source retraction at zero extension
is checked by the strengthened native fixture on validation-only
522766b. The exact [TAS run](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52566390570)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52567174142)
both succeeded on identical production code. Current totals 24,029,173
Ages and 368,360 Seasons (unchanged); all previous bits retained, both
replay horizons unchanged and no mismatches.

The reviewed ordinary screen scroll expansion on 7c62d9d adds 428,593
Ages and 644 Seasons payload comparisons. Native screen scrolling only
changes logical position; the ordinary Link dispatch and previously
published movement, collision and rendering registers are retained.
Both-ROM actual screen-scroll fixtures check the preceding real
normal-state visit and subsequent native opposite-input visits. Both
actual reviewed masks preserve every previous bit and have zero
mismatches at the same native and display horizons. Current totals
24,457,766 Ages and 369,004 Seasons.
[TAS run](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52567881830)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52567881868)
both succeeded.

The reviewed shared boss-shadow and part-allocation expansion on eac13ae
adds 25,727 Ages payload comparisons, including actual stable parent
relationship, native visibility flags and allocation admission. Original-ROM
shadow and minion bomb fixtures verify the real owner; both complete replay
horizons retain every previous bit and have zero compared mismatches.
Current totals 24,483,493 Ages and 369,004 Seasons (unchanged).
[TAS run](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52568902780)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52568902852)
both succeeded.

The reviewed room-pack motion expansion on 6e5a2dc adds 1,662 Ages
payload comparisons. The source cutscene05 screen reload retains Link's
physical motion registers, independently checked in both-ROM room-pack
fixtures. Both masks preserve every previous bit; exact native/display
horizons and zero compared mismatches are unchanged. Current totals
24,485,155 Ages and 369,004 Seasons.
[TAS run](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52570593277)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52570593361)
both succeeded.

The reviewed source item-get pose expansion on 8a9b725 adds 22,291
Ages payload comparisons: the actual previous movement, collision and
rendering registers survive the ITEM_GET handler and return to normal.
The native swim/dive item-get fixture and independent normal-motion
fixture (validation-only correction 15a4168) verify the real owner.
Both masks retain every previous bit and have zero compared mismatches,
with unchanged native and display horizons. Current totals 24,507,446
Ages and 369,004 Seasons.
[TAS run](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52571552034)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52572423169)
both succeeded on identical production code.

The reviewed Bomb motion and explosion expansion on 30bda9c adds
13,030 Ages payload comparisons: live throw angle, pickup/blast collision
radii, actual explosion collision type and signed damage. Both-ROM
Bomb fixtures verify the actual movement and gameplay geometry owners.
Both masks retain every previous bit and have zero compared mismatches,
with unchanged native and display horizons. Current totals 24,520,476
Ages and 369,004 Seasons.
[TAS run](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52573187427)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52573187536)
both succeeded.

The reviewed enemy sword part expansion on c338c57 adds 19,059 Ages
payload comparisons: the actual blade's stable parent relationship and
live collision radii, independently verified in both-ROM combat fixtures.
The diagnostic applicability audit separately classifies source-relevant
Bomb and blade observations. Both masks retain all previous bits, with
zero compared mismatches and unchanged native/display horizons. Current
totals 24,539,535 Ages and 369,004 Seasons.
[TAS run](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52574168356)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52574168358)
both succeeded.

The reviewed state0b forced movement expansion on f7c1e04 adds 8,393
Ages payload comparisons: the live target/terrain, wall clear and
retained collision and rendering registers. Both-ROM forced-state
fixtures independently exercise the actual source handler. Both masks
retain all previous bits, zero compared mismatches and unchanged native
and display horizons. Current totals 24,547,928 Ages and 369,004 Seasons.
[TAS run](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52575172193)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52575172297)
both succeeded.

The reviewed shared hostile projectile expansion on e2d5a69 adds
4,259 Ages payload comparisons: the actual Octorok rock and arrow
damage and active rock collision radii, independently verified in
both-ROM native fixtures. Source classification includes active
projectile observations, separate from the strict floor. Both masks
retain all previous bits, zero compared mismatches and unchanged
native/display horizons. Current totals 24,552,187 Ages and 369,004 Seasons.
[TAS run](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52576171908)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52576171925)
both succeeded.

The reviewed Moblin boomerang expansion on 570b94f adds 340 Ages
payload comparisons: its genuine bound parent address, actual collision
radii and damage. Both-ROM contact fixtures and the native full
return/catch fixture verify gameplay ownership. Both masks retain all
previous bits, zero compared mismatches, unchanged native/display
horizons. Current totals 24,552,527 Ages and 369,004 Seasons.
[TAS run](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52577050159)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52577050127)
both succeeded.

The reviewed enemy body expansion on f1f2117 adds 92,000 Ages
payload comparisons: actual body damage, collision admission and contact
radii. The native Rope, Leever and SwordEnemy collision flags now use the
same authoritative predicates as gameplay. Shared both-ROM body and Ember
fixtures independently verify the native properties and their lifecycle.
Both masks retain all previous bits, zero compared mismatches and unchanged
native/display horizons. Current totals 24,644,527 Ages and 369,004 Seasons.
[TAS run](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52579913748)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52579913750)
both succeeded.

Reviewed `234bd15` retains actual sword level/base damage in gameplay
across held, forced-spin and ring phases. Both-ROM focused fixtures and
both complete TAS gates passed with identical masks (24,644,527 Ages,
369,004 Seasons), zero compared mismatches, unchanged horizons. The
following explicit schema migration appends $3a to both masks, retaining
all 52 prior bits per physical slot and leaving the new bit unset. Every
uncompressed row was compared byte-for-byte before accepting the migration.
[TAS run](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52580945456)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52580945420)
both succeeded before the schema expansion.

Reviewed `a9f2a9a` verifies the actual sword level/base damage and parent
ring modifier, alongside native enemy blade collision type/mode/damage.
Both-ROM gameplay fixtures verify the real collision and damage handlers.
The schema 53 mask adds 40,884 Ages comparisons, preserves every previously
matched bit, and leaves Seasons unchanged. Current totals 24,685,411 Ages
and 369,004 Seasons, zero compared mismatches, unchanged native/display
horizons. Both [TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52583462089)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52583462035)
green; the strict importer contract remains enabled.

Reviewed `506e6c7` adds 31,828 Ages payload comparisons: live source and
arrival warp substates, actual vertical speed/collapse countdown and
sparkles' two component velocities. Real both-ROM warp and sparkle
fixtures independently verify the owners; WALK applicability is refined
without weakening the strict mask. Both masks preserve every prior bit;
zero compared mismatches; unchanged native/display horizons. Current totals
24,717,239 Ages and 369,004 Seasons. Both [TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52585013271)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52585013112) green.

Reviewed `8eb5d89` adds 6,558 Ages comparisons for actual ledge movement
substate/angle/speed, enemy grab substate and source walking-warp clock
and movement registers. Both ROM fixtures and strict replays passed; every
prior bit retained, zero compared mismatches, unchanged native/display
horizons. Current totals 24,723,797 Ages and 369,004 Seasons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52586092401)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52586092288)
green.

Reviewed `4665a23` adds 73 Ages comparisons for the actual Wallmaster
capture substate in state0c. Both ROM fixtures and both TAS gates pass,
all prior bits retained, zero compared mismatches, unchanged horizons.
Current totals 24,723,870 Ages and 369,004 Seasons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52587398002)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52587398039)
green.

Reviewed `3255988` adds 3,983 Ages comparisons for the actual shadow's
parent identity/lifetime guard. Both ROM fixtures and both TAS gates pass,
all prior bits retained, zero compared mismatches, unchanged horizons.
The diagnostic applicability audit excludes 111,129 unused shadow field
observations without changing strict masks. Current totals 24,727,853 Ages
and 369,004 Seasons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52588585279)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52588585301)
green.

Reviewed `263d678` adds 13,356 Ages comparisons for the actual destination
walking-warp clock, angle and speed during column reveal and movement.
Both ROM fixtures and both TAS gates pass, all prior bits retained, zero
compared mismatches, unchanged horizons. Current totals 24,741,209 Ages
and 369,004 Seasons. [TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52589639102)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52589639089)
green.

Reviewed `b840cf5` adds 28,116 Ages comparisons for the actual wall arrow
shooter allocation, identity, state, aim, position and cooldown. Both ROM
fixtures and both TAS gates pass, all prior bits retained, zero compared
mismatches, unchanged horizons. The diagnostic audit excludes 62,280
unused shooter observations. Current totals 24,769,325 Ages and 369,004
Seasons. [TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52590516264)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52590516357)
green.

Reviewed `c64f070` adds 109,775 Ages comparisons for King Moblin helpers'
actual allocation, parent/bomb relationships, position, state, cooldowns,
vertical motion and animation. Ages native fixtures verify its actual
variant; Seasons $56 has a different identity. Both TAS gates and all
standard validation jobs pass, all prior bits retained, zero compared
mismatches, unchanged horizons. Current totals 24,879,100 Ages and 369,004
Seasons. [TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52591380102)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52591379955)
green.

Reviewed `df37379` adds 45,553 Ages comparisons for companion restriction
physical allocation, boundary, state and mounted-species selector. Ages
native cardinal fixtures verify the actual coordinate clamp and text.
Both TAS gates and all standard validation jobs pass, all prior bits
retained, zero compared mismatches, unchanged horizons. The audit excludes
10,340 unused observations. Current totals 24,924,653 Ages and 369,004
Seasons. [TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52592162624)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52592162649)
green.

Reviewed production `5a58fe8` adds 70,072 actual Ages seed reflector
comparisons (rotation timer, trigger mask, orientation, geometry and
bound child relationship). Standard fixture correction `1affc2d` leaves
unrelated floor-toggle input untouched for the timed reflector; production
and TAS masks are unchanged. Both native TAS gates and all standard jobs
pass, zero compared mismatches, every prior bit retained. Current totals
24,994,725 Ages and 369,004 Seasons, unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52593057129)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52594048832).

Reviewed `d36a17e` verifies shared kill-enemy puff allocation,
high-byte position copy, actual visibility and animation lifecycle.
Both-ROM native fixture and both full TAS gates pass, standard all
20 jobs green; prior bits retained. Adds 6,149 Ages and 5,060 Seasons
comparisons; totals 25,000,874 Ages / 374,064 Seasons, unchanged native
and LCD horizons. Separately excludes 10,681 Ages and 8,800 Seasons
unused observations. [TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52595144887)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52595144858).

Reviewed `1828fc0` verifies actual Seasons music-controller state,
physical lifecycle and retained volume. Original native fixture covers
the threshold, already-started early return and visited-room deletion.
Both TAS gates and all 20 standard jobs green, prior bits retained.
Adds 485 Seasons comparisons, totals 25,000,874 Ages / 374,549 Seasons;
unchanged native/LCD horizons. Separately excludes 5,022 irrelevant
Seasons observations. [TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52596113946)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52596114054).

Reviewed `78527d8` verifies actual Seasons temple explosion scene
latch, position, animation and flicker; native fixture verifies the
second RNG pair on a nonzero initial scene, scene changes and deletion.
Both TAS gates and all 20 standard jobs green, prior bits retained.
Adds 22,800 Seasons comparisons; totals 25,000,874 Ages / 397,349
Seasons, unchanged native/LCD horizons. Separately excludes 57,000
irrelevant Seasons observations. [TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52596868711)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52596868709).

Reviewed `f85ac12` verifies actual Seasons temple-layer coordinates
and visibility/priority. Corrects the real cutscene return to restore
the saved display registers without altering the logical camera.
Both TAS gates and all standard jobs pass after retrying an unrelated
Godot finalizer diagnostic; prior bits retained. Adds 6,864 Seasons
comparisons; totals 25,000,874 Ages / 404,213 Seasons, unchanged native
and LCD horizons. Separately excludes 31,532 inapplicable observations.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52598458546)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52598458516).

Reviewed `1c45871` verifies actual Seasons castle lightning state and
palette latch, countdown, animation/position and draw flags. Both TAS
gates and all 20 standard validation jobs green, prior bits retained.
Adds 3,246 Seasons comparisons; totals 25,000,874 Ages / 407,459 Seasons,
unchanged native/LCD horizons; 8,323 inapplicable observations excluded.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52599875226)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52599875289).
The next schema appends actual var38 (Din animation rate/freeze), with
every prior reviewed row byte identical and the new high bit unset.

Reviewed `a33e70f` verifies actual native Din movement, signed jump
height/velocity, script timers and var38's animation-rate/freeze control.
The independent native fixture covers both source variants, forest
script completion and the floating oscillator. Both TAS gates and
all 20 standard jobs green, prior bits retained. Adds 5,627 Seasons
comparisons; totals 25,000,874 Ages / 413,086 Seasons, unchanged native
and LCD horizons, schema54. [TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52600738192)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52600738156).

Reviewed `0258e14` verifies actual Ages cube-light sensor identity,
tile position, live cube-position latch and state-zero admission. Fixes
all 200 delayed state-zero observations; native ordinary/restricted
fixture proves the real sensor lifecycle. Both TAS gates and all
20 standard jobs green, prior bits retained. Adds 17,874 Ages
comparisons; totals 25,018,748 Ages / 413,086 Seasons, unchanged native
and LCD horizons. Separately excludes 66,300 inapplicable observations.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52602830706)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52602830812).

Reviewed `4184772` verifies actual Ages dungeon signal script identity,
state and conjunction wait counter, plus the crystal event allocation.
Both complete TAS gates and all 20 standard jobs green, every prior
bit retained. Adds 16,773 Ages comparisons; totals 25,035,521 Ages /
413,086 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52603780181)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52603779965).

Reviewed `05c43e8` verifies actual dungeon trigger/orb chest and
tile script identity, initialization, active delay counter and relevant
placement coordinates. Both TAS gates and all 20 standard jobs green,
every prior bit retained. Adds 10,080 Ages comparisons; totals
25,045,601 Ages / 413,086 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52604896205)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52604896282).

Reviewed `9c2879e` verifies actual shared dungeon reward and stair
script allocation, identity, state, placement coordinates and active
wait timer. Both TAS gates and all 20 standard jobs green, every prior
bit retained. Adds 7,523 Ages comparisons; totals 25,053,124 Ages /
413,086 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52605662588)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52605662818).

Reviewed `0fa489a` verifies actual palace rescue actor physical
allocations, speed/angle and native script wait/motion counters through
the nine-message six-guard native fixture. Both TAS gates and all 20
standard jobs green, every prior bit retained. Adds 37,893 Ages
comparisons; totals 25,091,017 Ages / 413,086 Seasons, unchanged native
and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52606459004)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52606458938).

Reviewed `a0588ec` verifies actual King Moblin minion escape speed
and angle through the common native movement publication, source
landing and retirement fixture. Both TAS gates and all 20 standard
jobs green, every prior bit retained. Adds 76 Ages comparisons;
totals 25,091,093 Ages / 413,086 Seasons, unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52607432689)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52607432606).

Reviewed `ca8b790` verifies actual minecart shutter controller
allocation, open/close state, interleaved timer, angle, contact radii and
packed tile position. Both originals' four orientations have native
lifetime/tile fixtures. Both TAS gates and all 20 standard jobs green,
every prior bit retained. Adds 36,263 Ages comparisons; totals
25,127,356 Ages / 413,086 Seasons, unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52608368128)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52608368148).

Reviewed `f9033fa` expands only the independent source applicability
audit for terminal sparkles and item drop producers. It excludes 829,525
additional Ages observations as source-proven inapplicable and identifies
other applicable rendering/height fields. Both mask streams are
byte-for-byte identical to the reviewed floors (25,127,356 Ages /
413,086 Seasons). Both TAS gates and all 20 standard jobs green.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52609332701)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52609332668).

Reviewed `4ebfb36` verifies actual Gale and Wallmaster Link
collision and adjacent-wall registers, and the hand's full visibility
write through source-driven native regression fixtures in both games.
Both TAS gates and all 20 standard jobs green, every prior bit retained.
Adds 1,758 Ages comparisons; totals 25,129,114 Ages / 413,086 Seasons,
unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52610862462)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52610862508).

Reviewed `0fc46c1` verifies actual mounted Link collision and adjacent
walls, including source cart recoil clearing and the raft's grounded
collision write, through both-ROM native vehicle fixtures. Both TAS
gates and all 20 standard jobs green, every prior bit retained. Adds
8,450 Ages comparisons; totals 25,137,564 Ages / 413,086 Seasons,
unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52612015779)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52612015806).

Reviewed `3c473ed` verifies actual retained Link collision during Like
Like capture through both-ROM production combat fixtures. Both TAS
gates and all 20 standard jobs green, every prior bit retained. Adds
89 Ages comparisons; totals 25,137,653 Ages / 413,086 Seasons,
unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52613496086)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52613496013).

Reviewed `dd100e6` verifies actual retained Link collision during falls,
hidden fall and respawn recovery through both-ROM production fixtures.
Both TAS gates and all 20 standard jobs green, every prior bit retained.
Adds 405 Ages comparisons; totals 25,138,058 Ages / 413,086 Seasons,
unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52614972505)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52614972499).

Reviewed `618a14a` verifies actual Link visibility through respawn
including source bit-preserving hide, full recovery reveal and retained
incoming state02 visibility across repeated requests. Both TAS gates
and all 20 standard jobs green, every prior bit retained. Adds 435
Ages comparisons; totals 25,138,493 Ages / 413,086 Seasons,
unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52616831260)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52616831407).

Reviewed `57610d5` verifies actual native recovery adjacent-wall probe
and retained source register through both-ROM respawn fixtures. Both
TAS gates and all 20 standard jobs green, every prior bit retained.
Adds 435 Ages comparisons; totals 25,138,928 Ages / 413,086 Seasons,
unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52617615737)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52617615699).

Reviewed `8f6872f` verifies actual visible fall and respawn OAM palette,
including source damage flashes and backup palette restoration through
both-ROM production fixtures. Both TAS gates and all 20 standard jobs
green, every prior bit retained. Adds 684 Ages comparisons; totals
25,139,612 Ages / 413,086 Seasons, unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52618432317)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52618432330).

Reviewed `0425d89` verifies actual movement angle reset at respawn
coordinate copy and retention during recovery in both-ROM fixtures.
Both TAS gates and all 20 standard jobs green, every prior bit retained.
Adds 236 Ages comparisons; totals 25,139,848 Ages / 413,086 Seasons,
unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52619316077)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52619316063).

Reviewed `a3bbf64` verifies actual Gale capture planar movement
cancellation and retained angle/speed through both-ROM fixtures.
Both TAS gates and all 20 standard jobs green, every prior bit retained.
Adds 1,620 Ages comparisons; totals 25,141,468 Ages / 413,086 Seasons,
unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52620268718)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52620268733).

Reviewed `6dc0af5` verifies actual ledge shadow visibility through
cliff screen scrolling and destination resumption with both-ROM
production fixtures. Both TAS gates and all 20 standard jobs green,
every prior bit retained. Adds 1,191 Ages comparisons; totals
25,142,659 Ages / 413,086 Seasons, unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52621771843)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52621771793).

Reviewed `6dd841e` verifies actual Gale body visibility and initialized
palette separately from the flickering seed, through both-ROM fixtures.
Both TAS gates and all 20 standard jobs green, every prior bit retained.
Adds 2,442 Ages comparisons; totals 25,145,101 Ages / 413,086 Seasons,
unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52622599425)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52622599466).

Reviewed `1801662` verifies actual cliff landing movement and adjacent
wall contact at the source return to normal Link in both-ROM fixtures.
Both TAS gates and all 20 standard jobs green, every prior bit retained.
Adds 84 Ages comparisons; totals 25,145,185 Ages / 413,086 Seasons,
unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52623651850)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52623651858).

Reviewed `5b73c12` verifies actual visible ledge palette and the King
Moblin minion's initialized body, terrain effects and priority. Both TAS
gates green, every prior bit retained. The validation-only `eb23850`
corrects the preinitialized handoff fixture's staged draw bucket;
all 20 standard jobs green, identical production tree.
Adds 8,136 Ages comparisons; totals 25,153,321 Ages / 413,086 Seasons,
unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52624538880)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52625514586).

Reviewed `afab687` verifies actual King Moblin minion animation
continuation cursors from the same imported rendered frame definitions.
Only the additive 16-row Ages cursor table and its manifest changed;
all other generated assets are identical. Both TAS gates and all 20
standard jobs green, every prior bit retained. Adds 5,830 Ages
comparisons; totals 25,159,151 Ages / 413,086 Seasons,
unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52626268528)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52626268675).

Reviewed `77e1c35` verifies actual King Moblin boss state, movement,
phase-owned counters, allocated minion pages, owned bomb relationship
and escape latch. The source's lethal HP0 speed-table underflow reads
an unused byte, then replaces it before movement; only this non-gameplay
phase is inapplicable. Native lethal and initialized bomb fixtures
verify the source behavior. Both TAS gates and all 20 standard jobs
green, every prior bit retained. Adds 25,173 Ages comparisons; totals
25,184,324 Ages / 413,086 Seasons, unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52628554888)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52628554869).

Reviewed `66c3237` verifies actual King Moblin's body visibility,
collision admission and source hitbox, full hit-status byte and lethal
collision disable. Both TAS gates and all 20 standard jobs green, every
prior bit retained. Adds 18,276 Ages comparisons; totals
25,202,600 Ages / 413,086 Seasons, unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52629349338)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52629349411).

Reviewed `8fc4726` verifies actual King Moblin's animation continuation
cursor from his imported rendered frames, adding only the 11-row Ages
cursor table and its manifest entry. Both TAS gates and all 20 standard
jobs green after retrying a failed dependency download, every prior
bit retained. Adds 3,046 Ages comparisons; totals
25,205,646 Ages / 413,086 Seasons, unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52630118564)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52630118568).

Reviewed `04b3709` verifies actual King Moblin's bomb fuse threshold,
physical parent, vertical motion, explosion radius and contact latch.
The native contact fixture exposed an actual source import error:
PART $3f/$47 signed damage f8/fc represents four/two quarter hearts,
not eight/four. Corrected both actual imported cells, independently
verified no other assets changed, and verified the source first-hit
damage and same-explosion latch. Both TAS gates and all 20 standard
jobs green, every prior bit retained. Adds 18,470 Ages comparisons;
totals 25,224,116 Ages / 413,086 Seasons, unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52632629549)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52632629607).

Reviewed `edd26e1` verifies the actual King Moblin large/small bomb
animation continuation from the source-shared imported ten-frame table.
Both TAS gates and all 20 standard jobs green, every prior bit retained.
Adds 8,577 Ages comparisons; totals 25,232,693 Ages / 413,086 Seasons,
unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52633573321)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52633573101).

Reviewed `18d1d1f` verifies actual Iron Mask movement, state, timers,
collision and animation registers plus the source-enabled room slot and
Switch Hook child allocation. Both TAS gates and all 20 standard jobs
green, every prior bit retained. Adds 22,836 Ages comparisons; totals
25,255,529 Ages / 413,086 Seasons, unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52634606571)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52634606506).

Reviewed `7243880` verifies actual Fire Keese movement, state, timer,
animation, damage and torch relighting. The native contact and source
torch-selection fixtures complete the actual lifecycle. Both TAS gates
and all 20 standard jobs green, every prior bit retained. Adds 19,530
Ages comparisons; totals 25,275,059 Ages / 413,086 Seasons,
unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52636073919)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52636073945).

Reviewed `498b4fd` verifies the actual imported terminal sparkle
rendering palette, with both-ROM native terminal sparkle fixtures.
Both TAS gates and all 20 standard jobs green, every prior bit retained.
Adds 17,455 Ages comparisons; totals 25,292,514 Ages / 413,086 Seasons,
unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52636954536)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52636954565).

Reviewed `1ded6a8` verifies Link's source-retained collision register
during top-down airborne dispatch, including both-ROM dive-to-Feather
launch and landing. Both TAS gates and all 20 standard jobs green, every
prior bit retained. Adds 3,670 Ages comparisons; totals 25,296,184 Ages /
413,086 Seasons, unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52637679292)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52637679318).

Reviewed `fda6a04` corrects Fire Keese's unlit damage-flash palette
and verifies the actual source-owned backup palette, consumed by the
renderer. The source fixture covers both flash and non-flash visits
after shedding fire. Both TAS gates and all 20 standard jobs green,
every prior bit retained. Adds 1,971 Ages comparisons; totals
25,298,155 Ages / 413,086 Seasons, unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52638657094)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52638657118).

Reviewed `0c82b9e` verifies actual Fire Keese room placement and
its physical enabled byte including the checked enemy index.
Both TAS gates and all 20 standard jobs green, every prior bit retained.
Adds 1,978 Ages comparisons; totals 25,300,133 Ages / 413,086 Seasons,
unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52639496886)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52639497057).

Reviewed `bdce178` verifies Link's actual initialized rendering
palette and backup while the native walking-warp clock owns movement.
Both TAS gates and all 20 standard jobs green, every prior bit retained.
Adds 8,182 Ages comparisons; totals 25,308,315 Ages / 413,086 Seasons,
unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52640425365)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52640425357).

Reviewed `779af38` verifies actual initialized boss shadow rendering
palettes. Both TAS gates and all 20 standard jobs green, every prior
bit retained. Adds 6,537 Ages comparisons; totals 25,314,852 Ages /
413,086 Seasons, unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52641461306)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52641461265).

Reviewed `51c3eb9` verifies actual Possessed Nayru parent identity
in the shared boss shadow lifecycle. Both TAS gates and all 20 standard jobs
green, every prior bit retained. Adds 1,489 Ages comparisons; totals
25,316,341 Ages / 413,086 Seasons, unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52642503375)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52642503415).

Reviewed `1491f38` verifies actual Possessed Nayru hit counters, target
selection, parent relation, collision and animation state. Both TAS gates
and all 20 standard jobs green, every prior bit retained. Adds 15,440
Ages comparisons; totals 25,331,781 Ages / 413,086 Seasons, unchanged
native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52643377406)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52643377397).

Reviewed `3128c89` verifies actual King Moblin minion palettes. Both
TAS gates and all 20 standard jobs green, every prior bit retained.
Adds 5,830 Ages comparisons; totals 25,337,611 Ages / 413,086 Seasons,
unchanged native/LCD horizons. Independent diagnostic portal audit
excludes 516,783 source-proven inapplicable observations.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52644244335)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52644244365).

Reviewed `eac03fa` verifies imported native Iron Mask and Fire Keese
animation continuation addresses. Both TAS gates and all 20 standard
jobs green, every prior bit retained. Adds 4,253 Ages comparisons;
totals 25,341,864 Ages / 413,086 Seasons, unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52644959486)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52644959474).

Reviewed `26de078` corrects Iron Mask's actual draw priority and verifies
initialized Iron Mask and Fire Keese visibility/terrain-effect flags.
Both TAS gates and all 20 standard jobs green, every prior bit retained.
Adds 4,253 Ages comparisons; totals 25,346,117 Ages / 413,086 Seasons,
unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52645627686)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52645627687).

Reviewed `5e95eca` corrects actual seed reflector draw priority and verifies
the source address selected by its trigger logic. Both TAS gates and all
20 standard jobs green, every prior bit retained. Adds 4,544 Ages
comparisons; totals 25,350,661 Ages / 413,086 Seasons, unchanged native/LCD
horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52646455594)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52646455601).

Reviewed `e59f4ae` verifies actual walking-warp destination visibility
and collision geometry through both-ROM fixtures. Both TAS gates and
all 20 standard jobs green, every prior bit retained. Adds 13,718 Ages
comparisons; totals 25,364,379 Ages / 413,086 Seasons, unchanged native/LCD
horizons. Independent dust applicability audit excludes 778,224 further
source-proven inapplicable observations (no strict mask loss).
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52647188598)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52647188610).

Reviewed `e673d27` verifies actual Impa follower direction and animation
position cache through the original handoff and source animation handler.
Both TAS gates and all 20 standard jobs green, every prior bit retained.
Adds 4,353 Ages comparisons; totals 25,368,732 Ages / 413,086 Seasons,
unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52648129636)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52648129649).

Reviewed `68a7b91` verifies actual shared Keese backup and draw palette.
The two Ages differences and Seasons real sword contact fixture exposed
premature shared enemy damage flashing. The actual renderer now retains
the palette published by the enemy's post-visit before late collisions.
Both TAS gates and all 20 standard jobs green, every prior bit retained.
Adds 42,718 Ages comparisons; totals 25,411,450 Ages / 413,086 Seasons,
unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52649925041)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52649924934).

Reviewed `84860f2` verifies actual shared Stalfos visibility, draw
priority and terrain effects through native initialization, jump and landing.
Both TAS gates and all 20 standard jobs green, every prior bit retained.
Adds 12,415 Ages comparisons; totals 25,423,865 Ages / 413,086 Seasons,
unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52650609059)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52650609067).

Reviewed `0c9d300` verifies actual shared green/red Zol visibility,
draw priority and terrain effects through native emergence, jump and split.
Both TAS gates and all 20 standard jobs green, every prior bit retained.
Adds 16,576 Ages comparisons; totals 25,440,441 Ages / 413,086 Seasons,
unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52651329806)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52651329815).

Reviewed `8e837b9` verifies actual item producer height consumed by
the spawned PART's high-byte position copy. Both-ROM normal ground
placement and independently declared elevated source height fixtures
verify the child transfer and motion.
Both TAS gates and all 20 standard jobs green, every prior bit retained.
Adds 81,723 Ages comparisons; totals 25,522,164 Ages / 413,086 Seasons,
unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52652052065)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52652052049).

Reviewed `26017b7` verifies actual retained planar motion through Link's
instrument return, starting with real nonzero movement in both originals.
Both TAS gates and all 20 standard jobs green, every prior bit retained.
Adds 25,686 Ages comparisons; totals 25,547,850 Ages / 413,086 Seasons,
unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52652785393)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52652785383).

Reviewed `89bca98` verifies actual Link planar motion and collision
retention when A-list/tile interaction returns before ordinary movement.
Both TAS gates and all 20 standard jobs green, every prior bit retained.
Adds 72,187 Ages and 1,273 Seasons comparisons; totals 25,620,037 Ages /
414,359 Seasons, unchanged native/LCD horizons. Independent diagnostic
producer scratch rules exclude 1,058,460 source-proven inapplicable Ages
observations without removing any strict mask bits.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52653501259)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52653501290).

Append the genuinely used, source-proven Impa animation-direction
field `var39` to the coverage schema. Both actual reviewed masks from
the preceding run migrate losslessly from 54 to 55 fields without
changing the 64-bit row width: identity headers except the appended
field and every decompressed mask row remain identical, including all
previous bits and the new unset bit. Counts remain 25,620,037 Ages /
414,359 Seasons before the new candidate is measured.

Reviewed `c54e8ae` verifies actual Impa retained animation direction
(`var39`) consumed by the native facing-change handler. Both TAS gates
and all 20 standard jobs green, every prior bit retained following the
lossless 55-field schema migration. Adds 1,451 Ages comparisons; totals
25,621,488 Ages / 414,359 Seasons, unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52654303032)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52654303071).

Reviewed `488319f` verifies actual Armos Warrior shadow parent identity
and the native retirement guard through the shared physical child factory.
Both TAS gates and all 20 standard jobs green, every prior bit retained.
Adds 1,065 Ages comparisons; totals 25,622,553 Ages / 414,359 Seasons,
unchanged native/LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52655150454)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52655150489).

Reviewed `7fba61b` verifies actual deferred Nayru intro Link ID/subtype
requests and the terminal handoff to normal Link. Both TAS gates and
all 20 standard jobs green, every prior bit retained. Adds 14,458 Ages
comparisons; totals 25,637,011 Ages / 414,359 Seasons, unchanged native
and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52656485535)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52656485063).

Reviewed `f1acc97` verifies actual Nayru intro Link movement state,
substate, countdown and planar motion. Both TAS gates and all 20
standard jobs green, every prior bit retained. Adds 780 Ages
comparisons; totals 25,637,791 Ages / 414,359 Seasons, unchanged native
and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52657166713)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52657166795).

Reviewed `baebb77` verifies shared Bracelet/Bomb actual pickup
animation drives carry offset and release from the live imported cursor.
Both TAS gates and all 20 standard jobs green, every prior bit retained.
Adds 3,576 Ages comparisons; totals 25,641,367 Ages / 414,359 Seasons,
unchanged native and LCD horizons. Independent source applicability
classification expanded by 25,682 applicable Ages observations.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52657965945)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52657965941).

Reviewed `a51c4df` verifies shared Bracelet/Bomb actual throw terminal
animation and source-mounted mode selection; both ROM fixtures cover
full throw/deletion and parent replacement. Both TAS gates and all 20
standard jobs green, every prior bit retained. Adds 2,422 Ages
comparisons; totals 25,643,789 Ages / 414,359 Seasons, unchanged native
and LCD horizons. Independent source applicability excludes 106 terminal
counter/pointer observations that are never consumed before retirement.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52658523741)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52658523637).

Reviewed `f45dc48` verifies actual shared wall-pull timing through the
native animation cursor, including restart and failed terminal retries.
Both TAS gates and all 20 standard jobs green, every prior bit retained.
Adds 1,132 Ages comparisons; totals 25,644,921 Ages / 414,359 Seasons,
unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52659130680)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52659130646).

Reviewed `2cc5216` verifies actual shared Bracelet lever animation
drives pull admission with the native parameter; the real Ages lever
fixture validates this on the physical parent. Both TAS gates and all
20 standard jobs green, every prior bit retained. Adds 2,096 Ages
comparisons; totals 25,647,017 Ages / 414,359 Seasons, unchanged native
and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52708779944)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52708779943).

Reviewed `c33e84c` verifies the actual Nayru greeting countdown and
native state/substate, including source cue and zero handoff. Both TAS
gates and all 20 standard jobs green, every prior bit retained. Adds 90
Ages comparisons; totals 25,647,107 Ages / 414,359 Seasons, unchanged
native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52709467669)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52709467658).

Reviewed `7195b64` verifies actual Nayru Link scene dispatch states
and substates through source initialization, waits, reaction facing
and aftermath, with no stale moving-register claims. Both TAS gates
and all 20 standard jobs green, every prior bit retained. Adds 14,022
Ages comparisons; totals 25,661,129 Ages / 414,359 Seasons, unchanged
native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52710734053)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52710734080).

Reviewed `9f2cd5a` verifies actual incoming Link contact reaction
flags from the shared enemy collision owner, with source-preserving
companion transfer and both-ROM blue/giant blade trap body contact
fixtures. Both TAS gates and all 20 standard jobs green, every prior
bit retained. Adds 11 Ages comparisons; totals 25,661,140 Ages /
414,359 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52711650543)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52711650512).

Reviewed `c6f0fe8` verifies actual direct collision reaction sources,
including harmless enemy contact, electric damage, bombs and sea
pollution. Both TAS gates and all 20 standard jobs green, every prior
bit retained. Adds 76 Ages comparisons; totals 25,661,216 Ages /
414,359 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52712518168)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52712518131).

Reviewed `c5b2c09` verifies actual shared Octorok rock, enemy arrow and
Moblin boomerang reaction flags, including real body contact writes.
Both TAS gates and all 20 standard jobs green, every prior bit retained.
Adds 2,938 Ages comparisons; totals 25,664,154 Ages / 414,359 Seasons,
unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52713393115)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52713393107).

Reviewed `c88de91` verifies actual shared enemy sword blade reaction
flags, including the native initializer's distinct $04 mask and the
isolated body-contact handoff in both ROMs. Both TAS gates and all 20
standard jobs green, every prior bit retained. Adds 3,001 Ages
comparisons; totals 25,667,155 Ages / 414,359 Seasons, unchanged native
and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52714426981)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52714427047).

Reviewed `d5f1df0` verifies Wizzrobe projectile flight and actual body
contact reaction flags against both ROMs. Both TAS gates and all 20
standard jobs green, every prior bit retained. Adds 982 Ages
comparisons; totals 25,668,137 Ages / 414,359 Seasons, unchanged native
and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52715154704)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52715154628).

Reviewed `d5387fb` migrates the real enemy-controlled shutter script to
the shared interpreter, including native continuation and active return,
and corrects direct ROM jump carry. All 328 earlier object differences
resolved. Both TAS gates and all 20 standard jobs green, every prior
bit retained. Adds 32,702 Ages comparisons; totals 25,700,839 Ages /
414,359 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52717798044)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52717798008).

Reviewed `0a3e40f` verifies the actual shared trigger-controlled shutter
interpreter, live source continuation and return, and the original
trigger decision. Both TAS gates passed and every prior bit retained.
The test-only correction `966bd47` changes only the arrival validation
assertion; the source-identical TAS proof and all 20 standard jobs
(after retry) are green. Adds 7,424 Ages comparisons; totals 25,708,263
Ages / 414,359 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52719128393)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52719915073).

Reviewed `f8867a7` verifies actual physical Link angle and speed during
minecart boarding/dismount arcs. Both TAS gates and all 20 standard jobs
(after retrying artifact download failures) green, every prior bit
retained. Adds 932 Ages comparisons; totals 25,709,195 Ages / 414,359
Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52720953906)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52720953873).

Reviewed `4a5f936` verifies the actual companion mount and dismount
physical Link angle and speed. Both TAS gates and all 20 standard jobs
green, every prior bit retained. Adds 720 Ages comparisons; totals
25,709,915 Ages / 414,359 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52722187707)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52722187673).

Reviewed `9876e44` verifies placed allocation and retirement across seven
native enemy variants with shared source placement checks. Both TAS
gates and all 20 standard jobs green, every prior bit retained. Adds
22,199 Ages comparisons; totals 25,732,114 Ages / 414,359 Seasons,
unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52722949990)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52722950035).

Reviewed `42c85ee` verifies actual cover allocation, Bracelet pickup,
scroll persistence and thrown-child retirement. Both TAS gates and all
20 standard jobs green, every prior bit retained. Adds 5,700 Ages
comparisons; totals 25,737,814 Ages / 414,359 Seasons, unchanged native
and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52723842118)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52723797970).

Reviewed `5022adf` verifies the actual placed allocation/retirement of
additional native combat actors. Both TAS gates passed with every prior
bit retained. Test-only correction `fa50acc` stages Blue Crow in its
implemented game; all 20 standard jobs green, identical production TAS
source. Adds 27,117 Ages comparisons; totals 25,764,931 Ages / 414,359
Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52724510830)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52725268405).

Reviewed `d701a57` verifies actual Impa encounter Link handler,
substate, countdown and physical movement velocity. Both TAS gates
and all 20 standard jobs green; every prior bit retained. Adds 3,188
Ages comparisons, totals 25,768,119 Ages / 414,359 Seasons, unchanged
native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52726019511)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52726019500).

Reviewed `4299ffe` verifies source-owned Link stone-positioning state,
substate, actual counter and velocity, adding 3,009 Ages comparisons.
The diagnostic source audit classifies 3,821 additional applicable
observations, all verified without weakening the strict mask. Both TAS
gates and all 20 standard jobs green, every prior bit retained. Totals
25,771,128 Ages / 414,359 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52726884975)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52726884787).

Reviewed `8ec1589` verifies actual Impa stone-pushing Link state,
substate and physical angle/speed. Adds 1,680 Ages comparisons and
classifies 1,136 additional applicable observations, all matched.
Both TAS gates and all 20 standard jobs green, every prior bit retained.
Totals 25,772,808 Ages / 414,359 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52727806070)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52727806055).

Reviewed `9fa3c8c` verifies actual Impa and Tokay cutscene palette and
visibility initialization. Adds 5,184 Ages comparisons and classifies
5,904 additional applicable observations, all matched. Both TAS gates
and all 20 standard jobs green, every prior bit retained. Totals
25,777,992 Ages / 414,359 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52728697386)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52728697328).

Reviewed `0319f50` verifies actual cutscene path interpreter cursor.
Adds 64 Ages comparisons and classifies 448 additional applicable
observations, all matched. Both TAS gates and all 20 standard jobs
green, every prior bit retained. Totals 25,778,056 Ages / 414,359 Seasons,
unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52729434012)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52729433986).

Reviewed `ecd885d` verifies actual Seasons opening Link dance/wake
handler and countdown. Adds 8,823 Seasons comparisons and classifies
all 8,823 additional applicable observations as verified. Both TAS gates
and all 20 standard jobs green, every prior bit retained. Totals
25,778,056 Ages / 423,182 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52730203120)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52730203078).

Reviewed `acb6eb3` verifies actual Seasons opening Link palette and
visibility initialization. Adds 7,962 Seasons comparisons and classifies
all 7,962 additional applicable observations as verified. Both TAS gates
and all 20 standard jobs green, every prior bit retained. Totals
25,778,056 Ages / 431,144 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52731111337)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52731111353).

Reviewed `55ead00` verifies actual Seasons opening Link vertical
velocity and classifies 118 additional applicable observations,
all matched, adding 59 Seasons comparisons. Both TAS gates passed;
the standard fixture now covers the complete wake animation and landing
on test-only correction `6d7d014` (identical production TAS source).
All 20 standard jobs green, every prior bit retained. Totals
25,778,056 Ages / 431,203 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52732025582)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52732759893).

Reviewed `3ee5944` verifies actual pending external Link dispatch
identity, subtype and state before the next admitted visit. Adds
35 Ages and 2,303 Seasons comparisons; +19/+1,919 verified applicable
observations with unchanged classified denominator. Both TAS gates
and all 20 standard jobs green, every prior bit retained. Totals
25,778,091 Ages / 433,506 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52733411968)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52733411914).

Reviewed `29d2820` verifies actual shared Tektite terrain-effect
visibility and draw priority, adding 14,836 Ages comparisons. Source audit
classifies 349,827 relevant observations: 334,939 matched, 14,888 actual
stun counter observations remain missing. Both TAS gates and all 20 standard
jobs green, every prior bit retained. Totals 25,792,927 Ages / 433,506 Seasons,
unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52734185167)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52734185079).

Reviewed `19cb681` verifies actual shared Tektite boomerang stun countdown
and physical stun motion, adding all 14,888 previously applicable missing
Ages stun comparisons. Both TAS gates and all 20 standard jobs green,
every prior bit retained. Totals 25,807,815 Ages / 433,506 Seasons,
unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52735642427)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52735642509).

Reviewed `410d392` verifies actual Peahat terrain-effect visibility and
priority, adding 8,574 Ages comparisons. Source audit classified 194,448
additional applicable observations: 185,874 verified, 8,574 missing stun
count comparisons. Both TAS gates and all 20 standard jobs green, every
prior bit retained. Totals 25,816,389 Ages / 433,506 Seasons, unchanged native
and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52736595609)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52736595606).

Reviewed `98175bf` verifies actual shared Peahat boomerang stun countdown
and vertical motion, adding all 8,574 previously applicable missing Ages
stun comparisons. Both TAS gates passed with every prior bit retained. The
legacy terrain fixture now stages and asserts the full fixed-point height
on test-only correction `2b071c3` (identical production TAS code), and all
20 standard jobs green. Totals 25,824,963 Ages / 433,506 Seasons, unchanged
native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52737373673)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52738103527).

Reviewed `d5d47e2` verifies actual Water Tektite movement, swim/rest timers
and visibility, adding 7,413 Ages comparisons. Source audit classified
24,578 additional applicable observations and verified all 40,188 classified
Water Tektite observations. Both TAS gates and all 20 standard jobs green,
every prior bit retained. Totals 25,832,376 Ages / 433,506 Seasons, unchanged
native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52738717622)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52738717645).

Reviewed `5dc7b25` verifies actual Ages Link path cutscene visibility and
palette publication, adding 192 Ages comparisons and 192 classified
applicable observations, all matched. Both TAS gates and all 20 standard
jobs green, every prior bit retained. Totals 25,832,568 Ages / 433,506
Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52739411599)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52739411597).

Reviewed `7b32b7f` verifies actual Seasons troupe visibility and draw priority,
adding 33,986 Seasons comparisons. Positive source audit classified 215,871
additional applicable observations, verified 166,880, and identified 48,991
remaining applicable checks. Both TAS gates and all 20 standard jobs green,
every prior bit retained. Totals 25,832,568 Ages / 467,492 Seasons, unchanged
native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52740461513)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52740461308).

Reviewed `81e0b70` verifies actual Seasons imprisonment visibility and
flicker, adding 6,571 Seasons comparisons. Positive source audit classified
69,519 additional applicable observations and verified 66,426; 3,093 actual
animation cursor observations remain missing. Both TAS gates and all 20
standard jobs green, every prior bit retained. Totals 25,832,568 Ages /
474,063 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52741316933)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52741316936).

Reviewed `ab3cc7e` verifies actual Seasons troupe contact radii and fleeing
motion, adding 31,998 Seasons comparisons, all previously classified
applicable. Both TAS gates and all 20 standard jobs green, every prior bit
retained. Totals 25,832,568 Ages / 506,061 Seasons, unchanged native and
LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52742025395)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52742025336).

Reviewed `1cb4bdb` verifies actual imported Seasons troupe and imprisonment
animation cursors, adding 20,086 Seasons comparisons, all previously
classified applicable. Both TAS gates and all 20 standard jobs green, every
prior bit retained. Totals 25,832,568 Ages / 526,147 Seasons, unchanged native
and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52742940130)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52742940094).

Reviewed `de6941c` verifies actual Link opening dance planar registers,
adding 138 Seasons comparisons, all newly classified applicable. Both TAS
gates and all 20 standard jobs green, every prior bit retained. Totals
25,832,568 Ages / 526,285 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52743839516)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52743839614).

Reviewed `0cbbb6b` verifies actual Din dance movement, adding 48 Seasons
comparisons, all newly classified applicable. Both TAS gates and all 20
standard jobs green, every prior bit retained. Totals 25,832,568 Ages /
526,333 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52744608261)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52744607994).

Reviewed `3c8c4f6` verifies actual temple explosion visibility flags and
source common graphics tile base, adding 5,700 Seasons comparisons, all
previously classified applicable. Both TAS gates and all 20 standard jobs
green, every prior bit retained. Totals 25,832,568 Ages / 532,033 Seasons,
unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52745422279)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52745422259).

Reviewed `31d5acb` verifies actual temple and forest animation cursors,
adding 3,338 Seasons comparisons, all previously classified applicable.
Both TAS gates and all 20 standard jobs green, every prior bit retained.
Totals 25,832,568 Ages / 535,371 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52746175064)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52746175040).

Reviewed `f4ead9a` verifies actual Candle flame allocation, movement and
animation, adding 25,212 Ages comparisons. The source audit confirms 25,212
applicable Candle flame observations all match. Both TAS gates and all 20
standard jobs green, every prior bit retained. Totals 25,857,780 Ages /
535,371 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52746921366)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52746921335).

Reviewed `daac441` verifies shared dungeon orb state and corrects the actual
scroll draw-byte clear, resolving all 242 previously reported visibility
differences. Adds 26,560 Ages comparisons with every prior bit retained.
Both TAS gates and all 20 standard jobs green. Totals 25,884,340 Ages /
535,371 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52748605240)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52748605246).

Reviewed `0e8f2a8` verifies shared moving platform script selection,
movement, collision geometry and native visibility, adding 71,918 Ages
comparisons. Both TAS gates and all 20 standard jobs green, every prior
bit retained. Totals 25,956,258 Ages / 535,371 Seasons, unchanged native
and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52749274974)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52749274911).

Reviewed `b323e2a` verifies the original imported Moonlit orb subtype,
adding 7,055 Ages comparisons; all 8,625 classified applicable observations
of the dynamically spawned orb match. Both TAS gates and all 20 standard
jobs green, every prior bit retained. Totals 25,963,313 Ages / 535,371
Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52750278118)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52750278142).

Reviewed `6bd6ed7` verifies shared miniboss portal allocation, geometry,
visibility, animation and state. Initializes the native handler during the
original scroll preload, resolving all 620 animation countdown differences.
Adds 25,272 Ages comparisons with every prior bit retained. Both TAS gates
and all 20 standard jobs green. Totals 25,988,585 Ages / 535,371 Seasons,
unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52752116595)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52752116605).

Reviewed `87b19e2` verifies Ages toggle-floor controller and physical
pending tile ownership, adding 11,728 Ages comparisons. All 10,264 parent
and 1,464 child classified applicable observations match. Both TAS jobs
and all 20 standard jobs green, every prior bit retained. Totals 26,000,313
Ages / 535,371 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52753200802)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52753200770).

Reviewed `0b5fab7` verifies the actual Ages floor color controller and
worker state in the original-ROM fixture. Neither interaction occurs on
the published TAS route, so both reviewed masks are unchanged; both TAS
jobs and all 20 standard jobs green, every prior bit retained. Totals
26,000,313 Ages / 535,371 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52754057031)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52754057071).

Reviewed `7c55529` verifies shared platform script continuation from the
actual imported program address and live command index, adding 4,850 Ages
comparisons. Both original-ROM motion fixtures, both TAS jobs and all 20
standard jobs green, every prior bit retained. Totals 26,005,163 Ages /
535,371 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52754818835)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52754818875).

Reviewed `648877f` resolves all 570 Seasons temple graphics attribute
mismatch updates by preserving the original bank and palette bits and
sharing the loading portrait's actor-table schema. Both TAS jobs and all
20 standard jobs green, every prior bit retained. Adds 4,174 Seasons field
comparisons; totals 26,005,163 Ages / 539,545 Seasons, unchanged native and
LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52757568848)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52757568866).

The reviewed masks for both games are migrated from 55 to 56 fields with
append_coverage_fields to support the actual related-object page when only
its high byte is consumed. All previous per-slot rows are byte-for-byte
identical and the appended bit is initially unset. The header differs only
by the appended field; no previous field is dropped or reordered.

Reviewed `44b1efc` verifies the actual allocated Din interaction page read
by Link's dance handler, adding 581 Seasons comparisons. Both TAS jobs
green; fixture-only corrections through `998b1f3` exercise the source
allocation and page handoff without unrelated graphics DMA, and all 20
standard jobs pass. Every previous mask bit retained, totals 26,005,163
Ages / 540,126 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52758354614)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52760096607).

Reviewed `3ff1c47` verifies shared enemy-clear chest physical allocation,
position, actual script counter and source-written collision radii, adding
17,442 Ages comparisons; all 13,580 classified applicable chest
observations match. Both TAS jobs and all 20 standard jobs green, every
prior bit retained. Totals 26,022,605 Ages / 540,126 Seasons, unchanged
native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52760861000)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52760861051).

Reviewed `ec16cb9` verifies actual Ricky glove controller physical
allocation, identity and lifecycle. Adds 7,528 Ages comparisons, all
classified applicable controller observations match. Both TAS jobs and all
20 standard jobs green, every prior bit retained. Totals 26,030,133 Ages /
540,126 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52761627734)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52761627850).

Reviewed `d465a22` verifies actual forest fairy flight motion, height,
source counter, target and sparkle variables, and render flags, adding
59,181 Ages comparisons. All 59,181 source-classified applicable flight
observations match. Both TAS jobs and all 20 standard jobs green, every
prior bit retained. Totals 26,089,314 Ages / 540,126 Seasons, unchanged
native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52762397825)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52762397810).

Reviewed `a6de472` verifies actual discovered forest fairy state, found
index, position, contact radii and visibility. Adds 6,318 Ages
comparisons; all classified applicable observations match. Both TAS jobs
and all 20 standard jobs green, every prior bit retained. Totals
26,095,632 Ages / 540,126 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52763253454)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52763253480).

Reviewed `e815f8a` verifies actual fairy hiding and forest companion
controller state, script countdown, tile and flute companion index.
Source-owned reward transition resolves all 61 Ages index differences,
adding 17,413 Ages comparisons with every prior bit retained. Both TAS
jobs and all 20 standard jobs green. Totals 26,113,045 Ages / 540,126
Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52764943080)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52764943089).

Reviewed `bb7b16e` verifies actual Nayru cutscene Link appearance. The
source state1/state3 singing controller clears/restores native visibility
bit7, resolving all 396 Ages differences. Adds 21,684 Ages comparisons.
Both TAS jobs and all 20 standard jobs green, every prior bit retained.
Totals 26,134,729 Ages / 540,126 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52766654445)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52766654827).

Reviewed `145cd6d` verifies the actual Seasons castle lightning flash
table cursor, adding 339 source-classified applicable comparisons. Both
TAS jobs and all 20 standard jobs green, every prior bit retained.
Totals 26,134,729 Ages / 540,465 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52767514092)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52767514110).

Reviewed `5700a0d` verifies actual Seasons castle lightning animation
cursors, adding all 14 remaining classified applicable cursor comparisons.
Both TAS jobs and all 20 standard jobs green, every prior bit retained.
Totals 26,134,729 Ages / 540,479 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52768622907)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52768622996).

Reviewed `a55a8dd` verifies shared explosion allocation, lifecycle,
position, draw flags and animation. Adds 18,073 Ages comparisons, all
classified explosion observations match; both ROM fixtures pass.
Both TAS jobs and all 20 standard jobs green, every prior bit retained.
Totals 26,152,802 Ages / 540,479 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52769534149)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52769534248).

Reviewed `ad98fbd` verifies the combined Moonlit falling key and crystal
fields. Adds 9,816 Ages falling-key observations and 74,028 crystal
observations; all 421 crystal scroll visibility differences resolved.
Both TAS jobs and all 20 standard jobs green, every prior fully verified
bit and every key candidate bit retained.
Totals 26,236,646 Ages / 540,479 Seasons, unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52773672025)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52773671966).

Reviewed `0a8283e` verifies shared fireball shooter scanner and child
allocation, position, timing selector and firing cooldown. Adds 14,894
Ages comparisons, with all classified shooter observations matching.
Both ROM parser fixtures pass; both TAS jobs and all 20 standard jobs
green, every prior bit retained. Totals 26,251,540 Ages / 540,479 Seasons,
unchanged native and LCD horizons.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52774613538)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52774613648).

Reviewed `4a0362e` verifies actual state-zero dungeon puzzle chest
identity, allocation, and chest/puff placement, adding 19,908 Ages
comparisons. All source-classified chest observations match; actual
Mermaid and Crown native fixtures pass. Both TAS jobs and all 20
standard jobs green, every prior bit retained. Totals 26,271,448 Ages /
540,479 Seasons; native and LCD horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52775466210)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52775466194).

Reviewed `01eae9e` verifies actual minecart gate identity, switch state,
collision placement, animation state and priority, adding 20,340 Ages
comparisons. Outgoing scroll clipping clears the full draw byte; all 77
previously exposed draw-flag differences are resolved. Original native
gate fixtures and both TAS jobs plus all 20 standard jobs pass; every
prior bit retained. Totals 26,291,788 Ages / 540,479 Seasons; native and
LCD horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52778320385)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52778320474).

Reviewed `dff1386` verifies Tingle's physical allocation and state,
body position and height, native animation/correct draw priority and
actual fall motion, adding 16,039 Ages comparisons. The original balloon
and fall fixture, both TAS jobs and all 20 standard jobs pass; every
prior bit retained. Totals 26,307,827 Ages / 540,479 Seasons; native and
LCD horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52779407472)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52779407469).

Reviewed `c6a446c` verifies shared ground treasure loaded identity,
state, actual spawn and collect modes and initialized contact radii.
Uses the imported dungeon rupee and feather grab modes, resolving all
259 Ages differences in the rupee's native no-hold collect mode.
Adds 43,092 Ages comparisons; both ROM scripted reward fixtures and
both TAS jobs plus all 20 standard jobs pass; every prior bit retained.
Totals 26,350,919 Ages / 540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52781463707)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52781463756).

Reviewed `f793b6b` verifies hardhat patrol state, actual script counter,
movement, facing, animation and draw flags, adding 29,490 Ages
comparisons. The physical outgoing slot retains its native wait until
retirement, resolving all 56 timer differences. Native patrol and
scroll fixtures, both TAS jobs and all 20 standard jobs pass; every
prior bit retained. Totals 26,380,409 Ages / 540,479 Seasons, horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52784317798)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52784318013).

Reviewed `77b0e43` verifies actual Link-only native input control during
Impa's help cutscene and retains authoritative Link movement state.
Adds 232 Ages comparisons, including 166 classified applicable.
Both TAS jobs and all 20 standard jobs pass; every prior bit retained.
Totals 26,380,641 Ages / 540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52786528604)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52786528607).

Reviewed `2232cf8` verifies the actual native ground-treasure bit 7
dispatch flag on successful grants, falling/buried landings and delayed
rewards. Adds 5,399 Ages comparisons, all classified applicable.
Both TAS jobs and all 20 standard jobs pass; every prior bit retained.
Totals 26,386,040 Ages / 540,479 Seasons, horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52787669958)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52787669891).

Reviewed `3ec1c91` verifies actual Black Tower soldier physical state,
shared NPC facing cooldown, animation, position, visibility and contact
radii. Adds 18,910 Ages comparisons, all classified applicable.
Native soldier fixture, both TAS jobs and all 20 standard jobs pass;
every prior bit retained. Totals 26,404,950 Ages / 540,479 Seasons,
horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52789120647)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52789120558).

Reviewed `68df54b` verifies actual Goron Big Bang wave-controller
identity, allocation, wave index, timer, and imported spawn count.
Adds 9,086 Ages comparisons, all classified applicable. Native winning
route fixture, both TAS jobs and all 20 standard jobs pass; every prior
bit retained. Totals 26,414,036 Ages / 540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52790123917)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52790123911).

Reviewed `d2b7bd8` verifies actual forest NPC physical admission, imported
palette/text and render state. Adds 1,457 Ages comparisons, with 4,725
newly verified classified observations. Both TAS jobs and all 20
standard jobs pass after an unrelated Godot finalizer exception was
retried on the exact commit; every prior bit retained. Totals 26,415,493
Ages / 540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52791296171)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52791296195).

Reviewed `a2de110` verifies actual Vire and bat physical identity,
combat state, movement, animation, timers and live relations. Adds
34,584 Ages comparisons, including 27,035 source-classified applicable
observations. The original linked/unlinked Vire fixture, both TAS jobs
and all 20 standard jobs pass; every prior bit retained. Totals
26,450,077 Ages / 540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52792749803)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52792749895).

Reviewed `c617fc2` verifies shared side-view bubble identity, position,
native movement/turn registers and actual fixed-low draw priority.
Adds 16,458 Ages comparisons, all classified applicable. Both original
ROM bubble fixtures, both TAS jobs and all 20 standard jobs pass; every
prior bit retained. Totals 26,466,535 Ages / 540,479 Seasons;
horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52793666440)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52793666477).

Reviewed `17c514c` verifies the actual native remote Maku advice selector
consumed by the text-selection script. Adds 3,846 Ages comparisons, all
classified applicable. Original seven-variant fixture, both TAS jobs
and all 20 standard jobs pass; every prior bit retained. Totals
26,470,381 Ages / 540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52794536962)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52794536872).

Reviewed `820c650` verifies actual forest flute reward visibility and
palette during its handoff, including the native hide operation.
Adds 197 Ages comparisons, all classified applicable. Native handoff
fixture, both TAS jobs and all 20 standard jobs pass; every prior bit
retained. Totals 26,470,578 Ages / 540,479 Seasons;
horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52795678895)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52795679068).

Reviewed `79c1b89` verifies actual physical Triforce stone ownership of
precise movement, push state, timers, collision and rendering. Adds
13,398 Ages comparisons, including 13,391 source-classified applicable
observations. Native left/right push fixture, both TAS jobs and all 20
standard jobs pass; every prior bit retained. Totals 26,483,976 Ages /
540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52797119098)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52797119111).

Reviewed `88e5934` verifies actual Octogon top-down bubble and generator
physical state, source parent pointer, lifespan and turn registers.
Adds 5,409 Ages comparisons, including 4,941 classified applicable.
Native combat fixture, both TAS jobs and all 20 standard jobs pass;
every prior bit retained. Totals 26,489,385 Ages / 540,479 Seasons;
horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52798541068)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52798541106).

Reviewed `0eded18` verifies Patch cart physical owner, precise movement,
state, track angle, native collision radius and animation. Actual source
failure reset retains position fractions; the original radius operand is
imported and verified independently. Adds 15,911 Ages comparisons, including
15,910 classified applicable. Both TAS jobs and all 20 standard jobs pass;
every previous bit retained. Totals 26,505,296 Ages / 540,479 Seasons;
horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52800434779)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52800435026).

Reviewed `1b2d361` verifies Armos Warrior actual body state, precise
movement, airborne velocity, hit latch and shared native boss-death flicker.
All 123 originally exposed mismatch updates resolved. Adds 16,606 Ages
comparisons, including 10,054 classified applicable. Both TAS jobs green.
Fixture-only `b9111b4` seeds original visible82 before the positive contact
test; all 20 standard jobs pass. Exact diff changes only the validation
fixture, all non-fixture bytes identical. Every prior bit retained. Totals
26,521,902 Ages / 540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52804683098)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52805768828).

Append the two source-used PART/INTERAC payload bytes `var18` and `var19`
for the actual push-block trigger's saved tile position and value. The
reviewed Armos masks migrate losslessly from 56 to 58 fields (unchanged
64-bit row width). Headers differ only by appended fields; every decompressed
data row is byte-identical with both new bits unset. Previous totals remain
26,521,902 Ages / 540,479 Seasons before measuring this candidate.

Reviewed `3761a9f` verifies shared push-block trigger actual saved
tile position/value, state, countdown and physical position. Adds 7,844
Ages comparisons, all classified applicable. Both actual ROM fixtures,
both TAS jobs and all 20 standard jobs pass; every prior bit retained.
Totals 26,529,746 Ages / 540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52806817127)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52806817115).

Reviewed `1a31488` retains real normal Link dispatch during input-only
ghost children and shared fountain fairy freezes. Adds 13,822 Ages
comparisons (9,051 classified applicable). Both TAS jobs and all 20
standard jobs pass; every prior bit retained. Totals 26,543,568 Ages /
540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52807961325)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52807961356).

Reviewed `c28bc98` verifies shared dungeon key sprite actual source tile
and subtype, lifecycle, height and rendering. Adds 13,079 Ages
comparisons, all classified applicable. Both TAS jobs green.
Fixture-only `534a159` passes the existing Seasons gameplay owners to
the strengthened shared fixture; all 20 standard jobs pass. Exact diff
changes only this validation call; all non-fixture bytes identical.
Every prior bit retained. Totals 26,556,647 Ages / 540,479 Seasons;
horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52808858549)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52809564484).

Reviewed `040e6d1` verifies actual shared dungeon-switch part allocation,
precise position, packed tile and native contact state, collision geometry,
invincibility and hit latch. Adds 30,114 Ages comparisons, all classified
applicable. Both real ROM fixtures, both TAS jobs and all 20 standard jobs
pass; every prior bit retained. Totals 26,586,761 Ages / 540,479 Seasons;
horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52810545213)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52810545210).

Reviewed `ae00385` verifies actual lever allocation admission, including
the source grab-retention bit through the release visit. All 524 originally
exposed differences resolved. Adds 2,910 Ages comparisons, all classified
applicable. Both TAS jobs and all 20 standard jobs pass; every prior bit
retained. Totals 26,589,671 Ages / 540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52812412031)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52812411828).

Reviewed `5166e50` verifies actual Crown dungeon pattern hint physical
admission, identity and trigger latch, with native tile-write fixture.
Adds 3,468 Ages comparisons, all classified applicable. Both TAS jobs
and all 20 standard jobs pass; every prior bit retained. Totals
26,593,139 Ages / 540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52813267658)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52813267873).

Reviewed `ac709fc` verifies actual rotating colored cube state,
source placement subtype, orientation, physical movement, push/hole and
animation counters, and visibility. Adds 28,074 Ages comparisons, all
classified applicable. Native endpoint fixture, both TAS jobs and all
20 standard jobs pass; every prior bit retained. Totals 26,621,213 Ages /
540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52814150249)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52814149983).

Reviewed `7522f61` verifies actual shared dungeon state controller
physical admission, source-used packed tile/switch selectors and cached
color tile latch. Adds 12,958 Ages comparisons, all classified applicable.
Native state-consumer fixture, both TAS jobs and all 20 standard jobs
pass; every prior bit retained. Totals 26,634,171 Ages / 540,479 Seasons;
horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52815315699)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52815315639).

Reviewed `b180f09` verifies extendable bridge actual source tile
selectors, switch mask, active stream state and countdown. The source
restricted state-zero pass correction resolves all 56 delayed
initialization differences, with an original room fixture. Adds 7,698
Ages comparisons, all classified applicable. Both TAS jobs and all 20
standard jobs pass; every prior bit retained. Totals 26,641,869 Ages /
540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52817643350)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52817643379).

Reviewed `99d1b5b` verifies actual lever lava filler placement subtype,
state and live countdowns. The restricted state-zero admission fix
resolves all 44 delayed initialization differences; native room fixture.
Adds 4,472 Ages comparisons, all classified applicable. Both TAS jobs
and all 20 standard jobs pass; every prior bit retained. Totals
26,646,341 Ages / 540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52819524925)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52819524985).

Reviewed `b8a16a4` verifies actual falling boulder part allocation,
origin, movement and bounce state, with source countdown and native
part fixture. Adds 40,153 Ages comparisons, all classified applicable.
Both TAS jobs and all 20 standard jobs pass; every prior bit retained.
Totals 26,686,494 Ages / 540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52820754312)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52820753673).

Reviewed `548a2c8` verifies actual ghost Veran dialogue-update
admission and physical allocation with an original state-zero fixture.
Adds 3,161 Ages comparisons, all classified applicable. Both TAS jobs
and all 20 standard jobs pass; every prior bit retained. Totals
26,689,655 Ages / 540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52821917177)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52821917300).

Reviewed `f937e31` verifies actual rescue Maku dialogue-update
admission and physical allocation with original state-zero phase fixture.
Adds 3,037 Ages comparisons, all classified applicable. Both TAS jobs
and all 20 standard jobs pass; every prior bit retained. Totals
26,692,692 Ages / 540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52822968853)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52822968991).

Reviewed `c85e30d` verifies actual King Moblin checked physical enemy
allocation, with independent original room object parse and minion fixture.
Adds 3,047 Ages comparisons, all classified applicable. Both TAS jobs
and all 20 standard jobs pass; every prior bit retained. Totals
26,695,739 Ages / 540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52824117425)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52824117373).

Reviewed `4ac3e2f` verifies actual large King Moblin bomb allocation
and retained bracelet-grab admission through release and bounce.
Adds 2,461 Ages comparisons, all classified applicable. Both TAS jobs
and all 20 standard jobs pass; every prior bit retained. Totals
26,698,200 Ages / 540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52825515060)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52825515217).

Reviewed `14b2c16` verifies actual shooting gallery physical allocation
and round register, with an original first-pitch fixture.
Adds 5,600 Ages comparisons, all classified applicable. Both TAS jobs
and all 20 standard jobs pass; every prior bit retained. Totals
26,703,800 Ages / 540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52826611834)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52826611865).

Reviewed `656dfe9` verifies actual rescue Nayru and Ralph physical
interaction allocation, with original state-zero phase fixtures.
Adds 5,057 Ages comparisons, all classified applicable. Both TAS jobs
and all 20 standard jobs pass; every prior bit retained. Totals
26,708,857 Ages / 540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52827894364)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52827894344).

Reviewed `9b9f13a` uses actual gallery Link input masks and pending
state08 repositioning. Both TAS jobs pass with exactly unchanged masks.
Fixture-only `4fca390` checks the native masks and real Link dispatch in
the isolated gallery scene; all 20 standard jobs pass, non-fixture
bytes identical to the green TAS tree. Totals remain 26,708,857 Ages /
540,479 Seasons, horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52828729503)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52829695741).

Reviewed `51deb87` compares actual shared detection-helper part allocation,
with both-ROM ray/controller fixtures. Adds 6,100 Ages comparisons, all
classified applicable. Both TAS jobs and all 20 standard jobs pass; every
prior bit retained. Totals 26,714,957 Ages / 540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52830412207)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52830412493).

Reviewed `edd1b17` compares actual Switch Hook chain allocation. Both TAS
jobs pass with 2,298 additional Ages comparisons, all classified applicable.
Fixture-only `62d6665` selects the exact physical item address and retains
all field checks; all 20 standard jobs pass, non-fixture bytes identical
to the green TAS tree. Totals 26,717,255 Ages / 540,479 Seasons, horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52831542604)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52832309480).

Reviewed `13eaf5b` compares actual Somaria block state, collision geometry,
health, animation and push timer in the bound native item. Adds 23,194 Ages
comparisons, all classified applicable. Both TAS jobs and all 20 standard
jobs pass; every prior bit retained. Totals 26,740,449 Ages / 540,479 Seasons;
horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52833050658)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52833050732).

Reviewed `9148424` compares the actual imported King Moblin bomb contact
damage in both active explosion forms. Adds 992 Ages comparisons, all
classified applicable. Both TAS jobs and all 20 standard jobs pass; every
prior bit retained. Totals 26,741,441 Ages / 540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52833842354)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52833842333).

Reviewed `6c481fa` compares actual Bracelet reserved metatile allocation and
clears the held bit on the native throw visit, resolving all 1,242 newly
exposed Ages differences. Adds 4,361 Ages comparisons, all classified
applicable. Both TAS jobs and all 20 standard jobs pass; every prior bit
retained. Totals 26,745,802 Ages / 540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52835452196)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52835452258).

Reviewed `1e027c4` compares actual dungeon signal script wait registers,
including the retained allocation-time conjunction counter. Adds 2,825 Ages
comparisons, all classified applicable. Both TAS jobs and all 20 standard
jobs pass; every prior bit retained. Totals 26,748,627 Ages / 540,479 Seasons;
horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52837247385)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52837247413).

Reviewed `d7df20e` compares the actual Switch Hook chain rendering cycle,
physical identity and intermediate positions. Adds 13,788 Ages comparisons,
all classified applicable. Both TAS jobs and all 20 standard jobs pass;
every prior bit retained. Totals 26,762,415 Ages / 540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52837990953)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52837991023).

Reviewed `c6ae70f` compares actual Somaria movement and throw velocity,
including full fractional XYZ. Adds 6,333 Ages comparisons, all classified
applicable. Both TAS jobs and all 20 standard jobs pass; every prior bit
retained. Totals 26,768,748 Ages / 540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52838797590)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52838797552).

Reviewed `c4ece81` preserves actual normal Link dispatch, source input/menu
masks and held-item drop in the forest soldier script. Native script fixture,
both TAS jobs and all 20 standard jobs pass; both masks unchanged, no route
observations added. Totals 26,768,748 Ages / 540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52839711962)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52839711797).

Reviewed `be13096` compares actual Bracelet throw vertical velocity and
weight gravity through the owning controller, including Smasher. Adds 2,870
Ages comparisons, with 3,668 newly classified applicable observations. Both
TAS jobs and all 20 standard jobs pass; every prior bit retained. Totals
26,771,618 Ages / 540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52841469715)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52841469753).

Reviewed `9a96b01` verifies the original flying tile child allocation byte
through the shared dynamic enemy pool and both-ROM fixtures. Adds 1,785 Ages
comparisons, all applicable. Both TAS jobs and all 20 standard jobs pass;
every prior bit retained. Totals 26,773,403 Ages / 540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52842442368)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52842442304).

Reviewed `55a6b3a` verifies Swoop's original checked room allocation index
and retained enabled byte in the source initialization fixture. Adds 1,862
Ages comparisons, all applicable. Both TAS jobs and all 20 standard jobs pass;
every prior bit retained. Totals 26,775,265 Ages / 540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52843612414)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52843612495).

Reviewed `7383486` and fixture-only `a752656` verify Patch beetle allocation
and conditional puff/enemy admission with both physical pools under pressure.
Adds 1,696 Ages comparisons, all applicable. Both TAS jobs at the exact
runtime parent and all 20 standard jobs at the fixture correction pass;
all nonfixture bytes identical and every prior bit retained. Totals
26,776,961 Ages / 540,479 Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52844426267)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52844912490).

Reviewed `476e434` and fixture-only `c709528` verify the reserved chest
owner, actual mode06 delayed map/compass reward and mode03 rise. Adds
17,304 Ages comparisons; both TAS jobs at the exact runtime parent and
all 20 standard jobs at the fixture correction pass; nonfixture bytes
identical and every prior bit retained. Totals 26,794,265 Ages / 540,479
Seasons; horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52848072041)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52849094667).

Reviewed `8472b8a` verifies Patch's NPC body allocation, state, visibility
and native terrain draw priority. Adds 9,285 Ages comparisons; both TAS
jobs and all 20 standard jobs pass, every prior bit retained. Totals
26,803,550 Ages / 540,479 Seasons, horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52850935254)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52850935245).

Reviewed `0118771` verifies ground treasure grant flags, parameters and
text selectors, mode06 delay and actual Vasu room-item flag behavior.
Adds 14,053 Ages comparisons; both TAS jobs and all 20 standard jobs pass,
every prior bit retained. Totals 26,817,603 Ages / 540,479 Seasons,
horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52853568871)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52853568950).

Reviewed `e98eaea` verifies the explicit native ring allocation override and
encoded inventory grant parameter. Adds one Ages comparison; both TAS jobs
and all 20 standard jobs pass, every prior bit retained. Totals 26,817,604
Ages / 540,479 Seasons, horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52854740746)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52854740760).

Reviewed `f8fbf5c` verifies Buzz Blob state, active behavior timers, motion,
Cukeman form and stun height. Adds 8,554 Ages comparisons; both TAS jobs
and all 20 standard jobs pass, every prior bit retained. Totals 26,826,158
Ages / 540,479 Seasons, horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52855570464)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52855570416).

Reviewed `7e463d7` verifies Link's source state-zero draw flags and retained
collision geometry during falling room arrivals. Adds 4,127 Ages comparisons;
both TAS jobs and all 20 standard jobs pass, every prior bit retained. Totals
26,830,285 Ages / 540,479 Seasons, horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52856485917)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52856485919).

Reviewed `54d0232` and fixture-only `c87bef0` verify normal Link's retained
OAM/collision geometry while an actual minecart or raft owns motion.
Adds 34,054 Ages comparisons. Both TAS jobs pass at the runtime parent
and all 20 standard jobs pass at the fixture correction; all nonfixture
bytes identical and every prior bit retained. Totals 26,864,339 Ages /
540,479 Seasons, horizons unchanged.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52857238295)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52857931584).

Reviewed `3beffd9` verifies the accumulated five coverage batches: retained
mounted and arrival Link registers, source-correct Wing Dungeon collision,
side-view/ice recoil, native item parents (including Shooter's emitted child
relationship), dungeon script counters, key watchers and splash state.
Both TAS jobs and all 20 standard jobs pass at this exact tree. Compared
physical masks retain every prior bit; +143,562 Ages / +789 Seasons
comparisons since `c87bef0`. Totals 27,007,901 Ages / 541,268 Seasons;
269,495 / 7,191 native matched updates and 283,174 / 7,402 display frames
remain unchanged. Zero input, gameplay, RNG, HUD, text or compared slot
mismatches.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52865362342)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52865362246).

The next candidate exposed absolute VRAM-placement differences for dynamic
sprite sheets despite equivalent relative tile selection. The original
`updateTileIndexBaseForAllObjects` preserves the low five tile-offset bits
while adding the new 32-tile residency block. Godot already consumes these
source asset-relative offsets, independently of physical VRAM placement.
Append `sprite_tile_offset` for source-proven dynamic sheets; preserve
`oam_tile_base` and every previously verified strict bit for fixed sheets.
The diagnostic applicability audit counts the semantic offset once, not
both offsets as independent rendering fields. Both `3beffd9` masks have
been migrated by appending one field, verifying byte-for-byte identical
physical mask rows, and retaining the totals 27,007,901 / 541,268.

Reviewed `0da9dd0` verifies villager allocation/state and actual relative
tile selection for dynamically loaded Keese, notes, pupils, sparkles, shadow,
portals and King Moblin minions. Both TAS jobs and all 20 standard jobs pass.
All prior schema-59 migrated mask bits remain present; +106,647 Ages / +0
Seasons comparisons, totaling 27,114,548 / 541,268. Zero input, gameplay,
RNG, HUD, text or compared slot mismatches; unchanged 269,495 / 7,191 native
updates and 283,174 / 7,402 display frames.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52867806869)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52867806687).

Reviewed `3fbbd62` verifies source timewarp Link retention, King Moblin's
small bomb contact descriptor, common-sprite temple-layer tile selection,
unindexed possession enemy allocation and real Flying Tile spawner placement.
Both TAS jobs and all 20 standard jobs pass at the exact tree. Every prior
physical mask bit remains present; +90,908 Ages / +1,324 Seasons comparisons,
totaling 27,205,456 / 542,592. Zero input, gameplay, RNG, HUD, text or compared
slot mismatches; unchanged 269,495 / 7,191 native updates and 283,174 / 7,402
display frames.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52869650527)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52869650535).

Reviewed `71dafbf` verifies villager and Armos allocation, dance appearance,
moving side-view platform phase and native freeze admission, Vasu shop
workers, Tuni Nut and terminal sparkle rendering, Goron animation base and
real Remote Maku wait cursors. Both TAS jobs and all 20 standard jobs pass at
this exact tree; all earlier physical mask bits remain present. +114,739 Ages
/ +766 Seasons, totaling 27,320,195 / 543,358 comparisons. Zero input, gameplay,
RNG, HUD, text or compared slot mismatches. Unchanged 269,495 / 7,191 native
updates and 283,174 / 7,402 display frames.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52873867747)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52873867736).

Reviewed `3ad449a` verifies actual state01 register retention under the
source palette/scroll gates before forced request selection, Shadow Hag
and Big Bang physical part allocation, the boss-key mirror and shared
dungeon title actor. Both TAS jobs and all 20 standard jobs pass at this
exact tree; every prior strict bit is present. +41,869 Ages / +0 Seasons
comparisons, totaling 27,362,064 / 543,358. Zero input, gameplay, RNG, HUD,
text or compared slot mismatches. Unchanged 269,495 / 7,191 native updates
and 283,174 / 7,402 display frames.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52874723732)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52874723726).

Reviewed `4f5171e` verifies native arrival gates, first restricted guard
visit, full outgoing moving-orb visibility byte, reserved non-tile throws
(including Dimitri), Gasha tree parts and falling-rock debris. Both TAS
jobs and all 20 standard jobs pass at this exact tree; all bits from
`3ad449a` and the preceding provisional green TAS `6dfb2b5` remain present.
+94,767 Ages / +0 Seasons comparisons, totaling 27,456,831 / 543,358.
Zero input, gameplay, RNG, HUD, text or compared slot mismatches. Unchanged
269,495 / 7,191 native updates and 283,174 / 7,402 display frames.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52880252592)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52880252582).

Reviewed `c9d384a` verifies keyhole, room flag mirror, Mermaid boss key,
portal reveal, placed Triforce stone, waterfall restricted state-zero
admission, Patch broken item/cart ownership, Ralph physical slot and shared
boss shadow ground Z. Both TAS jobs and all 20 standard jobs pass at this
exact tree, every preceding reviewed mask bit remains present. +33,805 Ages
/ +0 Seasons comparisons, totaling 27,490,636 / 543,358. Zero input, gameplay,
RNG, HUD, text or compared slot mismatches. Unchanged 269,495 / 7,191 native
updates and 283,174 / 7,402 display frames.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52883366070)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52883366044).

Reviewed `79c725a` verifies actual Octogon placed-body allocation and
combat counters/origin, the physical ground height of placed and temporary
time portals, conditional boy admission, and retained outgoing Goron dancer
script latch/continuation. Both TAS jobs and all 20 standard jobs pass at
this exact tree; all preceding strict mask bits remain present. +37,727
Ages / +0 Seasons comparisons, totaling 27,528,363 / 543,358. Zero input,
gameplay, RNG, HUD, text or compared slot mismatches. Unchanged 269,495 /
7,191 native updates and 283,174 / 7,402 display frames.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52885123933)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52885123918).

Reviewed `4963d8b` verifies the additional shared seed and enemy allocations,
placed vine and water pushblock, Patch manager's physical hole-event dispatch,
merchant/bush ownership, Goron statues, escort and villager admission, puzzle
watchers, Cucco replacement and fairy/boss-death allocation lifecycles. Both
TAS jobs and all 20 standard jobs pass at this exact tree; all preceding
reviewed mask bits remain present. +34,106 Ages / +0 Seasons comparisons,
totaling 27,562,469 / 543,358. Zero input, gameplay, RNG, HUD, text or compared
slot mismatches. Unchanged 269,495 / 7,191 native updates and 283,174 / 7,402
display frames. [TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52889001492)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52889001496).

Reviewed `91d70e1` verifies the packed water arrival, physical shop reservation,
actual family and minecart scripts, both-game pregame owners, original hardcoded
Maku arrival mode, volcanic part and lightning allocations, actual shared
Essence script waits, Maku palette continuation and Nayru's retained normal
Link dispatch. Both TAS jobs and all 20 standard jobs pass at this exact
tree; every previously reviewed mask bit remains present. +97,370 Ages /
+8,348 Seasons comparisons, totaling 27,659,839 / 551,706. Zero input,
gameplay, RNG, HUD, text or compared slot mismatches. Unchanged 269,495 /
7,191 native updates and 283,174 / 7,402 display frames.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52895179481)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52895179489).

Reviewed `e6e0d4a` verifies the actual Seasons dance handoff visibility
and retained cutscene motion, Nayru's normal movement, placed room actors,
shared Moblin and Cheep Cheep state, companion tutorials, dungeon pattern
and sensor ownership, and imported target-cart placement. Both TAS jobs
and all 20 standard jobs pass at this exact tree after the isolated
dependency-download TLS retry; every prior reviewed mask bit is retained.
+21,724 Ages / +5,008 Seasons comparisons, totaling 27,681,563 / 556,714.
Zero input, gameplay, RNG, HUD, text or compared slot mismatches.
Unchanged 269,495 / 7,191 native updates and 283,174 / 7,402 display frames.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52899494540)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52899494547).

Reviewed `e3ce2b6` verifies normal Link palette-dispatch admission,
source-backed room-load handoffs, family and ordinary placed interactions,
simulated-input and Tokay ID boundaries, actual shared projectile allocation,
and real source state of the gallery, volcano, pattern key and rescue actors.
Both exact TAS jobs and all 20 standard jobs pass; every prior mask bit is retained.
+63,439 Ages / +8 Seasons comparisons, totaling 27,745,002 / 556,722.
Zero input, gameplay, RNG, HUD, text or compared slot mismatches.
Unchanged 269,495 / 7,191 native updates and 283,174 / 7,402 display frames.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52903305566)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52903305397).

Reviewed `73168f5` verifies actual Pumpkin Head carry enable-bit retention,
ordinary Hardhat/Spark/NPC placement, Bari and Shadow Hag child allocation,
Clink and Octogon splash lifecycles, Link wall-probe/forced movement,
Beamos beams, Giant Ghini and Wallmaster allocation, and Palace/Mermaid interactions.
Both exact TAS jobs and all 20 standard jobs pass; every prior mask bit is retained.
+15,227 Ages / +0 Seasons comparisons, totaling 27,760,229 / 556,722.
Zero input, gameplay, RNG, HUD, text or compared slot mismatches.
Unchanged 269,495 / 7,191 native updates and 283,174 / 7,402 display frames.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52908561911)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52908561778).

Reviewed `d59f2f0` preserves the actual admitted Link forced state through
room reveal and mounted motion, expands conditional NPC and companion
identity, and records actual source Ghini and counted script enemy allocation.
Both exact TAS jobs and all 20 standard jobs pass; every prior mask bit is retained.
+4,291 Ages / +0 Seasons comparisons, totaling 27,764,520 / 556,722.
Zero input, gameplay, RNG, HUD, text or compared slot mismatches.
Unchanged 269,495 / 7,191 native updates and 283,174 / 7,402 display frames.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52910148807)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52910148796).

Reviewed `e2e1cb8` verifies the actual Ralph/sword physical slot update
order and Link's terminal entrance-walk motion and adjacent-wall retention.
Includes additional sword poke, shovel debris, Somaria, enemy death
allocation, reserved key door, sarcophagus, raft and placed NPC coverage.
Both exact TAS jobs and all 20 standard jobs pass; every prior mask bit is retained.
+11,746 Ages / +0 Seasons comparisons, totaling 27,776,266 / 556,722.
Zero input, gameplay, RNG, HUD, text or compared slot mismatches.
Unchanged 269,495 / 7,191 native updates and 283,174 / 7,402 display frames.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52913800830)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52913800809).

Reviewed `6261647` verifies shared exclamation-mark allocation and lifetime,
actual remote Maku unentered wait-command cursor, Keese allocated stun,
companion preset and pending event actor admission, with source-backed
phase classification. Both TAS jobs and all 20 standard jobs pass;
every previous mask bit is retained.
+1,352 Ages / +0 Seasons comparisons, totaling 27,777,618 / 556,722.
Zero input, gameplay, RNG, HUD, text or compared slot mismatches.
Unchanged 269,495 / 7,191 native updates and 283,174 / 7,402 display frames.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52915576235)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52915576276).

Reviewed `bbfe7f6` verifies imported source villager script-entry cursors,
Raftwreck lightning, shared key sprites and Moblin flags, gallery debris
initialization, pirate ship allocation and actual delayed reward position.
Both exact TAS jobs and all 20 standard jobs pass; every prior mask bit is retained.
+2,201 Ages / +0 Seasons comparisons, totaling 27,779,819 / 556,722.
Zero input, gameplay, RNG, HUD, text or compared slot mismatches.
Unchanged 269,495 / 7,191 native updates and 283,174 / 7,402 display frames.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52917603202)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52917603224).

Reviewed `d223c70` verifies retained Graceful Goron input latch, actual
movable Triforce stone push counter, King Moblin's retained bomb address
and shared scanner allocations, with diagnostic phase classification.
The frontend diagnostic is guarded before Link initialization.
Both exact TAS jobs and all 20 standard jobs pass; every prior mask bit is retained.
+200 Ages / +0 Seasons comparisons, totaling 27,780,019 / 556,722.
Zero input, gameplay, RNG, HUD, text or compared slot mismatches.
Unchanged 269,495 / 7,191 native updates and 283,174 / 7,402 display frames.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52921214720)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52921214668).

Reviewed `0d67ee3` incorporates native warp source state, Hook text and
motion admission, actual actor and path handoff, underwater and water-pushblock
physical registers. Both exact TAS jobs and all 20 standard jobs pass;
all previous strict mask bits (including the intermediate ddf6f55 TAS
artifact) are retained. +39,903 Ages / +0 Seasons comparisons from the
last fully reviewed floor, totaling 27,819,922 / 556,722.
Zero input, gameplay, RNG, HUD, text or compared slot mismatches.
Unchanged 269,495 / 7,191 native updates and 283,174 / 7,402 display frames.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52929193950)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52929193889).

Reviewed `5f21a8f` verifies known Link body registers during Hook/raft,
actual boss intro masks with version-owned cancellation, Maku source fade,
and original timewarp destination state. Both exact TAS jobs and all 20
standard validation jobs pass, with every prior coverage bit retained.
+20,205 Ages / +0 Seasons comparisons, totaling 27,840,127 / 556,722.
Zero input, gameplay, RNG, HUD, text or compared slot mismatches.
Unchanged 269,495 / 7,191 native updates and 283,174 / 7,402 display frames.
The diagnostic applicability audit separately classifies actual visible
object rendering attributes; it neither changes nor weakens strict masks.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52932197163)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52932197204).
Reviewed `f7f76c1` verifies original portal source and mounted scroll
retention, Vire's actual disable-mask ownership, and imported Seasons
troupe/imprisonment palettes. Both exact TAS jobs and all 20 standard
validation jobs pass, with every prior coverage bit retained.
+3,289 Ages / +22,851 Seasons comparisons, totaling 27,843,416 / 579,573.
Zero input, gameplay, RNG, HUD, text or compared slot mismatches.
Unchanged 269,495 / 7,191 native updates and 283,174 / 7,402 display frames.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52934281188)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52934281176).

Reviewed `4f68d8c` imports and checks actual shared enemy render attributes
and visible priority/terrain effects, with both-game native fixtures.
Both exact TAS jobs and all 20 standard validation jobs pass, with
every prior coverage bit retained. +98,482 Ages / +0 Seasons comparisons,
totaling 27,941,898 / 579,573. Zero input, gameplay, RNG, HUD, text or
compared slot mismatches. Unchanged 269,495 / 7,191 native updates and
283,174 / 7,402 display frames.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52935325349)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52935325340).

The Ages seed origin is now a separate strict semantic field. The pinned masks
were migrated by appending that field with every new bit initially zero; the
entire existing binary row stream is unchanged. The native Ages seed handler
uses ITEM $20-$24's subtype only as zero (Satchel) or nonzero (Shooter); its
nonzero value comes from incidental register C in the parent dispatch. A
matching live seed identity can additionally use this exact semantic field.
All previously compared raw subtype bits remain strict, and a supplied raw
subtype conflict still prevents payload admission. Seasons' Slingshot subtype
selects a real angle offset and is not normalized by the clone.

Reviewed `076776c` expands actual source-admitted object state and renderer
comparisons, including the semantic Ages seed launch origin. Portal entry now
runs in its physical interaction visit, immediately copying Link's position
and retiring its slot before later interactions, as the original does.
Both exact TAS jobs and all 20 standard validation jobs pass, with every prior
strict comparison retained. +796,455 Ages / +1,528 Seasons comparisons,
totaling 28,738,353 / 581,101. Zero input, gameplay, RNG, HUD, text or compared
slot mismatches. Unchanged 269,495 / 7,191 native updates and 283,174 / 7,402
display frames. Classified applicable coverage: Ages 18,767,935 / 18,881,822,
with 110,161 gaps and 3,726 identity-blocked; Seasons 485,194 / 485,194.
Unclassified observations are not represented as verified or inapplicable.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52949134403)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52949134299).

Reviewed `726fa6d` checks further source-owned enemy, part, and interaction
renderer state. The original Gel landing priority and mimicked cover damage
palette are rendered by the actual game systems. Both exact TAS jobs and all
20 standard jobs pass; every prior strict comparison retained. +67,770 Ages /
+0 Seasons comparisons, totaling 28,806,123 / 581,101. Zero input, gameplay,
RNG, HUD, text or compared slot mismatches. Unchanged 269,495 / 7,191 native
updates and 283,174 / 7,402 display frames. Classified applicable coverage:
Ages 18,835,537 / 18,881,822 with 42,559 gaps and 3,726 identity-blocked;
Seasons 485,194 / 485,194. Unclassified observations remain unclassified.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52957041688)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52957041684).

Reviewed `25121f9` consolidates actual graphics, physical identity and source
warp retention. The seven rendering differences detected by the previous
candidate were corrected in the Pumpkin Head ghost's protection palette and
Comedian's real interaction admission. Exact TAS and all 20 standard jobs
passed; every prior strict bit retained. +37,707 Ages / +0 Seasons comparisons,
totaling 28,843,830 / 581,101. Zero input, gameplay, RNG, HUD, text or compared
slot mismatches. Unchanged 269,495 / 7,191 native updates and 283,174 / 7,402
display frames. Classified applicable coverage: Ages 18,864,525 / 18,881,822,
17,297 missing and no known applicable identity-blocked; Seasons 485,194 /
485,194. Unclassified observations remain separate.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52962803824)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52962803814).

Reviewed `e60fece` consolidates actual source-owned enemy, part, and
interaction renderer fields and walking-warp draw retention. Both exact TAS
jobs and all 20 standard jobs passed; every prior strict bit retained.
+10,623 Ages / +0 Seasons comparisons, totaling 28,854,453 / 581,101. Zero
input, gameplay, RNG, HUD, text or compared slot mismatches. Unchanged
269,495 / 7,191 native updates and 283,174 / 7,402 display frames.
Classified applicable coverage: Ages 18,875,055 / 18,881,822 with 6,767
missing and no known applicable identity-blocked; Seasons 485,194 /
485,194. Unclassified observations remain separate.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52966048597)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52966048618).

Reviewed `008f33e` consolidates actual source-owned draw, collision and
placement lifetimes. Both exact strict TAS jobs pass; every prior strict bit
is retained. +7,671 Ages / +0 Seasons comparisons, totaling 28,862,124 /
581,101, with zero input, gameplay, RNG, HUD, text or compared slot
mismatches. Unchanged 269,495 / 7,191 native updates and 283,174 / 7,402 display
frames. Source-classified applicable coverage: Ages 18,881,304 / 18,881,822
with 518 gaps and no known applicable identity-blocked; Seasons 485,194 /
485,194. Unclassified observations remain separate. The standard validation
run exposed a stale Spirit's Grave fixed head-priority assertion; its
source-relative replacement passed the local dungeon and native exposure
fixtures before this mask was pinned. The next exact standard CI run is
required before promoting the revised branch as fully green.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52972529294)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52972529308).

Reviewed `803c8bc` consolidates actual Link freeze, recoil and WALK ownership,
source reaction flags, Pumpkin Head held/death rendering, script continuations
and Spiny rendering. Exact strict TAS and all 20 standard jobs green, including
Spirit's Grave; 230 harness tests also pass. No previously verified bit lost.
+13,070 Ages / +0 Seasons comparisons relative to the preceding joint-green
checkpoint (`e60fece`); +5,399 Ages relative to `008f33e`. Totals 28,867,523 /
581,101. Zero input, gameplay, RNG, HUD, text or compared slot mismatches;
unchanged 269,495 / 7,191 native matched updates and 283,174 / 7,402 display
frames. Source-classified applicable coverage: Ages 18,881,681 / 18,881,822
with 141 known gaps and zero known applicable identity-blocked; Seasons
485,194 / 485,194. Unclassified inventory remains separate.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52974703756)
and [standard validation](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52974703722).

Reviewed exact `392b70f815f2c6b8534ccc4d8bfa332b2f0b53eb` masks, schema 60.
Both original published routes passed without losing any prior reviewed mask bit.
Ages 28,867,573 (+50); Seasons 581,485 (+384). Zero input, gameplay, RNG,
HUD, text or compared slot mismatches. Same 269,495 / 7,191 native matched
updates and 283,174 / 7,402 display frames. Source-classified applicable
Ages 18,881,715 / 18,881,822 with 107 known gaps and zero applicable identity
blocked; Seasons 485,194 / 485,194. Unclassified inventory remains separate.
Artifact ZIP digests verified; reviewed Ages mask SHA-256
`1615516a644130fd832ebe02bb7d36d7c23b9c991bad40124320801b1fddb6a7`, Seasons
`75095e5844cb00d8a7e8dc1d9baa1edc7b9900a227ac42bb88491ef2483986aa`.
[TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52976906806)
and [all 20 standard jobs](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52976906807)
passed, as did all 230 TAS harness tests.

Reviewed exact `58274fcaa1ae9923991e2776031359c42e3b4393` masks, schema 60.
Ages 28,867,630 (+57); Seasons 581,485 (unchanged); no prior reviewed bit lost.
Zero compared input, gameplay, RNG, HUD, text or slot mismatches: unchanged
269,495 / 7,191 native matched updates and 283,174 / 7,402 display frames.
Ages classified applicable 18,881,867 / 18,881,930, 63 known gaps, zero
applicable identity blocked; 108 newly classified from source coverage.
Seasons 485,194 / 485,194. Unclassified inventory remains separate.
Ages reviewed mask SHA-256 `ed2ef297df11b78dda6cff0b35acc7cfe727e4adf18d57cd705a71c7a2d9ed4`.
Exact [TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52981927604)
and [all 20 standard jobs](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52981927580)
passed, as did all 230 TAS harness tests.

Reviewed exact `8c023fc10ea2792fe6beb57c6d848ae270b02a4d` masks, schema 60.
Ages 28,868,830 (+1,200), Seasons 581,485 (unchanged); all previous bits
retained. Zero compared input, gameplay, RNG, HUD, text or slot mismatches,
same 269,495 / 7,191 native updates and 283,174 / 7,402 display frames.
Ages applicable 18,881,914 / 18,881,930, 16 known missing; Seasons
485,194 / 485,194. Unclassified inventory remains separate.
Ages reviewed SHA-256 `7d821cbed2f0372cec133f985ea041157f90f4e24b51d48bab81d010347a90e4`.
Exact [TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52985852019)
and [all 20 standard jobs](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52985852029)
passed, as did 230 harness tests.

Reviewed exact `07871be838dbc173393744398b5665048c29295e` masks, schema 60.
Ages 28,868,855 (+25), Seasons 581,485 (unchanged); all previous bits retained.
Zero compared input, gameplay, RNG, HUD, text or slot mismatches; unchanged
269,495 / 7,191 native matched updates and 283,174 / 7,402 display frames.
The final known applicable gaps are closed: Ages 18,881,930 / 18,881,930,
Seasons 485,194 / 485,194; both have zero known missing or applicable
identity-blocked observations. This is coverage of the source-classified
applicable observations on the supported published routes, not every raw
object byte or every game path. Unclassified Ages 56,825,862 plus 50,820
identity-blocked unclassified; Seasons 1,393,259. Unknown does not mean unused.
Ages reviewed SHA-256 `e8b75e0bc3535eda29248380ee3e6f57f307620c820fdde23673b8e50208e089`.
Exact [TAS](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52988928140)
and [all 20 standard jobs](https://github.com/SHOEGAZEssb/ooa-godot/actions/runs/52988928135)
passed, as did all 230 TAS harness tests.
