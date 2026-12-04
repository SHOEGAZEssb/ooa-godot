"""Verify native dungeon ordinary dungeon chests; capture their presentation."""

import argparse
from hashlib import sha256
from pathlib import Path

from capture_treasure_presentation import capture_textbox
from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprite

# room, native tile, dungeon index, treasure ID / subtype.
FIXTURES = {
    "ages": ((0x041d, 0x53, 1, 0x32, 2), (0x0450, 0x28, 3, 0x31, 3), (0x0513, 0x17, 6, 0x4a, 0)),
    "seasons": ((0x040f, 0x3b, 1, 0x32, 2), (0x0424, 0x6d, 2, 0x31, 3), (0x044d, 0x57, 3, 0x32, 2), (0x05bc, 0x1c, 0xff, 0x54, 0)),
}


def load_room(native, game, room):
    native.run("getChestData")
    for label, value in (("wActiveGroup", room >> 8), ("wActiveRoom", room & 255),
                         ("wLoadedTilesetLayout", 0xff), ("wLinkObjectIndex", 0xd0),
                         ("wScrollMode", 1), ("wActiveRing", 0xff), ("wLinkHealth", 12), ("wLinkMaxHealth", 12)):
        native.write(label, value)
    if game == "ages":
        native.write("wcc05", 2)
    native.run("loadPaletteHeader", argument=0x0f)
    for label in ("loadScreenMusicAndSetRoomPack", "loadTilesetData", "loadTilesetGraphics", "loadDungeonLayout",
                  "loadTilesetAndRoomLayout", "loadRoomCollisions", "initializeRoomBoundaryAndLoadAnimations",
                  "loadCommonGraphics", "refreshObjectGfx", "clearEnemies", "parseObjectData",
                  "specialObjectSetOamVariables"):
        native.run(label, argument=0)


def verify(game, rom, fixture, art_directory):
    room, tile, dungeon, treasure, variant = fixture
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        labels, memory = native.labels, native.memory
        at_tile = labels["wRoomLayout"][1] + tile
        flags = labels[f"wGroup{room >> 8}RoomFlags"][1] + (room & 255)
        drop = labels["w1ReservedInteraction0"][1]
        compass = treasure == 0x32
        passive = {0x4a: (0x0436, 0x27), 0x54: (0x0470, 0x26)}
        if treasure in passive:
            award_label = None
            award_mask = 1 << (treasure % 8)
            expected_grant = 34
            expected_text, expected_art = passive[treasure]
        else:
            award_label = "wDungeonCompasses" if compass else "wDungeonBossKeys"
            award_mask = 1 << dungeon
            expected_grant, expected_text, expected_art = (16, 0x0419, 0x41) if compass else (34, 0x041b, 0x43)
        assert memory[at_tile] == 0xf1 and native.read("wDungeonIndex") == dungeon and not memory[flags] & 0x20, (
            game, room, memory[at_tile], native.read("wDungeonIndex"), memory[flags])
        # These original chests are present without solving or injecting anything.
        for _ in range(3):
            native.run("updateInteractions")
        x, y = (tile & 15) * 16 + 8, (tile & 0xf0) + 18
        for field, value in (("enabled", 1), ("state", 1), ("collisionType", 0x80), ("collisionRadiusY", 6),
                             ("collisionRadiusX", 6), ("health", 1), ("direction", 0), ("visible", 0xc1),
                             ("yh", y), ("xh", x)):
            memory[1, labels["w1Link." + field][1]] = value
        native.run("animateLinkStanding")
        native.write("wGameKeysJustPressed", 1)
        native.run("specialObjectUpdateAdjacentWallsBitset")
        native.run("interactWithTileBeforeLink")
        assert memory[at_tile] == 0xf0 and memory[flags] & 0x20 and (
            bytes(memory[1, drop:drop + 4]) == bytes((0x81, 0x60, treasure, variant))), (
            game, room, memory[at_tile], memory[flags], bytes(memory[1, drop:drop + 4]).hex())
        native.write("wGameKeysJustPressed", 0)
        trace = bytearray()
        for tick in range(1, expected_grant + 1):
            native.write("wFrameCounter", tick - 1)
            native.run("updateInteractions")
            held = bytes(memory[1, drop+10:drop+14]) if memory[1, drop+0x1a] & 0x80 else bytes(4)
            award_bits = (native.read(award_label) if award_label is not None else
                          memory[labels["wObtainedTreasureFlags"][1] + treasure // 8] & award_mask)
            text = native.read("wTextIndexH") << 8 | native.read("wTextIndexL")
            trace.extend(held + bytes((award_bits, bool(native.read("wTextIsActive")))))
            assert award_bits == (award_mask if tick == expected_grant else 0), (game, room, tick, award_bits)
            assert text == (expected_text if tick == expected_grant else 0), (game, room, tick, text)
        sprite_id = memory[1, drop+2]
        assert sprite_id == expected_art, (game, room, sprite_id)
        if art_directory is not None:
            def write_pack(name, data):
                # Generated packs may have been cloned using hardlinks.
                target = art_directory / name
                temporary = target.with_suffix(".tmp")
                temporary.write_bytes(data)
                temporary.replace(target)

            art_directory.mkdir(parents=True, exist_ok=True)
            sprite = capture_sprite(native, drop)
            write_pack(f"{game}-treasure-{sprite_id:02x}.orti", b"ORTI\x01" + bytes((sprite_id,)) + sprite)
            if compass:
                native.run("linkState04")
                native.run("loadLinkAndCompanionAnimationFrame")
                pose = capture_sprite(native, 0xd000)
                write_pack(f"{game}-link-hold-two-hands.orlp", b"ORLP\x01" + pose)
            box = capture_textbox(native, expected_text)
            write_pack(f"{game}-text-{expected_text:04x}.ordg", box)
        else:
            native.write("wTextIsActive", 0)
        native.run("updateInteractions")
        assert not memory[1, drop] and not native.read("wDisabledObjects"), (game, room)
        native.run("loadTilesetAndRoomLayout")
        assert memory[at_tile] == 0xf0 and memory[flags] & 0x20, (game, room, memory[at_tile])
        print(f"{game} ${room:04x}: tile ${tile:02x}, dungeon {dungeon}, grant {expected_grant}, "
              f"art ${sprite_id:02x}, text ${expected_text:04x}, trace SHA256={sha256(trace).hexdigest()}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    captured = set()
    for fixture in FIXTURES[args.game]:
        treasure = fixture[3]
        verify(args.game, args.rom, fixture, None if treasure in captured else args.art_directory)
        captured.add(treasure)
