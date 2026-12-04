"""Verify planting from real soft soil and native choice controls in both games."""

import argparse
from io import BytesIO
from pathlib import Path

from capture_treasure_presentation import capture_choice_textbox, capture_textbox
from native_lookup import NativeLookup, PINS
from verify_dungeon_treasure import load_room
from verify_fired_torch_routes import initialize_link

CASES = {
    # Room, tile, object subtype, empty-soil metatile.
    "ages": (0x0155, 0x21, 12, 0xd2),
    "seasons": (0x001f, 0x21, 0, 0xe0),
}


def verify(game, rom, decision, art_directory=None):
    room, tile, index, soil = CASES[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        read, write, memory = native.read, native.write, native.memory
        layout = native.labels["wRoomLayout"][1] + tile
        collision = native.labels["wRoomCollisions"][1] + tile
        planted = native.labels["wGashaSpotsPlantedBitset"][1] + index // 8
        kills = native.labels["wGashaSpotKillCounters"][1] + index
        assert memory[layout] == soil and memory[collision] == 0
        spot, = [slot for slot in range(0xd040, 0xe000, 0x100)
                 if memory[1, slot] and memory[1, slot + 1] == 0xb6 and memory[1, slot + 2] == index]
        x, y = (tile & 15) * 16 + 8, (tile & 0xf0) + 8
        assert (memory[1, spot + 13], memory[1, spot + 11]) == (x, y)
        ages = game == "ages"
        assert memory[collision + (1 if ages else 0x20)] == 0
        initialize_link(native, (x + 16 if ages else x, y if ages else y + 32), 3 if ages else 0, 0)
        stock = 0 if decision is None else 0x10
        write("wNumGashaSeeds", stock)
        memory[kills] = 7
        updates = 4 if ages else 16
        for tick in range(updates + 1):
            write("wFrameCounter", tick)
            write("wKeysPressed", (0x20 if ages else 0x40) if tick < updates else 1)
            native.run("updateSpecialObjects")
            native.run("updateInteractions")
        assert (memory[1, 0xd00d], memory[1, 0xd00b], memory[1, 0xd008]) == (
            x + 12 if ages else x, y if ages else y + 16, 3 if ages else 0), (memory[1, 0xd00d], memory[1, 0xd00b], memory[1, 0xd008])
        text_id = 0x3900 if stock else 0x3909
        assert read("wTextIndexH") << 8 | read("wTextIndexL") == text_id
        if art_directory is not None:
            snapshot = BytesIO()
            native.emulator.save_state(snapshot)
            art_directory.mkdir(parents=True, exist_ok=True)

            def write_pack(target, data):
                filename = art_directory / target
                temp = filename.with_suffix(".tmp")
                temp.write_bytes(data)
                temp.replace(filename)

            if stock:
                intro, cursor = capture_choice_textbox(native, text_id)
                write_pack(f"{game}-text-3900.ordg", intro)
                write_pack(f"{game}-choice-3900.orcp", b"ORCP\x01" + cursor)
            else:
                write_pack(f"{game}-text-3909.ordg", capture_textbox(native, text_id))
            snapshot.seek(0)
            native.emulator.load_state(snapshot)

        for routine in ("resetCamera", "loadCommonGraphics", "initTextbox"):
            native.run(routine)
        state_address = native.labels["w7TextDisplayState"][1]
        subflags = native.labels["w7d0c1"][1]
        next_column = native.labels["w7NextTextColumnToDisplay"][1]
        current_line = native.labels["w7LineTextBuffer"][1]
        timed = native.labels["w7d0ea"][1]
        choice_tick = None
        for tick in range(1200):
            before = memory[7, state_address]
            flags = memory[7, subflags]
            col = memory[7, next_column]
            stops = not (flags & 0x20 or memory[7, timed]) and before in (2, 4, 10) and flags & 3 == 2
            confirm = before in (5, 15) or stops and (col == 16 or memory[7, current_line + col] == 0)
            if read("wTextDisplayMode") == 1 and before == 2 and choice_tick is None:
                choice_tick = tick
                if decision is False:
                    write("wKeysJustPressed", 0x10)
                    native.run("updateTextbox")
                confirm = True
            write("wKeysJustPressed", int(confirm))
            if before == 16:
                native.run("updateTextbox@standardTextState10")
                break
            native.run("updateTextbox")
            if not read("wTextIsActive"):
                break
        assert not read("wTextIsActive")
        if decision is not None:
            assert read("wSelectedTextOption") == int(not decision)
        assert (choice_tick, tick) == ((None, 315) if decision is None else (340, 343))
        native.run("updateInteractions")
        mask = 1 << (index & 7)
        expected_tile = 0xf5 if decision else soil
        assert memory[planted] & mask == (mask if decision else 0)
        assert memory[kills] == (0 if decision else 7)
        assert read("wNumGashaSeeds") == (9 if decision else stock)
        assert (memory[layout], memory[collision]) == (expected_tile, 0)
        for routine in ("loadTilesetAndRoomLayout", "loadRoomCollisions", "generateVramTilesWithRoomChanges"):
            native.run(routine)
        assert (memory[layout], memory[collision]) == (expected_tile, 0)
        print(f"{game}: decision={decision}, prompt ${text_id:04x}, tile ${expected_tile:02x}, stock ${read('wNumGashaSeeds'):02x}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    for decision in (True, False, None):
        verify(args.game, args.rom, decision, args.art_directory if decision is not False else None)
