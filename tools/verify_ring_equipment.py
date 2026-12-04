"""Measure the original second item screen, ring selection, and blade-trap protection."""

import argparse
from pathlib import Path
import struct
import zlib
from io import BytesIO

from native_lookup import NativeLookup, PINS
from verify_dungeon_map import sprite
from verify_dungeon_treasure import load_room
from verify_equipment_menu import initialize, picture
from verify_blade_traps import FIXTURES
from verify_ring_appraisal import ROOMS


ROW_LENGTHS = (15, 17, 19, 21)
KEYS = (0x10, 0x20, 0x40, 0x80)
GREEN_LUCK = 0x1a


def open_page(native, level):
    native.write("wRingBoxLevel", level)
    native.write("wMenuActiveState", 0)
    native.run("runInventoryMenu")
    native.write("wMenuActiveState", 3)
    native.write("wSubmenuState", 0)
    for _ in range(24):
        native.run("runInventoryMenu")
        if native.read("wMenuActiveState") == 1:
            break
    assert native.read("wInventorySubmenu") == 1 and native.read("wMenuActiveState") == 1


def probe_menu(game, rom, directory):
    with NativeLookup(game, rom, PINS[game]) as native:
        initialize(native)
        load_room(native, game, ROOMS[game])
        pos_bank, pos_address = native.labels["inventorySubmenu1_drawCursor@data"]
        positions = bytes(native.memory[pos_bank, pos_address:pos_address + 21])
        specs = bytearray()
        for level, count in enumerate(ROW_LENGTHS):
            native.write("wRingBoxLevel", level)
            for cursor in range(count):
                for key in KEYS:
                    native.write("wInventorySubmenu1CursorPos", cursor)
                    native.write("wKeysPressed", key)
                    native.write("wKeysJustPressed", key)
                    native.run("inventorySubmenu1CheckDirectionButtons")
                    moved = native.read("wInventorySubmenu1CursorPos")
                    assert 0 <= moved < count, (game, level, cursor, key, moved)
                    specs.append(moved)

        box = native.labels["wRingBoxContents"][1]
        native.memory[box:box + 5] = [GREEN_LUCK, 0xff, 0, 0xff, 0xff]
        open_page(native, 2)
        native.write("wActiveRing", 0xff)
        actions = bytearray()
        for cursor, key, boxing, active in ((0x0f, 1, 0, 0xff), (0x10, 2, 0, 0xff),
                                           (0x10, 1, 0, GREEN_LUCK), (0x10, 1, 0, 0xff),
                                           (0x12, 1, 0, 0), (0x11, 1, 0, 0xff),
                                           (0x10, 1, 1, GREEN_LUCK if game == "ages" else 0xff)):
            native.write("wInventorySubmenu1CursorPos", cursor)
            native.write("wKeysJustPressed", key)
            native.write("wPaletteThread_mode", 0)
            if game == "seasons":
                native.write("wInBoxingMatch", boxing)
            native.run("inventoryMenuState1@subscreen1")
            assert native.read("wActiveRing") == active, (game, cursor, key, boxing, active, native.read("wActiveRing"))
            actions.extend((cursor, key, boxing if game == "seasons" else 0, active))
        if directory is not None:
            save(directory / f"{game}-ring-equipment.orer", b"ORER\x01" + bytes((1 if game == "ages" else 2,)) +
                 positions + specs)
            shells = bytearray()
            native.memory[box:box + 5] = [0xff] * 5
            for level in range(4):
                open_page(native, level)
                rendered = picture(native)
                # The bottom strip is only visible after the text thread initializes.
                # Leave the inactive menu background under the separate native text art.
                shells.extend(rendered[16:].tobytes())
            equipped = sprite(native, 0xec, 4, 1)
            save(directory / f"{game}-ring-equipment.orea", b"OREA\x02" + bytes((1 if game == "ages" else 2,)) +
                 shells + equipped + sprite(native, 0x0c, 2, 1))
            capture_strips(native, game, directory)
        print(f"{game}: {len(specs)} item-screen cursor cases, seven native equip/unequip decisions")
        return actions


