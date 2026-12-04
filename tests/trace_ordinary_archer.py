"""Trace the original fixed outdoor Masked Moblin and arrow part in Ages."""

import argparse
from hashlib import md5, sha256
from importlib.metadata import version
from pathlib import Path
import tempfile

from pyboy import PyBoy

from trace_ground_walking import BASE, LINK, PINS


def trace(rom, symbols, seed, target, concurrent_loot=False):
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

    def run(*routines, boot=False):
        code = [
            0xf3, 0x31, 0x10, 0xc1,
            0xaf, 0xe0, 0x40,               # LCD off
            0x3e, 1, 0xe0, 0x70,             # WRAM bank 1
        ]
        for routine, arg, *slot in routines:
            bank, address = labels[routine]
            if slot:
                code.extend((0x16, slot[0]))
            code.extend((0x3e, bank or 1, 0xe0, 0x97, 0xea, 0, 0x20, 0x3e, arg,
                         0xcd, address & 255, address >> 8))
        code.extend((0x18, 0xfe))
        memory[BASE:BASE + len(code)] = code
        if boot:
            def start(_):
                write("wActiveRoom", 0x62)
                write("wLoadedTilesetLayout", 0xff)
                write("wLinkObjectIndex", 0xd0)
                write("wcc05", 2)            # ordinary enemy pointer admission
                emulator.register_file.PC = BASE
            emulator.hook_register(0, 0x100, start, None)
        else:
            emulator.register_file.PC = BASE
        for _ in range(120):
            emulator.tick(1, False)
            if emulator.register_file.PC == BASE + len(code) - 2:
                return
        raise RuntimeError("The native archer routine did not return")

    def raw(offset, address):
        return bytes(memory[1, address + offset + index] for index in range(0x40))

    try:
        emulator.set_emulation_speed(0)
        run(("loadScreenMusicAndSetRoomPack", 0), ("loadTilesetData", 0),
            ("loadTilesetAndRoomLayout", 0), ("loadRoomCollisions", 0), ("refreshObjectGfx", 0),
            ("parseObjectData", 0), boot=True)
        slots = [address for address in range(0xd000, 0xe000, 0x100)
                 if memory[1, address + 0x80] and memory[1, address + 0x81] == 0x20]
        if len(slots) != 1 or tuple(raw(0x80, slots[0])[10:14]) != (0, 0x48, 0, 0x48):
            raise RuntimeError("The original outdoor Masked Moblin did not load at its fixed position.")
        write("hRng1", seed & 0xff)
        write("hRng2", seed >> 8)
        write("wScrollMode", 1)
        if concurrent_loot:
            write("wc608", 1)
        memory[1, LINK + 11], memory[1, LINK + 13] = target
        trace_rows = bytearray()
        first_arrow = None
        for tick in range(1, 83 if concurrent_loot else 385):
            write("wFrameCounter", tick & 0xff)
            if concurrent_loot and tick == 15:
                # The arrow already owns its first slot. Trigger the ordinary death entry in a fixed state.
                write("hActiveObjectType", 0x80)
                run(("enemyDie", 0, slots[0] >> 8))
                write("hRng1", 1)
                write("hRng2", 0)
            run(("setEnemyTargetToLinkPosition", 0), ("updateEnemies", 0), ("updateParts", 0))
            if concurrent_loot:
                parts = []
                for address in range(0xd000, 0xe000, 0x100):
                    data = raw(0xc0, address)
                    if data[0] and data[1] in (1, 2, 0x1a):
                        parts.append(((address >> 8) & 15, *[data[i] for i in
                            (1, 2, 4, 6, 9, 10, 11, 12, 13, 14, 15, 0x1a)]))
                trace_rows.append(len(parts))
                for part in parts:
                    trace_rows.extend(part)
                print("SHARED_PARTS", tick, parts)
                continue
            moblin = raw(0x80, slots[0])
            arrows = [raw(0xc0, address) for address in range(0xd000, 0xe000, 0x100)
                      if memory[1, address + 0xc0] and memory[1, address + 0xc1] == 0x1a]
            trace_rows.extend((memory[labels["hRng1"][1]], memory[labels["hRng2"][1]]))
            trace_rows.extend(moblin[10:14] + bytes((moblin[4], moblin[6], moblin[9],
                moblin[0x21] & 1, moblin[0x20], moblin[0x30], len(arrows))))
            for arrow in arrows:
                trace_rows.extend(arrow[10:16] + bytes((arrow[9], arrow[6])))
            if first_arrow is None and arrows:
                first_arrow = tick
        print(f"Ages $0062 seed={seed:04x} target={target}: arrow={first_arrow}, SHA={sha256(trace_rows).hexdigest()}")
    finally:
        emulator.stop(save=False)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ages", type=Path)
    parser.add_argument("--concurrent-loot", action="store_true", help="trace simultaneous native arrow, smoke and item slots")
    args = parser.parse_args()
    if version("pyboy") != "2.9.0":
        raise RuntimeError("Install the pinned PyBoy 2.9.0 dependency.")
    data = args.ages.read_bytes()
    if len(data) != 0x100000 or md5(data, usedforsecurity=False).hexdigest() != PINS["ages"]:
        raise ValueError("Ages ROM does not match the pinned build.")
    symbols = args.ages.with_suffix(".sym").read_text(encoding="utf-8")
    with tempfile.TemporaryDirectory() as work:
        rom = Path(work) / "ages.gbc"
        rom.write_bytes(data)
        if args.concurrent_loot:
            trace(rom, symbols, 0x4f3a, (0x38, 0x78), concurrent_loot=True)
        else:
            for seed, target in ((0x49b4, (0x58, 0x28)), (0x4f3a, (0x38, 0x78)), (1, (0x18, 0x48))):
                trace(rom, symbols, seed, target)


if __name__ == "__main__":
    main()
