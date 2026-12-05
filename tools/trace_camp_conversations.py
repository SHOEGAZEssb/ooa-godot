"""Verify the original Seasons camp talk gate by walking from a fresh file."""
import argparse
from hashlib import md5
from pathlib import Path

from capture_file_menu import INPUT
from capture_prologue import EXPECTED_START, location, text_gate
from native_lookup import PINS
from native_startup import NativeStartup


def at_gate(ram):
    # Also handle inline stop commands used by the camp conversations.
    state, flags, column = ram[0x70c0], ram[0x70c1], ram[0x70d0]
    return text_gate(ram) or (ram[0xba0] not in (0, 0x80) and not ram[0xba1]
                              and state in (2, 4, 10) and flags & 0x23 == 2 and not ram[0x70ea]
                              and (column == 16 or column < 16 and not ram[0x7400 + column]))


def enter(native):
    for frame in range(1, 6236):
        native.tick(*((INPUT[frame],) if frame in INPUT else ()))
    for update in range(5000):
        ram = native.memory()
        where, _, disabled = location(ram, "seasons")
        if (where == EXPECTED_START["seasons"] and ram[0x2ef] == 1 and not disabled & 0x81
                and not ram[0xba0] and not ram[0x4ab]):
            for duration, buttons in ((30, ()), (154, ("right",)), (23, ("up",)), (5, ())):
                for _ in range(duration):
                    native.tick(*buttons)
            return
        native.tick(*(("a",) if at_gate(ram) and update % 8 == 0 else ()))
    raise RuntimeError("The opening never handed control to Link.")


def verify(native, *, revisit=False):
    def position():
        return location(native.memory(), "seasons")[0]

    def move(direction, target):
        increasing = direction in ("right", "down")
        component = 2 if direction in ("left", "right") else 3
        for _ in range(140):
            current = position()[component]
            if (increasing and current >= target) or (not increasing and current <= target):
                return
            native.tick(direction)
        raise RuntimeError(f"Cannot reach {direction} waypoint {target}: {position()}.")

    def scroll(direction, room):
        for _ in range(240):
            ram = native.memory()
            if position()[1] == room and ram[0xd00] == ram[0x2ef] == 1:
                return
            native.tick(direction)
        raise RuntimeError(f"Cannot scroll {direction} to room ${room:02x}: {position()}.")

    def talk(text, before, after):
        native.tick()
        native.tick("a")
        for _ in range(120):
            ram = native.memory()
            if ram[0xba0]:
                break
            native.tick()
        else:
            raise RuntimeError(f"No response at {position()}.")
        # Internal text index includes the four dictionary pages.
        assert int.from_bytes(ram[0xba2:0xba4], "little") == text + 0x400, (text, position())
        assert ram[0xfd3] == before, (text, ram[0xfd3], before)
        for i in range(2000):
            ram = native.memory()
            if not ram[0xba0] and ram[0xfd3] == after:
                print(f"{text:04x} at {position()[2:4]}: {before:02x} → {after:02x}, {i} updates")
                return
            native.tick(*(("a",) if at_gate(ram) and i % 8 == 0 else ()))
        raise RuntimeError(f"Dialogue {text:04x} did not finish with cues {after:02x}.")

    enter(native)
    talk(0x0c00, 0x00, 0x01)
    if revisit:
        move("down", 72)
        scroll("left", 0x97)
        for _ in range(10):
            native.tick()
        scroll("right", 0x98)
        assert native.memory()[0xfd3] == 1, "The original troupe cues survive leaving and returning."
        print("Seasons: returning from the wagon retains the first camp conversation.")
    move("right", 56)
    move("down", 91)
    talk(0x0c04, 0x01, 0x11)
    talk(0x0c05, 0x11, 0x11)
    move("up", 48)
    move("right", 72)
    move("up", 42)
    talk(0x0c06, 0x11, 0x31)
    talk(0x0c06, 0x31, 0x31)
    move("down", 49)
    move("right", 116)
    move("down", 58)
    talk(0x0c02, 0x31, 0x35)
    move("left", 100)
    move("down", 89)
    move("right", 104)
    talk(0x0c03, 0x35, 0x3d)
    move("left", 96)
    talk(0x0c01, 0x3d, 0x3f)
    move("up", 48)
    move("left", 72)
    move("up", 42)
    talk(0x0c07, 0x3f, 0x7f)
    for i in range(30):
        ram = native.memory()
        if ram[0x2ef] == 6:
            assert ram[0xfd3] == 0x80 and i == 11, (i, ram[0xfd3])
            print("Din's dance: original white fade hands off after 11 updates.")
            return
        native.tick()
    raise RuntimeError("The final conversation did not trigger the dance.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("rom", type=Path)
    parser.add_argument("--gambatte", type=Path, required=True)
    parser.add_argument("--revisit", action="store_true", help="Leave and return after the first camp conversation.")
    args = parser.parse_args()
    if md5(args.rom.read_bytes(), usedforsecurity=False).hexdigest() != PINS["seasons"]:
        raise ValueError("The ROM does not match the pinned Seasons build.")
    with NativeStartup(args.gambatte, args.rom) as replay:
        verify(replay, revisit=args.revisit)