def capture_strips(native, game, directory):
    """Capture the original centered title and scrolling description, not dialog text."""
    slots, bank, memory = native.labels["wRingBoxContents"][1], native.labels, native.memory
    native.write("wRingBoxLevel", 1)
    memory[slots:slots + 5] = [0xff] * 5
    open_page(native, 1)
    checkpoint = BytesIO()
    native.emulator.save_state(checkpoint)
    buffer = bank["w7TextGfxBuffer"][1]
    state = bank["w7TextDisplayState"][1]
    timer = bank["w7InvTextScrollTimer"][1]
    palette_bank, palette_at = bank["w2TilesetBgPalettes"]
    raw_palette = bytes(memory[palette_bank, palette_at + 8:palette_at + 16])
    colors = [int.from_bytes(raw_palette[i:i + 2], "little") for i in range(0, 8, 2)]
    rgb = [bytes(((color & 31) << 3, (color >> 5 & 31) << 3, (color >> 10 & 31) << 3)) for color in colors]
    tiles = [[b"".join(rgb[((hi >> bit & 1) << 1) | (lo >> bit & 1)]
                        for bit in range(7, -1, -1))
              for hi in range(256)] for lo in range(256)]

    for ring in range(64):
        checkpoint.seek(0)
        native.emulator.load_state(checkpoint)
        native.run("showItemText2", argument=0x80 | ring)
        native.run("initTextbox")
        native.run("updateTextbox")
        assert native.read("wTextDisplayMode") == 2 and memory[7, state] == 1
        raw = bytes(memory[7, buffer:buffer + 512])
        frames = [raw]
        durations = [1]
        for _ in range(1400):
            native.run("updateTextbox")
            current = bytes(memory[7, buffer:buffer + 512])
            if len(frames) > 1 and current == raw and (memory[7, state], memory[7, timer]) == (1, 40):
                break
            if current == frames[-1]:
                durations[-1] += 1
            else:
                frames.append(current)
                durations.append(1)
        else:
            raise RuntimeError(f"No native scroll loop for ring ${ring:02x}.")
        pixels = bytearray()
        for data in frames:
            for y in range(16):
                for x in range(16):
                    at = x * 32 + y * 2
                    pixels.extend(tiles[data[at]][data[at + 1]])
        pack = b"ORIE\x01" + bytes((ring,)) + struct.pack("<H", len(frames))
        schedule = struct.pack(f"<{len(durations)}H", *durations)
        save(directory / f"{game}-ring-inventory-{ring:02x}.orie", pack + zlib.compress(schedule + pixels, 6))


def probe_damage(game, rom):
    room, start, _ = FIXTURES[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        labels, memory = native.labels, native.memory
        actor = next(slot for slot in range(0xd080, 0xe000, 0x100) if memory[1, slot] and memory[1, slot + 1] == 0x0e)
        link = 0xd000
        for offset, value in ((0, 1), (4, 1), (8, 3), (11, (start & 0xf0) + 8),
                              (13, (start & 15) * 16 + 8), (0x1a, 0xc1), (0x24, 0x80),
                              (0x26, 6), (0x27, 6), (0x29, 1)):
            memory[1, link + offset] = value
        native.run("animateLinkStanding")
        for _ in range(3):
            native.run("setEnemyTargetToLinkPosition")
            native.run("updateEnemies")
        memory[1, link + 11] = memory[1, actor + 11]
        memory[1, link + 13] = memory[1, actor + 13] + 9
        initial = BytesIO()
        native.emulator.save_state(initial)
        records = bytearray()
        for active, expected in ((0xff, 0xfc), (0x00, 0xfc), (GREEN_LUCK, 0xfe)):
            initial.seek(0)
            native.emulator.load_state(initial)
            native.write("wActiveRing", active)
            native.run("checkEnemyAndPartCollisionsIfTextInactive")
            damage = memory[1, labels["w1Link.damageToApply"][1]]
            hit = bytes(memory[1, link + 0x2a:link + 0x2e])
            assert damage == expected and hit == bytes((8, 0x22, 8, 15)), (game, active, damage, hit.hex())
            native.run("linkApplyDamage")
            health = native.read("wLinkHealth")
            assert health == (11 if active == GREEN_LUCK else 10), (game, active, health)
            records.extend(bytes((active, damage)) + hit + bytes((health,)))
        print(f"{game} ${room:04x}: Green Luck Ring cuts blade-trap damage from half to quarter heart with unchanged recoil")
        return records


def save(path, data):
    temporary = path.with_suffix(".tmp")
    temporary.write_bytes(data)
    temporary.replace(path)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    actions = probe_menu(args.game, args.rom, args.art_directory)
    damage = probe_damage(args.game, args.rom)
    if args.art_directory is not None:
        save(args.art_directory / f"{args.game}-ring-equipment.oret", b"ORET\x02" + actions + damage)
