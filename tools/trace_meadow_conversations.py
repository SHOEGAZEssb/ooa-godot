"""Verify the original Ages opening conversations by walking from a fresh file."""
import argparse
from hashlib import md5
from pathlib import Path
from capture_file_menu import INPUT
from capture_prologue import EXPECTED_START, location
from native_lookup import PINS
from native_startup import NativeStartup
from trace_camp_conversations import at_gate


def position(native):
    return location(native.memory(), "ages")[0]


def wait_until(native, target, key=None, *, limit):
    for update in range(limit):
        ram = native.memory()
        if target(ram):
            return
        buttons = ("a",) if at_gate(ram) and update % 8 == 0 else (() if ram[0xba0] or key is None else (key,))
        native.tick(*buttons)
    raise RuntimeError(f"Original meadow route missed a gate near {position(native)}.")


def walk_to_boulder(native):
    for tick in range(1, 6236):
        native.tick(*((INPUT[tick],) if tick in INPUT else ()))
    wait_until(native, lambda ram: location(ram, "ages")[0] == EXPECTED_START["ages"] and
               ram[0x2ef] == 1 and not ram[0xba0] and not ram[0x4ab], limit=6500)
    for count, keys in ((30, ()), (221, ("up",))):
        for _ in range(count):
            native.tick(*keys)
    wait_until(native, lambda ram: ram[0xce8] != 0, limit=4000)
    assert position(native) == (0, 0x6a, 72, 72, 0)
    for button, count in (("left", 115), ("up", 140), ("left", 95), ("up", 9), ("left", 21)):
        for _ in range(count):
            native.tick(button)
    assert position(native)[:4] == (0, 0x59, 119, 79)
    wait_until(native, lambda ram: ram[0xfd0] == 4, limit=6000)


def verify_stone_talk(native):
    walk_to_boulder(native)
    assert position(native) == (0, 0x59, 56, 72, 0)
    wait_until(native, lambda _: position(native)[2] == 24, "left", limit=60)
    native.tick()
    native.tick("a")
    assert not native.memory()[0xba0]
    for _ in range(24):
        native.tick("up")
    assert position(native) == (0, 0x59, 24, 68, 0)
    for _ in range(2):
        native.tick()
        native.tick("a")
        ram = native.memory()
        assert ram[0xba0] and int.from_bytes(ram[0xba2:0xba4], "little") == 0x050b
        wait_until(native, lambda ram: not ram[0xba0], limit=4000)
        assert native.memory()[0xfd0] == 4
    wait_until(native, lambda _: position(native)[3] == 72, "down", limit=30)
    wait_until(native, lambda _: position(native)[2] == 40, "right", limit=50)
    push_boulder(native)
    print("Ages: collision at (24, 68), immediate TX_010b twice, then the boulder starts moving.")


def walk_to_meadow(native):
    walk_to_boulder(native)
    push_boulder(native)
    for tick in range(800):
        ram = native.memory()
        if ram[0xba0]:
            native.tick(*(("a",) if at_gate(ram) and tick % 8 == 0 else ()))
        else:
            native.tick("right" if 700 <= tick < 717 else "up")
    if position(native) != (0, 0x39, 72, 56, 0):
        raise ValueError(f"Unexpected meadow entrance: {position(native)}.")


def push_boulder(native):
    wait_until(native, lambda _: position(native)[2] <= 40, "left", limit=60)
    wait_until(native, lambda _: position(native)[3] <= 39, "up", limit=100)
    wait_until(native, lambda ram: ram[0xfd0] == 6, "right", limit=180)


def verify(native, *, enter_song=True, revisit=False):
    walk_to_meadow(native)

    def approach(button, pixel):
        axis = 2 if button in ("left", "right") else 3
        positive = button in ("right", "down")
        wait_until(native, lambda _: (position(native)[axis] >= pixel if positive else
                                      position(native)[axis] <= pixel), button, limit=100)

    def talk(text, prior, next_mask):
        assert native.read(0xcfde) == prior
        native.tick()
        native.tick("a")
        wait_until(native, lambda ram: bool(ram[0xba0]) and ram[0xfde] == next_mask, limit=1400)
        ram = native.memory()
        assert int.from_bytes(ram[0xba2:0xba4], "little") == text + 0x400, (text, position(native))
        wait_until(native, lambda ram: not ram[0xba0], limit=4000)
        for _ in range(32):
            native.tick()
        print(f"Ages meadow 0x{text:04x} at {position(native)[2:4]}: {prior:02x} → {next_mask:02x}.")

    talk(0x3214, 0, 1)
    if revisit:
        approach("down", 98)
        approach("left", 55)

        def in_control(ram, room):
            return position(native)[1] == room and ram[0xd00] == ram[0x2ef] == 1

        wait_until(native, lambda ram: in_control(ram, 0x49), "down", limit=160)
        for _ in range(10):
            native.tick()
        wait_until(native, lambda ram: in_control(ram, 0x39), "up", limit=160)
        assert native.read(0xcfde) == 1
        approach("up", 98)
        approach("right", 72)
        approach("up", 56)
    approach("down", 72)
    approach("right", 91)
    talk(0x2510, 1, 5)
    approach("down", 95)
    approach("right", 120)
    approach("up", 92)
    talk(0x5704, 5, 13)
    approach("down", 101)
    approach("right", 136)
    approach("up", 92)
    talk(0x5705, 13, 15)
    approach("down", 102)
    approach("left", 75)
    approach("up", 56)
    approach("right", 76)
    talk(0x5703, 15, 31)
    if not enter_song:
        return
    approach("right", 96)
    wait_until(native, lambda ram: bool(ram[0xba0]) and
               int.from_bytes(ram[0xba2:0xba4], "little") == 0x5706 + 0x400, limit=500)
    wait_until(native, lambda ram: ram[0x2ef] not in (0, 1), limit=8000)
    assert native.read(0xc2ef) == 6 and position(native) == (0, 0x39, 96, 56, 1)
    print("Ages meadow: all five cues and the eastward approach open 0x5706 before Nayru's song.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("rom", type=Path)
    parser.add_argument("--gambatte", type=Path, required=True)
    parser.add_argument("--stone-talk", action="store_true")
    args = parser.parse_args()
    if md5(args.rom.read_bytes(), usedforsecurity=False).hexdigest() != PINS["ages"]:
        raise ValueError("The ROM does not match the pinned Ages build.")
    with NativeStartup(args.gambatte, args.rom) as replay:
        (verify_stone_talk if args.stone_talk else verify)(replay)
