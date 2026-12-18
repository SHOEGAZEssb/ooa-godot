# Data import

Shared producers resolve tables, graphics and instruction streams against each
game's compiled symbols. Preserve bank and case when resolving labels, source
order and fallthrough when decoding tables, and destination bank and upload
order when composing graphics. Bind consumers to the selected pack. A common
handler can use different IDs, table extents or asset encodings in each game.

## Offline import

The project import builds `assets/offline.contract` directly from both verified
ROMs, compiled symbols, assembly sources and importer definitions. The index
records the expected ZIP size and SHA-256,
ROM offsets, source locations, actor and message identifiers, graphics
descriptors and script handlers. The C# readers in
[`Formats`](../src/Infrastructure/Setup/Formats/) run at build time and in
Godot. They decode the cartridge data, including message bodies, script
operands, animation frames, layouts, graphics and audio. Source-only names,
port rules and the shared [command vocabulary](../tools/OracleImporter/Definitions/CommandVocabulary.tsv)
provide information absent from the ROMs. Review changes to the index and
engine alongside the package contents before pushing a release tag.

The compiler checks the canonical ZIP against the file count and SHA-256
recorded in [OfflineCompiler](../tools/OracleImporter/OfflineCompiler.cs).
The initial values come from the offline archive verified against the
independent PowerShell import at `a28ec29e`. A changed archive stops the build.
Before changing these constants, independently verify the intended differences
against both games and update the relevant regressions. Each build also
decodes the serialized contract and compares the resulting archive byte for
byte before publishing any files.

At setup, both inputs must match known SHA-256 values. The Seasons cartridge
and pinned build differ in unused padding and the global checksum. Setup
normalizes these in memory and checks the resulting build hash, preserving
the selected file byte for byte when making a private copy. Setup builds a
sorted ZIP with fixed timestamps. It must match the contract digest before
Godot can mount it at
`res://assets/oracle/`. The digest changes when the required archive changes.
The [development guide](development.md#offline-setup) describes installation.

## Boundary

The importer converts the supported ROMs and `oracles-disasm` sources into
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
dynamic calls remain with their runtime owner. Scripts use the shared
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
The import submodule is never built or modified. The shared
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

The stable entry point verifies both ROMs before extraction.

```powershell
& .\tools\import_oracles.ps1
& .\tools\import_oracles.ps1 -Rom 'D:\roms\ages.gbc' -Disassembly 'D:\src\oracles-disasm'
```

The Ages MD5 is `C4639CC61C049E5A085526BB6CAC03BB`. The Seasons input
uses the pinned WLA rebuild hash in `tools/rom-build/seasons.json`. Options
`-Rom` and `-SeasonsRom` replace the respective images after validation.
The developer import still resolves both pinned builds for their symbols.
Players using the exported setup screen need only the two supported ROMs.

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

[The PowerShell launcher](../tools/import_oracles.ps1) resolves pinned
inputs, builds the .NET tool and runs its `import` command. CI uses the same
entry point. The C# importer owns extraction, validation and publication.
It can start with an empty output directory.

With the two verified build images and symbol files already available,
the same importer runs directly from the project root using the .NET SDK.

```sh
dotnet run --project tools/OracleImporter -- import tools external/oracles-disasm ages.gbc seasons.gbc ages.sym seasons.sym assets/oracle 2 --verify
```

[NativeIndexCompiler](../tools/OracleImporter/NativeIndexCompiler.cs)
resolves each game independently and combines them in fixed order.
[Definitions](../tools/OracleImporter/Definitions/) select source ranges,
message IDs, placement handlers and graphics. The script compiler maps
source sites to compiled commands. The visual compiler selects native pose
and animation tables. Keep names and selection rules here and read data
through the shared [format readers](../src/Infrastructure/Setup/Formats/).
Check each binding against the selected game's symbols.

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

- one owning producer and one runtime reader;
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
newlines. Generated opaque grayscale PNGs use the shared portable
writer, with stored DEFLATE blocks to keep Windows and Linux output identical.
Tile placement, shade inversion and dimensions remain owned by their format
readers; no platform image API or external image package is required.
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
2. Decide which compiler owns the records and whether the shared source model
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
& .\tools\verify_oracle_import.ps1 -RequireParallel
```

The verifier checks ownership, exercises the ROM resolver and importer unit
tests, then forces two independent compilations in memory. CI passes
`-RequireParallel` to compare parallel game preparation with a serial run.
The verifier's `-Workers 1` runs both serially. The contract, paths and
contents of every file must agree. Only then does the importer refresh
`assets/oracle/`, check the files on disk and publish `assets/offline.contract`.
Unexpected files stop publication. Godot `.import` metadata is ignored.
Before staging files, the importer records a publication ID in the
destination lock. A retry removes temporary files only for expected paths
with that ID, even when the generated bytes have changed. Untracked
temporary files still block publication, including with `-Force`.
The verification deadline for the import defaults to 600 seconds. Pass
`-TimeoutSeconds 0` to disable it as in CI.

Use `-OutputDirectory` for isolated pack generation. Only a project import
publishes the contract. Pass `-SkipBuild` with a prebuilt importer,
`-Workers 1` for serial generation, or `-Force -Profile` for a fresh run
with timings. The default worker limit is four.

The importer locks the destination through publication. It can reuse
a result recorded under `.cache/oracle-import/` when the inputs, compiled
tool, generated files and project contract still match. Changes to either
image or symbol file, the disassembly, definitions or linked source files
invalidate reuse. The importer checks the inputs again before publishing
the cache record. Verification always bypasses reuse.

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
