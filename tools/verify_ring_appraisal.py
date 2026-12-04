"""Measure the original returning-customer ring appraisal flow in both US ROMs."""

import argparse
from pathlib import Path
import struct

from native_lookup import NativeLookup, PINS
from verify_dungeon_treasure import load_room

ROOMS = {"ages": 0x02ee, "seasons": 0x0191}
RING = 0x2c


def text_id(native):
    return ((native.read("wTextIndexH") - 4) << 8) | native.read("wTextIndexL")


def approach(native):
    # The original solid counter pushes Link to $40, which is within the facing
    # A-button hitbox. The only setup is Link immediately below that counter.
    for field, value in (("enabled", 1), ("state", 1), ("collisionType", 0x80),
                         ("collisionRadiusY", 6), ("collisionRadiusX", 6), ("health", 1),
                         ("direction", 0), ("visible", 0xc1), ("yh", 0x3c), ("xh", 0x50)):
        native.memory[1, native.labels["w1Link." + field][1]] = value
    native.run("animateLinkStanding")
    for _ in range(3):
        native.run("updateInteractions")
    native.write("wGameKeysJustPressed", 1)
    native.run("linkInteractWithAButtonSensitiveObjects")
    native.write("wGameKeysJustPressed", 0)
    for _ in range(9):
        native.run("updateInteractions")


