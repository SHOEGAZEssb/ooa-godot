"""Capture reusable CGB metatile mappings, tile graphics and palettes from a base tileset."""
import argparse
from collections import defaultdict
from io import BytesIO
from hashlib import sha256
from importlib.metadata import version
from pathlib import Path

from native_lookup import NativeLookup, PINS

FIELDS = ("wTilesetFlags", "wTilesetUniqueGfx", "wTilesetGfx", "wTilesetPalette", "wTilesetLayout", "wTilesetAnimation")


def capture(game, source, group, room, season, output):
    with NativeLookup(game, source, PINS[game]) as native:
        native.run("getChestData")
        key, pack, profile, properties, side_context = read_packs(native, game, group, room, season)
    output.mkdir(parents=True, exist_ok=True)
    atlas = output / f"{game}-atlas-{atlas_key(key, side_context)}.orta"
    store(atlas, pack)
    print(f"{game} ${group:02x}{room:02x} → {atlas.name} {sha256(pack).hexdigest()}")
    path = output / f"{game}-metatiles-{profile.hex()}.ormt"
    store(path, properties)
    print(f"{game} ${group:02x}{room:02x} → {path.name} {sha256(properties).hexdigest()}")


def read_packs(native, game, group, room, mode, companion=0x0b):
    native.write("wActiveGroup", group)
    native.write("wActiveRoom", room)
    native.write("wRoomStateModifier", mode if game == "seasons" else 0)
    if game == "ages" and group < 2:
        native.memory[native.labels["wGroup0RoomFlags"][1] + group * 256 + room] = mode
    native.write("wAnimalCompanion", companion)
    native.run("loadPaletteHeader", argument=0x0f)
    native.run("loadScreenMusicAndSetRoomPack")
    native.run("loadTilesetData")
    native.run("loadTilesetGraphics")
    native.run("loadTilesetLayout")

    def read_block(label, length):
        bank, address = native.labels[label]
        return bytes(native.memory[bank, address:address + length])

    key = bytes(native.read(field) for field in FIELDS)
    mapping = read_block("w3TileMappingData", 256 * 8)
    palettes = read_block("w2TilesetBgPalettes", 64)
    patterns = b"".join(bytes(native.memory[bank, 0x8800:0x9800]) for bank in (0, 1))
    if not any(mapping) or not any(palettes) or not any(patterns):
        raise RuntimeError("The original tileset loader returned an empty atlas.")
    pack = b"ORTA" + bytes((1, 1 if game == "ages" else 2)) + key + mapping + patterns + palettes
    collision_index = native.read("wActiveCollisions")
    terrain = bytearray(256)
    bank, index_table = native.labels["tileTypesTable"]
    pointer = native.memory[bank, index_table + collision_index * 2]
    pointer |= native.memory[bank, index_table + collision_index * 2 + 1] << 8
    for offset in range(256):
        tile, kind = native.memory[bank, pointer + 2 * offset:pointer + 2 * offset + 2]
        if tile == 0:
            break
        terrain[tile] = kind
    else:
        raise RuntimeError("The native tile-type table did not terminate.")
    mapping_index = native.read("wTilesetLayout")
    properties = (b"ORMT" + bytes((1, 1 if game == "ages" else 2, mapping_index, collision_index))
                  + read_block("w3TileCollisions", 256) + terrain)
    side_context = ((collision_index << 4) | (native.read("wDungeonIndex") & 15)) if key[0] & 0x20 else None
    return key, pack, bytes((mapping_index, collision_index)), properties, side_context


def atlas_key(fields, side_context):
    return fields.hex() if side_context is None else f"{fields.hex()}-side-{side_context:02x}"


