"""Trace fixed Tektite jumps in the original Oracle of Ages room engine."""

import argparse
from hashlib import sha256
from importlib.metadata import version
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools"))
from native_lookup import NativeLookup, PINS

from capture_tektites import load_tektites

FIELDS = (4, 6, 7, 9, 10, 11, 12, 13, 14, 15, 20, 21, 0x1a, 0x20, 0x21, 0x30, 0x31)


def trace(rom, room, seed, target, show_rows):
    with NativeLookup("ages", rom, PINS["ages"]) as native:
        slots = load_tektites(native, room)
        memory = native.memory
        native.write("wScrollMode", 1)
        native.write("hRng1", seed & 0xff)
        native.write("hRng2", seed >> 8)
        memory[1, 0xd00b], memory[1, 0xd00d] = target
        data = bytearray()
        leaps = set()
        for tick in range(1, 641):
            native.write("wFrameCounter", tick & 0xff)
            native.run("setEnemyTargetToLinkPosition")
            native.run("updateEnemies")
            rng = bytes((native.read("hRng1"), native.read("hRng2")))
            rows = [bytes(memory[1, base + i] for i in FIELDS) for base in slots]
            data.extend(rng + b"".join(rows))
            for row in rows:
                if row[0] == 0x0b and row[8:10] == b"\0\0":
                    leaps.add((int.from_bytes(row[10:12], "little", signed=True), row[15]))
            if show_rows:
                print(tick, rng.hex(), *(row.hex() for row in rows))
        print(f"Ages ${room:04x} seed=${seed:04x} target={target}: 640 updates, leaps={sorted(leaps)}, "
              f"SHA={sha256(data).hexdigest()}")


def trace_contact(rom):
    for height in (0, -6, -7, -8, -18):
        with NativeLookup("ages", rom, PINS["ages"]) as native:
            actor, = load_tektites(native, 0x0031)
            memory = native.memory
            native.write("wScrollMode", 1)
            native.run("updateEnemies")
            x, y = memory[1, actor + 13], memory[1, actor + 11]
            memory[1, actor + 14:actor + 16] = [0, height & 0xff]
            for field, value in (("enabled", 1), ("state", 1), ("collisionType", 0x80),
                                 ("collisionRadiusY", 6), ("collisionRadiusX", 6), ("health", 1)):
                memory[1, native.labels["w1Link." + field][1]] = value
            native.write("wActiveRing", 0xff)
            native.write("wLinkHealth", 12)
            native.write("wLinkMaxHealth", 12)
            memory[1, 0xd00a:0xd00e] = [0x80, y + 4, 0x80, x + 10]
            native.run("animateLinkStanding")
            trace = bytearray()
            for tick in range(50):
                native.write("wFrameCounter", tick)
                native.run("updateSpecialObjects")
                native.run("checkEnemyAndPartCollisionsIfTextInactive")
                trace.extend(bytes(memory[1, 0xd00a:0xd00e]))
                trace.extend((native.read("wLinkHealth"), memory[1, 0xd025], memory[1, 0xd02b],
                              memory[1, 0xd02c], memory[1, 0xd02d]))
            print(f"Ages $0031 Tektite height {height}: first={trace[:9].hex()} SHA={sha256(trace).hexdigest()}")


def trace_defeat(rom, height=0):
    with NativeLookup("ages", rom, PINS["ages"]) as native:
        actor, = load_tektites(native, 0x0031)
        memory = native.memory
        x, y = memory[1, actor + 13], memory[1, actor + 11]
        native.write("wScrollMode", 1)
        native.write("wSwordLevel", 1)
        native.write("wInventoryA", 5)
        native.write("wActiveRing", 0xff)
        native.write("wLinkHealth", 12)
        native.write("wLinkMaxHealth", 12)
        native.run("specialObjectSetOamVariables")
        native.run("updateEnemies")
        memory[1, actor + 14:actor + 16] = [0, height & 0xff]
        for field, value in (("enabled", 1), ("state", 1), ("collisionType", 0x80),
                             ("collisionRadiusY", 6), ("collisionRadiusX", 6), ("health", 1),
                             ("direction", 1), ("visible", 0xc1), ("yh", y), ("xh", x - 17),
                             ("invincibilityCounter", 90)):
            memory[1, native.labels["w1Link." + field][1]] = value
        native.run("animateLinkStanding")
        for tick in range(40):
            native.write("wFrameCounter", tick)
            native.write("wKeysPressed", int(tick == 0))
            native.run("updateSpecialObjects")
            native.run("updateItems")
            native.run("setEnemyTargetToLinkPosition")
            if memory[1, actor + 0x2b] or memory[1, actor + 0x2d] or not memory[1, actor + 0x29]:
                native.run("updateEnemies")
            native.run("updateParts")
            native.run("loadLinkAndCompanionAnimationFrame")
            native.run("updateItemsPost")
            native.run("checkEnemyAndPartCollisionsIfTextInactive")
            smoke = [slot for slot in range(16) if memory[1, 0xd0c0 + slot * 0x100]
                     and memory[1, 0xd0c1 + slot * 0x100] == 2]
            print(f"{tick + 1:02d}", bytes(memory[1, actor + 10:actor + 16]).hex(),
                  bytes(memory[1, actor + off] for off in (0x29, 0x2b, 0x2c, 0x2d)).hex(),
                  native.read("wNumEnemies"), smoke)



def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ages", type=Path)
    parser.add_argument("--rows", action="store_true")
    parser.add_argument("--contact", action="store_true", help="compare grounded and airborne native body checks")
    parser.add_argument("--defeat", action="store_true", help="trace a native grounded L1 strike through smoke and count")
    parser.add_argument("--height", type=int, default=0, help="override vertical offset in the strike fixture")
    args = parser.parse_args()
    if version("pyboy") != "2.9.0":
        raise RuntimeError("Install the pinned PyBoy 2.9.0 dependency.")
    if args.contact:
        trace_contact(args.ages)
        return
    if args.defeat:
        trace_defeat(args.ages, args.height)
        return
    for room, seed, target in ((0x0031, 0x1234, (0x38, 0x68)), (0x0031, 0x715a, (0x00, 0x20)),
                               (0x0119, 0x1234, (0x58, 0xa8))):
        trace(args.ages, room, seed, target, args.rows)


if __name__ == "__main__":
    main()
