# Rewrite parity checklist

Use the [main-branch baseline at 06d8e69](https://github.com/SHOEGAZEssb/ooa-godot/tree/06d8e695ece19c5e461c019134a262426b19218f)
to identify features that must not disappear. Use the supported ROMs to
resolve behavioral disagreements. This is a migration checklist, not a
claim that all features in the two original games are in scope.

| Area | Rewrite evidence still required |
| --- | --- |
| Source content | Physical layout tables match both pinned ROMs. Finish logical admission, substitutions and warp destinations beyond the two entrance cases. |
| Graphics and sound | Two entrances render static backgrounds across 12 states, plus the spring Temple Remains east and south destinations and the opened Ages Maku–Lynna passage. The first two large Ages Maku Path rooms match the full native backgrounds across overlapping viewports. That three-room route also renders verified Link idle, walking and wall-pushing poses. Add multi-object OAM order, per-tick background and palette updates, broader scroll/fade, HUD, music and SFX. |
| Input, movement and terrain | D-pad decoding, ordinary walking and fixed-tick traces through the default Maku Tree and Temple Remains maps match both ROMs. The 12 collision captures include native room load changes, and 10,752 additional scans per ROM cover special terrain stripes and mixed maps. Dry-land screen-edge clamps and transition requests also match both ROMs. Controllable spring Seasons $0014↔$0015 and $0014↔$0024 routes match native approaches, scroll timing, arrivals, ordinary wall-pushing, ordinary pit fall/recovery, and two-way stair walking. The rescued Ages Maku Tree–Lynna City round trip matches the native edge warp and both respawn positions. The Lynna west door now connects to the first Maku Path room and back, including native stair speed, arrival and re-entry suppression. The next Maku Path room supports both native 44-tick vertical scrolls. Add loading presentation, other destination routes, terrain state transitions and speed variants; prove main’s broader route coverage. |
| Native objects, combat and items | The first southern-room Darknut preview reproduces its slot, spawn position, seasonal admission, plus its first eight body-and-sword poses and seeded patrol/pursuit traces. The Darknut body and sword now damage and knock back Link with verified priority and protection. Link’s basic L1 tap swing can damage the Darknut from behind or clash with its sword, matching native timing in both fixtures. The Darknut’s lethal recoil, original smoke and recent-room defeat flag match a native fixture. Add held and charged attacks, death audio, random drops and kill counters, broader lifetime and slot order, shared RNG use, items, and the rest of main's object scenarios. |
| Menus and save state | The Maku Road arrival sets the dungeon checkpoint in memory. Prove boot, file selection, pause, map, inventory, death, saves and reloads. Get an explicit compatibility decision before touching old saves. |
| Story and world progress | Map main's Ages and Seasons coverage ledgers to individual routes and externally observed tests; include NPCs, scripts, cutscenes, dungeons and checkpoints. Rescued Maku flower admission, idle display and removal match two story states. State 4 ordinary advice and the Maku Road entrance title are playable. Add the remaining advice states, faster reveal, and the general dialogue/script engine. |
| Packaging and release | Verify the existing supported launch, CI and export scenarios before any cutover. Leave main's workflow and tags alone meanwhile. |

Add paired ROM traces before labeling a behavior shared. Exercise Godot's
entry point after every integrated slice. A local fixture, a screenshot,
and a build of the rewrite are not substitutes for main's route coverage.
