# Data import

Shared producers resolve tables, graphics and instruction streams against each
game's compiled symbols. Preserve bank and case when resolving labels, source
order and fallthrough when decoding tables, and destination bank and upload
order when composing graphics. Bind consumers to the selected pack. A common
handler can use different IDs, table extents or asset encodings in each game.

## Offline import

The project import builds `assets/offline.contract` from the reference packs
and compiled symbols. The index records the expected ZIP size and SHA-256,
ROM offsets, source locations, actor and message identifiers, graphics
descriptors and script handlers. The C# readers in
[`Formats`](../src/Infrastructure/Setup/Formats/) run at build time and in
Godot. They decode the cartridge data, including message bodies, script
operands, animation frames, layouts, graphics and audio. Source-only names,
port rules and the shared [command vocabulary](../tools/import_oracles/Shared/CommandVocabulary.tsv)
provide information absent from the ROMs. Review the index and engine
alongside the package contents before approving a release.

The compiler rejects any missing, extra or mismatched output before writing
the contract. For indexed PNGs and their CPU copies it compares the palette
and inflated scanlines, allowing compression differences. The headless
installation regression independently compares decoded pixels. Import
verification compares two builds of the index and checks that adding an
unsupported reference file blocks compilation.

At setup, both inputs must match known SHA-256 values. The Seasons cartridge
and pinned build differ in unused padding and the global checksum. Setup
normalizes these in memory and checks the resulting build hash, preserving
the selected file byte for byte when making a private copy. Setup builds a
sorted ZIP with fixed timestamps. It must match the contract digest before
Godot can mount it at
`res://assets/oracle/`. The digest changes when the required archive changes.
The [development guide](development.md#offline-setup) describes installation.

## Boundary

The importer converts the supported ROM and `oracles-disasm` sources into
address-independent runtime assets in game packs under `assets/oracle/`.
Dungeon floor layouts and metadata use one importer for both games,
checked against their compiled native pointers and property bytes. Each pack
has its own table manifest; table/cache identity includes the full pack path.
The `common` pack contains normalized engine contracts and source tables whose
compiled bytes are checked against both supported ROMs before sharing them.
Production runtime
code consumes those assets and never opens assembly files.

Sign and chest producers follow each game's compiled group pointers, including
aliased groups, and verify every source row and terminal byte against the ROM.
They resolve text aliases, page commands, treasure properties and BCD amounts
from the selected pack. Shared runtime readers validate their schemas; native
table extents belong to the importer and independent ROM regressions.

Dialogue reference expansion shares one execution-order resolver: calls retain
their return suffix, jumps terminate it, and physical fallthrough follows the
imported entry boundary. Preserve positions and formatting through expansion;
dynamic calls remain with their runtime owner. Script stages use the shared
command compiler for ordinary operations and explicit bindings for native
helpers, retaining source-specific guards and copied-WRAM jump timing.

Room object streams preserve source order and conditional pointers. Project
placement metadata from the same instructions the runtime dispatches. Accept
an apparent no-op only when its compiled semantics are known.

The output root must contain only current generated packs and Godot import
metadata. When changing the pack layout, start with an empty output directory
and regenerate; preserve or remove obsolete generated output directly rather
than adding legacy cleanup behavior to the importer.

The `external/oracles-disasm` submodule pins the vanilla `master` disassembly
at the supported reference revision, `842c5649b63f5b6fae8ffd55f80f45f86e9c10e7`.
Initialize it with `git submodule update --init --recursive`. This default path
is relative to the project root and resolved from the script's location
regardless of the working directory. Keep the pinned revision for reproducible
imports; updating it requires reviewing generated differences and rerunning
verification. `external/.gdignore` keeps source assets outside Godot's resource
scan and exports.
The import submodule is never built or modified. Without `-Rom`, the shared
ROM resolver builds separate checkouts using `tools/rom-build/ages.json` and
`tools/rom-build/seasons.json` and caches verified images under `.cache/oracle-rom/`.
Both games require matching assembler symbol files: script addresses and
shared WRAM bindings come from assembled labels rather than address comments.
The ROM-build revision
is intentionally independent of the import revision, matching the proven CI
recipe. A warm cache requires no build tools or network; concurrent callers
share a build lock, and failed builds are retained for diagnostics without
publishing an unverified image. `hack-base` is not a supported input: its
expanded tilesets and CROSSITEMS behavior differ from the original game.

Vanilla shared layout headers are resolved into per-tileset mapping/collision
files, and clean-ROM main and unique graphics uploads compose each atlas in
original order. Room-dependent cliff palette changes remain in the room loader,
where the effective tileset flags and active room byte are available.
Expand shared room and dungeon-layout labels for every alias.

The stable entry point validates the clean US ROM before doing any work:

```powershell
& .\tools\import_oracles.ps1
& .\tools\import_oracles.ps1 -Rom 'D:\roms\ages.gbc' -Disassembly 'D:\src\oracles-disasm'
```

Expected MD5: `C4639CC61C049E5A085526BB6CAC03BB`. An explicit `-Rom` bypasses
the builder and cache but must pass the same size and hash checks. A different
ROM must fail; bank addresses and source data are not interchangeable.

Seasons uses the pinned WLA rebuild hash in `tools/rom-build/seasons.json`.
The upstream disassembly's README documents that WLA builds differ from the
Seasons cartridge hash in unused space. `-SeasonsRom` overrides that image;
the matching pinned symbol file is still resolved for import. An Ages `-Rom`
override therefore does not remove the Seasons build/cache requirement.

The generated `common/metadata/wram_fields.tsv` binds each source symbol to its
address in each game. Shared typed save/runtime access uses the symbol and an
explicit array offset; missing game-specific fields read as unowned and reject
nonzero writes. Native scripts retain physical addresses. Runtime snapshots
retain their game and reject cross-game restoration before changing memory.
Graphics uploads
past an individual source image's end use the pinned ROM's actual adjacent
bytes; they must not be padded or silently truncated.

On Linux, install PowerShell 7, the .NET 10 SDK and the ROM build dependencies
listed in [Development](development.md#requirements), then invoke the same entry
point with `pwsh -NoProfile -File tools/import_oracles.ps1`. ROM and disassembly
overrides accept native Linux paths. Windows PowerShell 5.1 remains supported.

## Import organization

`tools/import_oracles.ps1` is the authoritative ordered list of import stages
and their `ImportStageContract` declarations. `tools/import_oracles/` contains
`Shared/` infrastructure/normalization and per-game feature stages. The Ages
source configuration supplies the clean-US assembly symbols explicitly;
`tools/OracleImporter/` contains the typed assembly source model and shared
parsing infrastructure. A producer may read common assembly while binding
game-specific tables; that does not make its whole stage game-independent.
Sprite names can identify different artwork in each game. Resolve these names
against the selected game's directory, then common graphics.

Keep data for shared mechanics independent of game-specific story or ability
tables. Each producer resolves the assets for its own game.

Each stage declares its variable and helper inputs and outputs and runs in its
own PowerShell module scope. The runner supplies only declared inputs and common
helpers, rejects unbound variables, and publishes only declared outputs. Exported
helpers retain their owner's private bindings and functions in each worker.
Treat exported input collections as immutable. Clone a table before extending
it for one consumer. Declare dependencies on generated files in
`Shared/Invoke-ParallelImport.ps1` alongside the scheduler. A stage cannot
consume another stage's locals merely because it ran earlier. Put new data in the
stage that owns the source domain; add a stage only when it has a distinct
ownership boundary.

The assembly source repository is the only component allowed to read `.s`
files. It retains ordered nodes, aliases, source spans, and actionable parse
errors. Feature importers interpret those nodes; they should not rebuild ad hoc
regex parsers over raw lines when the shared model can represent the syntax.
Files are parsed independently, so the configured clean-US symbol set also
includes the `ENABLE_US_BUGFIXES` symbol derived by `constants/common/version.s`.
Scoped structured queries select exactly one active label definition for that
configuration and stop at the next active label boundary. Inactive definitions
remain available through the source metadata; they do not truncate compiled
table or instruction queries. Two active definitions are still an error.

## Generated-data contract

Generated outputs are deterministic build artifacts, not hand-maintained
content. Every table or binary format must have:

- one owning importer stage and one runtime reader;
- stable source order unless the original format defines another order;
- a schema version or exact length contract;
- strict parsing of IDs, widths, sentinels, aliases, and duplicate keys;
- source-aware diagnostics that identify the original path, label, row, or
  address;
- an entry in the generated-table manifest when applicable.

Use the shared generated-table writer and reader for TSV data. Preserve empty
cells and escaping; do not split rows independently in feature databases.
Treasure-object rows retain the original flags byte as well as the item,
parameter, text and graphics. Native producers derive spawn mode, grab mode
and room-item marking from that byte; receiving an item is not sufficient
evidence for substituting another presentation or persistence policy.
Generated tables and verification manifests use UTF-8 without BOM and LF
newlines. Generated opaque grayscale PNGs use the importer host's portable
writer, with stored DEFLATE blocks to keep Windows and Linux output identical.
Tile placement, shade inversion and dimensions remain owned by their import
stages; no platform image API or external image package is required.
Binary readers validate exact expected byte counts or explicit format versions.
Packaged binary inputs and schema-neutral TSV tokens are cached for the session
and can be prepared by the startup I/O worker. Binary consumers receive copies,
so live layouts cannot modify the cached inputs. Parsed tables are retained by
their complete schema contract; first use still validates manifest hashes,
versions, headers, key rules and row counts. Changing generated files requires
restarting the running game.
When a format changes, update its importer, runtime reader, manifest expectation,
and regression in the same change.

Generated paths are runtime APIs. Rename or remove one only after updating all
readers and validations. Never repair an output in `assets/oracle/` directly.

## What to import

Import source facts that the runtime needs to reproduce behavior: ordered
placements, tables, constants, animation/OAM data, state predicates, script
commands, and source identity. Keep procedural behavior in runtime code when
the original behavior is a handler or state machine rather than data.

Prefer typed records over clone-side inference. For example, import the exact
predicate operands that control an interaction instead of importing a vague
`visible` boolean derived for one save state. Conversely, do not encode a C#
state machine as a huge generated instruction table unless the original is
itself a script stream.

Unsupported source input must stop import or startup with actionable context.
Do not silently drop an unknown directive, command, object, treasure mode, or
table branch.

Animation labels are entry points, not implicit terminators. Trace whether the
handler keeps advancing a stream across the next label or stops on a frame
parameter/held pose. Executed fallthrough must retain its following frames and
interior loop target; a one-time intro must not repeat on subsequent loops.
An animation parameter such as `$ff` signals its caller; preserve a following
loop when the handler continues animating instead of deleting the object.
The enemy-definition importer accepts the traced animation indices that require
this complete stream, separately from its existing declaration-bounded records.

## Adding or changing imported behavior

1. Trace the source table, pointer aliases, consumers, and original ordering.
2. Decide which stage owns the records and whether the shared source model
   needs a new syntax capability.
3. Define the smallest typed output schema that preserves required source
   identity and semantics.
4. Add strict importer checks, including malformed and unsupported cases.
5. Update the runtime reader and reject stale versions, counts, or operands.
6. Add importer/unit coverage and a gameplay validation that consumes the real
   generated data.
7. Regenerate assets and review every unexpected output change.
8. Prove deterministic output:

```powershell
& .\tools\verify_oracle_import.ps1
```

The verification script runs ownership checks and importer tests, builds the
importer once, then checks byte parity using two concurrent import processes.
The default schedule refreshes `assets/oracle/`. A serial reference import
writes to a fresh temporary directory. Each process owns its source cache.
Existing non-generated files in `assets/oracle/` must not be present (Godot
`.import` metadata is ignored), since they would fail parity with a fresh import.
Use `-Workers 1` to check two consecutive imports into `assets/oracle/` instead.
CI passes `-RequireParallel` to the verifier. This requires PowerShell running
on .NET 10 or later and requests two stage workers for the first import and
one for the reference. Each process must report its actual scheduler exactly
once before the verifier accepts byte parity. This check also applies when
the two imports run consecutively.
`-TimeoutSeconds` defaults to 600 per worker batch; zero disables the deadline,
as used in CI. ROM cache-lock waits likewise accept `-LockTimeoutSeconds 0`.
Failures retain logs and
manifests at the printed temporary path; successful runs clean them up.

The importer accepts `-OutputDirectory` for isolated output and `-SkipBuild`
when the optimized Debug importer host has already been built. Normal imports
still build the host and write to `assets/oracle/` by default. `-Profile` prints
individual stage and cache-check timings; every successful invocation reports
its total time and whether it generated assets or reused a verified import.

On PowerShell running .NET 10 or later, the importer schedules independent
stages on up to four workers by default. Use `import_oracles.ps1 -Workers 1`
for declaration order. Older shells run serially through the .NET source host.
The verifier's `-Workers` parameter controls the number of import processes.
Parallel imports merge cutscene streams in declaration order. If multiple
stages publish the same path, the last declared producer wins. Use the
shared generated-file writers for all such paths. Stage timings overlap.

Unchanged imports can reuse a completed result recorded under
`.cache/oracle-import/`. Reuse requires matching content hashes for the ROM,
disassembly inputs (including graphics, binary files and properties), importer
code, selected symbols, all linked source files, compiled host, build configuration and
PowerShell/.NET execution environment.
Every generated output is also checked for content and presence; unexpected
files invalidate reuse. Godot `.import` metadata is excluded. An output lock
prevents concurrent imports from owning the same destination, and cache metadata
is published atomically only after success and a second input fingerprint check.
Missing, changed or corrupt cache data triggers complete generation.

Use `-Force` to execute every stage even when inputs and outputs match:

```powershell
& .\tools\import_oracles.ps1 -Force -Profile
```

The import verifier always forces both complete imports, including its serial
mode. Cache reuse does not replace stage/schema checks or deterministic-output
verification. The typed source host owns indexed node-range and source-line
queries, preserving active branches, source order and occurrence selection.

Finish with the normal build and full headless suite from
[Validation](validation.md).

## Disassembly starting points

These are useful entry points, not substitutes for following callers:

| Domain | Source |
| --- | --- |
| Warp sources, destinations and native handler dispatch | `data/{game}/warpSources.s`, `data/{game}/warpDestinations.s`, `code/bank4.s`, `object_code/common/specialObjects/link.s:linkState0a` |
| Dungeon layouts and metadata | `data/ages/dungeonLayouts.s`, `data/ages/dungeonData.s` |
| Tilesets | `data/ages/tilesets.s` |
| Room interactions | `data/ages/interactions.s` |
| Interaction behavior | `object_code/ages/interactions/` |
| Link transitions and state | `object_code/common/specialObjects/link.s` |
| Transition constants | `constants/common/transitions.s` |