def base_rooms(game, admissions):
    game_id = 1 if game == "ages" else 2
    count = 2560 if game == "ages" else 8192
    if admissions[:6] != b"ORAT" + bytes((1, game_id)) or len(admissions) != 6 + count * 8:
        raise ValueError(f"{game}: invalid base room catalog; run Oracle.Import with both ROMs first.")

    case_index = 0
    large_layout_start = 4 if game == "ages" else 5
    for mode in range(2 if game == "ages" else 4):
        for group in range(2 if game == "ages" and mode else 8):
            for room in range(256):
                offset = 6 + case_index * 8
                choice = admissions[offset:offset+8]
                case_index += 1
                flags, physical = choice[1], choice[6]
                if game == "ages" and flags & 0x40:
                    continue
                if (physical >= large_layout_start) != (group >= 4):
                    continue
                key = choice[1:6] + choice[7:8]
                collision_profile = (choice[0] >> 4) & (7 if game == "ages" else 15)
                profile = bytes((choice[5], collision_profile))
                side_context = choice[0] if flags & 0x20 else None
                yield (mode, group, room), (key, profile, side_context)


def capture_base(game, source, output):
    groups = defaultdict(list)
    for case, keys in base_rooms(game, (output / f"{game}.orat").read_bytes()):
        groups[keys].append(case)
    generated = {}
    checked = 0

    def add(name, payload, case):
        mode, group, room = case
        if name in generated and generated[name] != payload:
            raise RuntimeError(f"{game} ${group:02x}{room:02x} state {mode}: conflicting native payload for {name}.")
        generated[name] = payload

    with NativeLookup(game, source, PINS[game]) as native:
        native.run("getChestData")
        base = BytesIO()
        native.emulator.save_state(base)
        for expected, candidates in groups.items():
            # Check different ends of each key group, using clean VRAM and
            # RAM rather than inheriting the last capture's loader state.
            representatives = (candidates[0], candidates[-1]) if len(candidates) > 1 else candidates
            for case in representatives:
                mode, group, room = case
                base.seek(0)
                native.emulator.load_state(base)
                key, atlas, profile, properties, context = read_packs(native, game, group, room, mode)
                if (key, profile, context) != expected:
                    raise RuntimeError(f"{game} ${group:02x}{room:02x} state {mode}: native room chose different base tileset keys.")
                add(f"{game}-atlas-{atlas_key(key, context)}.orta", atlas, case)
                add(f"{game}-metatiles-{profile.hex()}.ormt", properties, case)
                checked += 1

    # Refuse incompatible local packs before writing any new files.
    for name, payload in generated.items():
        path = output / name
        if path.exists() and path.read_bytes() != payload:
            raise RuntimeError(f"{game}: existing {name} has a different native payload; use a clean generated directory.")
    for name, payload in generated.items():
        store(output / name, payload)
    atlas_count = sum(name.endswith(".orta") for name in generated)
    variants = sum(len(cases) for cases in groups.values())
    print(f"{game}: {atlas_count} atlases and {len(generated)-atlas_count} property packs for "
          f"{variants} base room variants (including side-view); checked {checked} native representatives.")


def store(path, payload):
    if path.exists():
        if path.read_bytes() != payload:
            raise RuntimeError(f"Different source data shares {path.name}; keep the override separate.")
        return
    temp = path.with_suffix(".tmp")
    temp.write_bytes(payload)
    temp.replace(path)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("rooms", nargs="*", help="one or more logical room IDs: GGII in hexadecimal")
    parser.add_argument("--season", type=int, choices=range(4))
    parser.add_argument("--all-base", action="store_true", help="capture every supported base signature from the generated ORAT catalog")

    args = parser.parse_args()
    if version("pyboy") != "2.9.0":
        raise RuntimeError("Install the pinned PyBoy 2.9.0 dependency.")
    if args.all_base:
        if args.rooms or args.season is not None:
            parser.error("--all-base includes all base states; do not specify individual rooms or a season.")
        capture_base(args.game, args.rom, args.output)
        raise SystemExit(0)
    if not args.rooms:
        parser.error("Supply at least one room or use --all-base.")
    if args.game == "ages" and args.season not in (0, None):
        parser.error("Seasons are only available in Oracle of Seasons.")
    for value in args.rooms:
        if len(value) != 4 or any(digit not in "0123456789abcdefABCDEF" for digit in value):
            parser.error("Expected a four-digit hexadecimal room address, GGII.")
        room = int(value, 16)
        if room >> 8 >= 8:
            parser.error("Expected a logical room group from 00 to 07.")
        capture(args.game, args.rom, room >> 8, room & 255, args.season or 0, args.output)
