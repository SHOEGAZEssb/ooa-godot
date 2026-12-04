"""Verify Gasha Seed treasure from a real chest in each original game."""

import argparse
from hashlib import sha256
from pathlib import Path

from capture_treasure_presentation import capture_textbox
from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprite
from verify_dungeon_treasure import load_room
from verify_fired_torch_routes import ages_route, initialize_link, replay


def verify(game, rom, starting_stock, art_directory=None):
    ages = game == "ages"
    index, tile = (0x55, 0x4c) if ages else (0x44, 0x86)
    room = 0x400 | index
    with NativeLookup(game, rom, PINS[game]) as native:
        if ages:
            torch_input = ages_route(native)
            route = bytes([0x10] * 16 + [0x40] * 42)
            godot_input = bytes((keys & 0xf0) | (2 if keys & 1 else 0) for keys in torch_input)
        else:
            load_room(native, game, room)
            initialize_link(native, (104, 152), 0, 0)
            route = bytes([0x40] * 12)
            godot_input = b""

        read, write, memory = native.read, native.write, native.memory
        layout = native.labels["wRoomLayout"][1] + tile
        flags = native.labels["wGroup4RoomFlags"][1] + index
        drop = native.labels["w1ReservedInteraction0"][1]
        assert memory[layout] == 0xf1 and not memory[flags] & 0x20
        write("wNumGashaSeeds", starting_stock)
        original_buttons = read("wInventoryA"), read("wInventoryB")
        inputs = replay(native)

        def step(tick, key):
            inputs(tick, key)
            for routine in ("updateSpecialObjects", "updateItems", "updateParts", "updateInteractions",
                            "loadLinkAndCompanionAnimationFrame", "updateItemsPost",
                            "checkEnemyAndPartCollisionsIfTextInactive", "updateChangedTileQueue"):
                native.run(routine)

        for tick, key in enumerate(route):
            step(tick, key)
        expected_position = (200, 82) if ages else (104, 146)
        assert (memory[1, 0xd00d], memory[1, 0xd00b], memory[1, 0xd008]) == (*expected_position, 0)
        trace = bytearray()

        for tick in range(34):
            step(len(route) + tick, 1 if not tick else 0)
            assert memory[layout] == 0xf0 and memory[flags] & 0x20
            if not tick:
                assert bytes(memory[1, drop:drop + 4]) == b"\x81\x60\x0d\x01"
            inventory = read("wNumGashaSeeds")
            text = read("wTextIndexH") << 8 | read("wTextIndexL")
            assert inventory == (starting_stock if tick < 33 or starting_stock == 0x99 else 0x10)
            assert text == (0x044b if tick == 33 else 0)
            assert (read("wInventoryA"), read("wInventoryB")) == original_buttons
            visible = memory[1, drop + 0x1a] & 0x80
            trace.extend(memory[1, drop + 10:drop + 14] if visible else bytes(4))
            trace.extend((inventory, bool(text)))

        if art_directory is not None:
            def write_pack(name, data):
                # Generated packs may have been cloned using hardlinks.
                target = art_directory / name
                temporary = target.with_suffix(".tmp")
                temporary.write_bytes(data)
                temporary.replace(target)

            art_directory.mkdir(parents=True, exist_ok=True)
            sprite = capture_sprite(native, drop)
            write_pack(f"{game}-treasure-0d.orti", b"ORTI\x01\x0d" + sprite)
            write_pack(f"{game}-text-044b.ordg", capture_textbox(native, 0x044b))
        write("wTextIsActive", 0)
        native.run("updateInteractions")
        native.run("loadTilesetAndRoomLayout")
        native.run("loadRoomCollisions")
        # Reloading the original room must retain its open chest and not duplicate the seed.
        assert memory[layout] == 0xf0 and memory[flags] & 0x20 and read("wNumGashaSeeds") == inventory
        step(len(route) + 35, 1)
        assert not read("wTextIsActive") and read("wNumGashaSeeds") == inventory
        print(f"{game} ${room:04x} stock=${starting_stock:02x}: SHA256={sha256(trace).hexdigest()}")
    # Stop on the text, having used A only to interact with the chest.
    return godot_input + route + b"\x01" + bytes(33)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    parser.add_argument("--replay-input", type=Path)
    args = parser.parse_args()
    route = verify(args.game, args.rom, 0x09, args.art_directory)
    assert route == verify(args.game, args.rom, 0x99)
    if args.replay_input:
        args.replay_input.write_bytes(route)
