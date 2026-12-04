"""Verify dungeon key doors in both pinned Oracle ROMs."""

import argparse
from pathlib import Path

from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprite
from verify_dungeon_treasure import load_room

FIXTURES = {
    "ages": ((0x0412, 0x7e, 1, 0xda, 0x78, 0x13, True), (0x041d, 0x07, 0, 0x78, 0x12, 0x1a, False)),
    "seasons": ((0x0418, 0x07, 0, 0x78, 0x12, 0x12, True), (0x040c, 0x07, 0, 0x78, 0x12, 0x0b, False)),
}


def verify(game, rom, fixture, key_source, art_directory=None):
    room, tile, facing, x, y, neighbor, boss = fixture
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        memory = native.memory
        at = native.labels["wRoomLayout"][1] + tile
        collision = native.labels["wRoomCollisions"][1] + tile
        flag_base = native.labels["wGroup4RoomFlags"][1]
        room_flags = flag_base + (room & 255)
        return_flags = flag_base + neighbor
        interaction = native.labels["w1ReservedInteraction0"][1]
        dungeon = native.read("wDungeonIndex")
        boss_keys = native.labels["wDungeonBossKeys"][1]
        small_base = native.labels["wDungeonSmallKeys"][1]
        small_keys = small_base + dungeon
        local = key_source == "local"
        other = dungeon ^ 1
        if boss:
            if key_source is not None:
                owned = dungeon if local else other
                memory[boss_keys + (owned >> 3)] = 1 << (owned & 7)
            memory[small_keys] = 2  # A Boss Key door must not consume any ordinary keys.
        elif local:
            memory[small_keys] = 2
        elif key_source is not None:
            memory[small_base + other] = 2
            memory[boss_keys + (dungeon >> 3)] = 1 << (dungeon & 7)  # Cannot substitute a Boss Key.
        boss_initial = bytes(memory[boss_keys:boss_keys+2])

        closed = 0x70 + facing + (4 if boss else 0)
        initial_flags, initial_return_flags = memory[room_flags], memory[return_flags]
        assert memory[at] == closed and memory[collision] == 15
        for field, value in (("enabled", 1), ("state", 1), ("direction", facing),
                             ("yh", y), ("xh", x), ("visible", 0xc1), ("collisionType", 0x80)):
            memory[1, native.labels["w1Link." + field][1]] = value
        native.write("wLinkPushingDirection", facing * 8)
        native.write("wLinkAngle", facing * 8)
        native.write("wPushingAgainstTileCounter", 20)

        for tick in range(1, 25):
            native.write("wFrameCounter", tick)
            native.run("interactWithTileBeforeLink")
            native.run("updateInteractions")
            text = native.read("wTextIndexH") << 8 | native.read("wTextIndexL")
            expected_keys = 2 if boss else 0 if not local else 2 if tick < 10 else 1
            assert memory[small_keys] == expected_keys and bytes(memory[boss_keys:boss_keys+2]) == boss_initial
            if key_source == "local":
                expected = (0xa0 if tick >= 11 else closed, 0 if tick >= 17 else 15,
                            initial_flags | (1 << facing) if tick >= 10 else initial_flags,
                            2 if 10 <= tick < 17 else 0)
                assert (memory[at], memory[collision], memory[room_flags], memory[1, interaction+4]) == expected, (game, tick)
                assert text == 0
                assert memory[return_flags] == (initial_return_flags | (1 << (facing ^ 2)) if tick >= 10 else initial_return_flags)
                if tick == 17 and art_directory is not None:
                    sprite, = [slot for slot in range(0xd040, 0xe000, 0x100)
                               if memory[1, slot] and memory[1, slot+1] == 0x17]
                    kind = int(boss)
                    assert memory[1, sprite+2] == kind
                    art_directory.mkdir(parents=True, exist_ok=True)
                    target = art_directory / f"{game}-door-key-{kind:02x}.orti"
                    temporary = target.with_suffix(".tmp")
                    temporary.write_bytes(b"ORTI\x01" + bytes((kind,)) + capture_sprite(native, sprite))
                    temporary.replace(target)
            else:
                assert (memory[at], memory[collision], memory[room_flags]) == (closed, 15, initial_flags)
                assert text == (0x5500 + int(boss) if tick == 10 else 0)
                assert memory[return_flags] == initial_return_flags
                if text:
                    # Clear the text thread like a player dismissal, but leave the one-visit hint flag alone.
                    native.write("wTextIsActive", 0)
                    native.write("wTextIndexH", 0)
                    native.write("wTextIndexL", 0)
        kind = "Boss Key" if boss else "Small Key"
        outcome = "flag 10, tile 11, collision 17" if local else f"blocked, hint ${0x5500+int(boss):04x} on update 10"
        print(f"{game} ${room:04x} {kind} door, {key_source or 'no'} key: {outcome}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    for fixture in FIXTURES[args.game]:
        for source in (None, "other dungeon", "local"):
            verify(args.game, args.rom, fixture, source, args.art_directory)
