"""Verify when the two original games place a Gasha nut, and extract the original sprite."""
import argparse
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprite
from verify_dungeon_treasure import load_room
from verify_gasha_planting import CASES


def verify(game, rom, art_directory):
    room, tile, plot, _ = CASES[game]
    for planted, defeats in ((True, 39), (True, 40), (False, 40)):
        with NativeLookup(game, rom, PINS[game]) as native:
            memory, labels = native.memory, native.labels
            memory[labels["wGashaSpotsPlantedBitset"][1] + plot // 8] = (1 << (plot & 7)) if planted else 0
            memory[labels["wGashaSpotKillCounters"][1] + plot] = defeats
            load_room(native, game, room)
            native.run("generateVramTilesWithRoomChanges")
            native.write("wDisabledObjects", 0)
            native.run("updateInteractions")
            native.run("updateParts")

            nuts = [s for s in range(0xd040, 0xe000, 0x100)
                    if memory[1, s] and tuple(memory[1, s + i] for i in (1, 2, 4)) == (0xb6, 0x0a, 3)]
            parts = [s for s in range(0xd0c0, 0xe000, 0x100)
                     if memory[1, s] and tuple(memory[1, s + i] for i in (1, 2)) == (0x17, 1)]
            ripe = planted and defeats >= 40
            assert len(nuts) == len(parts) == int(ripe), (game, planted, defeats, nuts, parts)
            if not ripe:
                continue
            nut, = nuts
            part, = parts
            assert tuple(memory[1, part + i] for i in (0x16, 0x17)) == (nut & 255, nut >> 8)
            x, y = 16 * (tile & 15) + 16, tile & 0xf0
            assert tuple(memory[1, nut + i] for i in (13, 11)) == (x, y)
            assert tuple(memory[1, part + i] for i in (13, 11)) == (x, y)
            rgba = capture_sprite(native, nut)
            digest = sha256(rgba).hexdigest()
            assert digest == "155b9da40504b47369f850400c3a2cf66754185fda610b2923307cb9df0ff58c", digest
            if art_directory is not None:
                art_directory.mkdir(parents=True, exist_ok=True)
                output = art_directory / f"{game}-gasha-nut.orgn"
                temporary = output.with_suffix(".tmp")
                temporary.write_bytes(b"ORGN\x01" + bytes((1 if game == "ages" else 2,)) + rgba)
                temporary.replace(output)
            print(f"{game} ${room:04x}: ripe nut at ({x},{y}) after 40 defeats, RGBA={digest}")
    print(f"{game}: no nut at 39 defeats or on empty soil")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, args.art_directory)
