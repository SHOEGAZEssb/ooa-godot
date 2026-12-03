"""Trace ordinary pits, stairs, and genuine dry side-view room movement."""

import argparse
from hashlib import md5, sha256
from pathlib import Path
import tempfile

from pyboy import PyBoy

from trace_ground_walking import BASE, LINK, PINS


def trace(rom, symbols, game, stairs=False, sideview=None):
    ages = game == "ages"
    labels = {}
    for line in symbols.splitlines():
        fields = line.split()
        if len(fields) != 2:
            continue
        location, label = fields
        if ":" in location:
            bank, address = location.split(":")
            labels[label] = int(bank, 16), int(address, 16)
        elif len(location) == 8 and location.startswith("0000"):
            labels[label] = 0, int(location, 16)

    emulator = PyBoy(str(rom), window="null", cgb=True,
                     sound_emulated=False, log_level="ERROR")
    memory = emulator.memory

    def write(name, value):
        memory[labels[name][1]] = value

    def read(name):
        return memory[labels[name][1]]

    def link(name):
        return memory[1, labels["w1Link." + name][1]]

    def run(*routines, boot=False):
        code = [
            0xf3, 0x31, 0x10, 0xc1, 0xaf, 0xe0, 0x40,   # DI, stack, LCD off
            0x3e, 1, 0xe0, 0x70,                        # WRAM bank 1
        ]
        for routine in routines:
            bank, address = labels[routine]
            code.extend((0x3e, bank or 1, 0xe0, 0x97, 0xea, 0, 0x20, 0x16, 0xd0,
                         0xcd, address & 255, address >> 8))
        code.extend((0x18, 0xfe))
        memory[BASE:BASE + len(code)] = code
        if boot:
            def start(_):
                if ages:
                    write("wActiveGroup", 6 if sideview else 4)
                    write("wLoadedTilesetLayout", 0xff)
                write("wActiveRoom", (5 if sideview else 9) if ages else (0x14 if stairs else 0x15))
                write("wLinkObjectIndex", 0xd0)
                emulator.register_file.PC = BASE
            emulator.hook_register(0, 0x100, start, None)
        else:
            emulator.register_file.PC = BASE
        for _ in range(120):
            emulator.tick(1, False)
            if emulator.register_file.PC == BASE + len(code) - 2:
                return
        raise RuntimeError(f"Native terrain routine did not return: {routines}")

    try:
        emulator.set_emulation_speed(0)
        dungeon = ("loadDungeonLayout",) if ages and not sideview else ()
        run("loadScreenMusicAndSetRoomPack", "loadTilesetData", "loadTilesetGraphics", *dungeon,
            "loadTilesetAndRoomLayout", "loadRoomCollisions", "generateVramTilesWithRoomChanges",
            "initializeRoomBoundaryAndLoadAnimations", "specialObjectSetOamVariables", boot=True)
        for field, value in (("enabled", 1), ("state", 1), ("direction", 1), ("visible", 0x80)):
            memory[1, labels["w1Link." + field][1]] = value
        # Isolated Ages fixture near ordinary pits; Seasons uses the measured entrance.
        y, x = (0x82, 0x98) if ages else (0x38, 0x96 if stairs else 0x09)
        memory[1, LINK + 10:LINK + 14] = [0x80, y, 0x80, x]
        write("wScrollMode", 1)
        write("wActiveRing", 0xff)
        write("wLinkHealth", 12)
        write("wLinkMaxHealth", 12)
        run("updateLinkLocalRespawnPosition", "animateLinkStanding")

        if sideview:
            # Use the verified entrance coordinates, with no reward actors or text.
            memory[1, LINK + 10:LINK + 14] = [0, 0x08, 0, 0x28]
            memory[1, labels["w1Link.direction"][1]] = 2
            route = ((0x80, 113), (0x10, 64))
            if sideview == "route":
                route += ((0x40, 48), (0x10, 20), (0x20, 20), (0x80, 48), (0x20, 64), (0x40, 115))
            else:
                route += ((0x40, 16), (0x20, 20), (0, 40))
            records = bytearray()
            for buttons, duration in route:
                for _ in range(duration):
                    write("wKeysPressed", buttons)
                    run("updateSpecialObjects", "loadLinkAndCompanionAnimationFrame")
                    records.append(buttons)
                    records.extend(memory[1, LINK + 10:LINK + 14])
                    records.extend((read("wActiveTileType"), read("wLastActiveTileType"),
                                    link("adjacentWallsBitset"), link("angle"), link("direction"),
                                    read("wLinkClimbingVine"), read("wLinkInAir")))
            print(f"Native side-view {sideview}: {len(records)//12} ticks, SHA-256: {sha256(records).hexdigest()}")
            return

        records = bytearray()
        tick = 0
        route = (((0x20, 46), (0x80, 71), (0, 3), (0x40, 71)) if stairs else
                 ((0x10, 26), (0, 95), (0x10, 12 if ages else 25), (0x20, 12), (0, 8)))
        stair_count = 0
        for buttons, duration in route:
            for _ in range(duration):
                tick += 1
                write("wKeysPressed", buttons)
                run("updateSpecialObjects", "loadLinkAndCompanionAnimationFrame")
                values = bytes(memory[1, LINK + 10:LINK + 14]) + bytes((
                    read("wActiveTileType"), read("wStandingOnTileCounter"),
                    link("state"), link("substate"), link("counter1"), link("animMode"),
                    link("var31"), link("var32"), link("direction"), link("visible"),
                    read("wLinkHealth")))
                if stairs:
                    run("func_60e9")
                    if read("wLinkForceState") or link("state") != 1 or read("wActiveRoom") != 0x14:
                        raise RuntimeError(f"Unexpected warp or state change on native stairs at tick {tick}.")
                    stair_count += values[4] == 6
                    records.extend(values[:5] + bytes((link("adjacentWallsBitset"),)))
                    print(tick, values[:5].hex(), link("adjacentWallsBitset"))
                    continue
                state, substate = values[6:8]
                phase = 0 if state == 1 else substate + 1
                fall_frame = values[10] - 8 if phase == 2 else 0
                print(tick, values.hex())
                records.extend(values[:4] + bytes((phase, values[5], fall_frame, values[-1])))
        if stairs and not stair_count:
            raise RuntimeError("The route never reached the native staircase.")
        name = f"stairs ({stair_count} stair ticks)" if stairs else "pit"
        print(f"Native {name} trace: {tick} ticks, SHA-256: {sha256(records).hexdigest()}")
    finally:
        emulator.stop(save=False)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("rom", type=Path)
    parser.add_argument("--game", choices=("ages", "seasons"), default="seasons")
    fixture = parser.add_mutually_exclusive_group()
    fixture.add_argument("--stairs", action="store_true")
    fixture.add_argument("--sideview", choices=("route", "fall"))
    args = parser.parse_args()
    if args.stairs and args.game != "seasons":
        parser.error("--stairs is a Seasons fixture")
    if args.sideview and args.game != "ages":
        parser.error("--sideview is an Ages fixture")
    data = args.rom.read_bytes()
    if len(data) != 0x100000 or md5(data, usedforsecurity=False).hexdigest() != PINS[args.game]:
        raise ValueError(f"{args.game} ROM does not match the pinned build.")
    symbols = args.rom.with_suffix(".sym").read_text(encoding="utf-8")
    with tempfile.TemporaryDirectory() as work:
        rom = Path(work) / f"{args.game}.gbc"
        rom.write_bytes(data)
        trace(rom, symbols, args.game, args.stairs, args.sideview)


if __name__ == "__main__":
    main()
