"""Verify the original shared Gasha defeat counters and room-load growth."""
import argparse
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS
from capture_room_load_patch import native_room_background, overworld_load
from verify_gasha_planting import CASES
from verify_ground_octoroks import FIXTURES
from verify_dungeon_treasure import load_room

TREE_TILES = {"ages": (0x4e, 0x4f, 0x5e, 0x5f), "seasons": (0x75, 0x76, 0x85, 0x86)}


def verify(game, rom, screenshot):
    room, soil, plot, _ = CASES[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        mem, labels = native.memory, native.labels
        counters = labels["wGashaSpotKillCounters"][1]
        planted = labels["wGashaSpotsPlantedBitset"][1]
        # Counts stay global even though the enemy dies on a different screen.
        load_room(native, game, FIXTURES[game][0])
        actor = next(slot for slot in range(0xd080, 0xe000, 0x100) if mem[1, slot] and mem[1, slot + 1] == 9)
        mem[counters:counters + 16] = [255] * 16
        mem[counters + plot] = 18
        mem[planted + plot // 8] = 1 << (plot & 7)
        state = bytes(mem[1, actor:actor + 0x40])

        def defeat(count):
            mem[1, actor:actor + len(state)] = list(state)
            native.write("hActiveObjectType", 0x80)
            native.write("hActiveObject", actor >> 8)
            native.run("enemyDie", object_page=actor >> 8)
            assert mem[1, actor] == 0
            assert mem[counters + plot] == count
            assert all(mem[counters + index] == 255 for index in range(16) if index != plot)

        defeat(19)
        overworld_load(native, room >> 8, room & 255, 0, 0)
        layout, collision = labels["wRoomLayout"][1], labels["wRoomCollisions"][1]
        assert (mem[layout + soil], mem[collision + soil]) == (0xf5, 0)
        defeat(20)
        assert (mem[layout + soil], mem[collision + soil]) == (0xf5, 0), "tree grew during an existing visit"
        overworld_load(native, room >> 8, room & 255, 0, 0)
        cells = (soil - 16, soil - 15, soil, soil + 1)
        assert tuple(mem[layout + tile] for tile in cells) == TREE_TILES[game]
        assert tuple(mem[collision + tile] for tile in cells) == (15,) * 4
        x, y = 16 * (soil & 15), 16 * ((soil >> 4) - 1)
        rgb = native_room_background(native)
        crop = b"".join(rgb[(row * 160 + x) * 3:(row * 160 + x + 32) * 3] for row in range(y, y + 32))
        if screenshot:
            screenshot.write_bytes(b"P6\n32 32\n255\n" + crop)
        print(f"{game} ${room:04x}: global defeats 19→20; solid 2×2 tree on reload, RGB={sha256(crop).hexdigest()}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--tree-crop", type=Path, help="optionally export the native tree crop as PPM")
    args = parser.parse_args()
    verify(args.game, args.rom, args.tree_crop)