def run_case(game, rom, balance, choice, duplicate=False, total=0):
    with NativeLookup(game, rom, PINS[game]) as native:
        read, write, memory = native.read, native.write, native.memory
        load_room(native, game, ROOMS[game])
        native.run("setGlobalFlag", argument=8)
        wallet, pouch, collection = (native.labels[label][1] for label in
                                     ("wNumRupees", "wUnappraisedRings", "wRingsObtained"))
        bcd = int(str(balance), 16)
        memory[wallet:wallet + 2] = list(bcd.to_bytes(2, "little"))
        memory[pouch:pouch + 64] = [RING | 0x40] + [0xff] * 63
        memory[collection:collection + 8] = list((1 << RING if duplicate else 0).to_bytes(8, "little"))
        write("wNumRingsAppraised", total)
        native.run("getNumUnappraisedRings")

        approach(native)

        def text():
            return text_id(native)

        assert text() == 0x3003 and read("wTextIsActive"), (game, text())
        write("wSelectedTextOption", 0)
        write("wTextIsActive", 0)
        native.run("updateInteractions")
        assert read("wRingMenu_mode") == 0 and read("wOpenedMenuType") == 4, (game, "no menu")
        native.run("ringMenu_state0")

        def step(button=0, option=0):
            write("wTextIsActive", 0)
            write("wKeysJustPressed", button)
            write("wSelectedTextOption", option)
            native.run(f"ringMenu_unappraisedRings_state{read('wSubmenuState')}")
            return text()

        def funds():
            return int(bytes(memory[wallet:wallet + 2])[::-1].hex())

        assert (current := step()) == 0x3004, (hex(current), read("wSubmenuState"), read("wRingMenu_mode"))
        assert step(1) == 0x3005
        after_confirm = step(option=choice)
        success = choice == 0 and balance >= 20
        assert funds() == balance - 20 * success
        assert read("wNumRingsAppraised") == min(255, total + success)
        if choice:
            assert step() == 0x3004 and read("wSubmenuState") == 0
            assert memory[pouch] == RING | 0x40
        elif not success:
            assert after_confirm == 0x3006 and read("wSubmenuState") == 5
            assert memory[pouch] == RING | 0x40
        else:
            assert after_confirm == 0x301c and memory[pouch] == RING
            assert memory[collection + RING // 8] == (1 << (RING % 8) if duplicate else 0)
            assert step() == 0x3080 + RING and memory[pouch] == RING
            assert step() == (0x3007 if duplicate else 0x3017)
            assert memory[pouch] == 0xff and memory[collection + RING // 8] == 1 << (RING % 8)
            assert funds() == balance - 20
            for _ in range(40):
                step()
                assert funds() == balance - 20
            assert step() == (0x303c if total == 99 else 0x3002)
        expected = min(999, balance - 20 * success + 30 * (success and duplicate))
        assert funds() == expected, (game, balance, choice, duplicate, funds(), expected)
        print(f"{game} ${ROOMS[game]:04x}: {balance} rupees, confirm={not choice}, "
              f"duplicate={duplicate}, final={funds()}, appraised={read('wNumRingsAppraised')}")
        return struct.pack("<HBBBBHHBB", balance, choice, duplicate, total, RING,
                           after_confirm, funds(), read("wNumRingsAppraised"), memory[pouch])


def first_visit(native, game, collect_art=None):
    """Run the actual introductory conversation and the two placed gift interactions."""
    load_room(native, game, ROOMS[game])
    pouch = native.labels["wUnappraisedRings"][1]
    native.memory[pouch:pouch + 64] = [0xff] * 64
    native.write("wIsLinkedGame", 0)
    native.write("wObtainedRingBox", 0)
    native.write("wRingBoxLevel", 0)
    native.run("unsetGlobalFlag", argument=8)
    approach(native)
    published = []
    for _ in range(90):
        if native.read("wOpenedMenuType") == 4:
            break
        if native.read("wTextIsActive"):
            index = text_id(native)
            published.append(index)
            if index in (0x0057, 0x0054) and collect_art:
                collect_art(native, index)
            native.write("wSelectedTextOption", 0)
            native.write("wTextIsActive", 0)
        if published and published[-1] in (0x0057, 0x303f):
            # The isolated room-script harness does not run Link's input controller
            # after dismissing held-treasure text. Finish that normal animation
            # release before the next gift checks whether Link can accept it.
            native.write("wLinkForceState", 0)
        native.run("updateInteractions")
    assert published == [0x3000, 0x303b, 0x0057, 0x303f, 0x0054, 0x3033], (game, published)
    assert native.read("wRingBoxLevel") == 1 and native.read("wRingMenu_mode") == 0
    assert native.read("wOpenedMenuType") == 4 and native.memory[pouch] == 0x40
    print(f"{game}: original first conversation awards level-one box and unappraised Friendship Ring")


def verify_tutorial_menu(game, rom):
    """Run the introductory menu and return to the calling script in both ROMs."""
    with NativeLookup(game, rom, PINS[game]) as native:
        first_visit(native, game)
        pouch = native.labels["wUnappraisedRings"][1]
        wallet = native.labels["wNumRupees"][1]
        owned = native.labels["wRingsObtained"][1]
        native.memory[wallet:wallet + 2] = [0, 0]
        native.memory[owned:owned + 8] = [0] * 8
        native.write("wNumRingsAppraised", 0)
        native.run("runRingMenu")
        native.write("wMenuLoadState", 1)  # Fade-in and menu admission are outside this phase probe.

        def step(button=0, option=0):
            native.write("wTextIsActive", 0)
            native.write("wKeysJustPressed", button)
            native.write("wSelectedTextOption", option)
            native.run(f"ringMenu_unappraisedRings_state{native.read('wSubmenuState')}")
            return text_id(native)

        assert step(2) == 0x3012 and native.read("wSubmenuState") == 0
        assert step(1) == 0x3011
        assert step(option=1) == 0x3011 and native.read("wSubmenuState") == 0
        assert step(1) == 0x3011
        assert step() == 0x301c and native.memory[pouch] == 0
        assert step() == 0x3080
        assert step() == 0x3080 and native.memory[pouch] == 0xff and native.memory[owned] == 1
        assert native.read("wMenuLoadState") == 2 and native.read("wNumRingsAppraised") == 1
        assert native.memory[wallet:wallet + 2] == [0, 0]
        # Complete the native menu fade, leaving the interaction script untouched.
        native.write("wOpenedMenuType", 0)
        native.write("wTextIsActive", 0)
        for _ in range(20):
            native.run("updateInteractions")
            if native.read("wTextIsActive"):
                break
        assert text_id(native) == 0x3013 and native.read("wTextIsActive")
        native.write("wTextIsActive", 0)
        native.run("updateInteractions")
        assert native.read("wOpenedMenuType") == 4 and native.read("wRingMenu_mode") == 1
        native.write("wOpenedMenuType", 0)
        for _ in range(20):
            native.run("updateInteractions")
            if native.read("wTextIsActive"):
                break
        assert text_id(native) == 0x3008 and native.read("wTextIsActive")
        native.write("wTextIsActive", 0)
        native.run("updateInteractions")
        assert native.read("wObtainedRingBox") & 1
        print(f"{game}: free appraisal registers Friendship Ring, then opens the list and completes the first visit")


def verify_ring_list(game, rom):
    """The original Ring List assigns and removes appraised rings in box slots."""
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, ROOMS[game])
        native.write("wRingBoxLevel", 2)
        native.write("wRingMenu_mode", 1)
        native.run("openMenu", argument=4)
        pouch = native.labels["wUnappraisedRings"][1]
        box = native.labels["wRingBoxContents"][1]
        owned = native.labels["wRingsObtained"][1]
        native.memory[pouch:pouch + 64] = [0xff] * 64
        native.memory[box:box + 5] = [0xff] * 5
        native.memory[owned:owned + 8] = [0b00000101] + [0] * 7
        native.run("runRingMenu")
        native.write("wMenuLoadState", 1)

        def step(key, stage, slot, contents):
            native.write("wKeysJustPressed", key)
            native.run(f"ringMenu_ringList_substate{native.read('wSubmenuState')}")
            actual = (native.read("wSubmenuState"), native.read("wRingMenu.ringBoxCursorIndex"),
                      bytes(native.memory[box:box + 3]))
            expected = (stage, slot, bytes(contents))
            assert actual == expected, (game, key, actual, expected)
            return bytes((key, stage, slot)) + actual[2]

        commands = (
            (1, 1, 0, (255, 255, 255)),                  # choose box slot 0
            (1, 0, 0, (0, 255, 255)),                    # store Friendship Ring
            (0x10, 0, 1, (0, 255, 255)),                # right to slot 1
            (1, 1, 1, (0, 255, 255)),
            (1, 0, 1, (255, 0, 255)),                    # move unique ring to slot 1
            (1, 1, 1, (255, 0, 255)),
            (0x10, 1, 1, (255, 0, 255)),
            (1, 0, 1, (255, 255, 255)),                  # empty catalog cell clears slot 1
            (1, 1, 1, (255, 255, 255)),
            (0x10, 1, 1, (255, 255, 255)),
            (2, 0, 1, (255, 255, 255)),                  # cancel doesn't assign Ring $02
            (2, 0, 1, (255, 255, 255)),
        )
        records = b"".join(step(*command) for command in commands)
        assert native.read("wMenuLoadState") == 2
        print(f"{game}: Ring List stores, moves, and removes entries; B returns then closes")
        return bytes((len(commands),)) + records


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--trace", type=Path)
    args = parser.parse_args()
    cases = ((19, 0), (20, 1), (20, 0), (20, 0, True), (999, 0, True, 255), (40, 0, False, 99))
    rows = [run_case(args.game, args.rom, *case) for case in cases]
    verify_tutorial_menu(args.game, args.rom)
    ring_list = verify_ring_list(args.game, args.rom)
    if args.trace:
        target = args.trace.with_suffix(".tmp")
        target.write_bytes(b"ORVA\x02" + bytes((len(rows),)) + b"".join(rows) + ring_list)
        target.replace(args.trace)
