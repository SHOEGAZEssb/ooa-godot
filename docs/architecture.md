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

## Evidence and future implementation

The independent comparison in `tests/verify_layouts_from_rom.py` follows
`loadRoomLayout` in `code/bank0.s` and decodes each compression mode from
the compiled ROM. It uses checksum-verified local ROM files and the
corresponding WLA symbols. The two reference builds use upstream revision
`dfaba5238b102fa2b70f737a977a32219ba80c6b`, WLA-DX 10.6 and `BUILD_VANILLA=true`.
The Seasons reference uses the pinned empty-fill variant. These checks are
not emulator execution or a proof of gameplay parity.

```sh
python3 tests/verify_layouts_from_rom.py ages /path/to/ages.gbc src/Oracle.Godot/assets/oracle/ages.orly
python3 tests/verify_layouts_from_rom.py seasons /path/to/seasons.gbc src/Oracle.Godot/assets/oracle/seasons.orly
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

The optional version 1 `ORAD` pack covers two logical entrances only: Ages
`$0038` (Maku Tree rescue/layout-swap) and Seasons `$0014` (first Temple
Remains screen, four seasons, with/without lava). The adapter still accepts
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
