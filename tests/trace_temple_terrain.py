"""Trace ordinary pits and walking stairs in spring Temple Remains."""

import argparse
from hashlib import md5, sha256
from pathlib import Path
import tempfile

from pyboy import PyBoy

from trace_ground_walking import BASE, LINK, PINS


def trace(rom, symbols, stairs=False):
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
                write("wActiveRoom", 0x14 if stairs else 0x15)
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
        run("loadScreenMusicAndSetRoomPack", "loadTilesetData", "loadTilesetGraphics",
            "loadTilesetAndRoomLayout", "loadRoomCollisions", "generateVramTilesWithRoomChanges",
            "initializeRoomBoundaryAndLoadAnimations", "specialObjectSetOamVariables", boot=True)
        for field, value in (("enabled", 1), ("state", 1), ("direction", 1), ("visible", 0x80)):
            memory[1, labels["w1Link." + field][1]] = value
        # The measured eastward room transition lands at these exact 8.8 coordinates.
        memory[1, LINK + 10:LINK + 14] = [0x80, 0x38, 0x80, 0x96 if stairs else 0x09]
        write("wScrollMode", 1)
        write("wActiveRing", 0xff)
        write("wLinkHealth", 12)
        write("wLinkMaxHealth", 12)
        run("updateLinkLocalRespawnPosition", "animateLinkStanding")

        records = bytearray()
        tick = 0
        route = (((0x20, 46), (0x80, 71), (0, 3), (0x40, 71)) if stairs else
                 ((0x10, 26), (0, 95), (0x10, 25), (0x20, 12), (0, 8)))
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
    parser.add_argument("seasons", type=Path)
    parser.add_argument("--stairs", action="store_true")
    args = parser.parse_args()
    data = args.seasons.read_bytes()
    if len(data) != 0x100000 or md5(data, usedforsecurity=False).hexdigest() != PINS["seasons"]:
        raise ValueError("Seasons ROM does not match the pinned build.")
    symbols = args.seasons.with_suffix(".sym").read_text(encoding="utf-8")
    with tempfile.TemporaryDirectory() as work:
        rom = Path(work) / "seasons.gbc"
        rom.write_bytes(data)
        trace(rom, symbols, args.stairs)


if __name__ == "__main__":
    main()
