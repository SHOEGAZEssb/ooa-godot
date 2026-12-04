"""Measure the original Flippers acquisition events, and capture their art."""

import argparse
from io import BytesIO
from pathlib import Path

from capture_treasure_presentation import capture_textbox
from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprite
from verify_dungeon_treasure import load_room
from verify_ring_appraisal import text_id

FLIPPERS = 0x2e
ESSENCE = 0x40
PLAQUE = 0x54
ACQUISITION_TEXT = 0x31
ROOMS = {"ages": 0x05bf, "seasons": 0x05bd}


def held(native, item, grant=False):
    at = native.labels["wObtainedTreasureFlags"][1] + item // 8
    mask = 1 << (item & 7)
    if grant:
        native.memory[at] |= mask
    return bool(native.memory[at] & mask)


def actor_slots(native, kind, subtype):
    return [at for at in range(0xd040, 0xe000, 0x100) if native.memory[1, at]
            and native.memory[1, at + 1:at + 3] == [kind, subtype]]


def place_link(native, x, y, **overrides):
    fields = dict(enabled=1, state=1, collisionType=0x80, collisionRadiusY=6, collisionRadiusX=6,
                  health=12, direction=0, visible=0xc1, yh=y, xh=x)
    fields.update(overrides)
    for field, value in fields.items():
        native.memory[1, native.labels["w1Link." + field][1]] = value
    native.run("animateLinkStanding")


def save(directory, game, name, data):
    if directory is not None:
        target = directory / f"{game}-{name}"
        temporary = target.with_suffix(".tmp")
        temporary.write_bytes(data)
        temporary.replace(target)


def capture_text(native, index):
    snapshot = BytesIO()
    native.emulator.save_state(snapshot)
    # This capture API takes the active native text index, including its high-bank offset.
    data = capture_textbox(native, index + 0x0400, field_height=144)
    snapshot.seek(0)
    native.emulator.load_state(snapshot)
    return data


def verify(game, rom, directory, scenario):
    ages = game == "ages"
    expected_events = {
        "pickup": [(4, ACQUISITION_TEXT)],
        "no-plaque": [(2, 0x3400)],
        "first-gift": [(2, 0x3400), (34, 0x3401), (56, ACQUISITION_TEXT), (78, 0x3404)],
        "seen-intro": [(2, 0x3401), (24, ACQUISITION_TEXT), (46, 0x3404)],
        "already-owned": [(1, 0x3404)],
        "no-essence": [],
    }[scenario]
    expected_release = {"pickup": 36, "no-plaque": 4, "first-gift": 79,
                        "seen-intro": 47, "already-owned": 2, "no-essence": None}[scenario]
    initial_owned = scenario == "already-owned"
    expected_grant = next((frame for frame, index in expected_events if index == ACQUISITION_TEXT), None)
    with NativeLookup(game, rom, PINS[game]) as native:
        if not ages:
            if scenario != "no-essence":
                held(native, ESSENCE, True)
                native.write("wEssencesObtained", 4)
            if scenario in ("first-gift", "seen-intro", "no-essence"):
                held(native, PLAQUE, True)
            if initial_owned:
                held(native, FLIPPERS, True)

        room = ROOMS[game]
        load_room(native, game, room)
        flags = native.labels["wGroup5RoomFlags"][1] + (room & 0xff)
        if scenario == "seen-intro":
            native.memory[flags] |= 0x40
        place_link(native, 0xb8 if ages else 0xc8, 0x4c if ages else 0x37)
        for _ in range(3):
            native.run("updateInteractions")
        slots = actor_slots(native, 0x6b if ages else 0x8d, 0x0c if ages else 0)
        assert len(slots) == (scenario != "no-essence"), (game, scenario, slots)
        if directory is not None and (ages or scenario == "first-gift"):
            save(directory, game, "flippers-source.rgba", capture_sprite(native, slots[0]))

        if ages:
            # One pixel outside the native Manhattan bound, then jumping and grabbing inside it.
            for x, y, z, grab in ((0xb9, 0x29, 0, 0), (0xb8, 0x28, 0xff, 0), (0xb8, 0x28, 0, 1)):
                place_link(native, x, y, zh=z)
                native.write("wLinkGrabState", grab)
                for _ in range(3):
                    native.run("updateInteractions")
                    assert not held(native, FLIPPERS) and not native.read("wDisabledObjects"), (x, y, z, grab)
            native.write("wLinkGrabState", 0)
            place_link(native, 0xb8, 0x28, zh=0)
        else:
            native.write("wGameKeysJustPressed", 1)
            native.run("linkInteractWithAButtonSensitiveObjects")
            native.write("wGameKeysJustPressed", 0)

        events, locked = [], False
        releases = []
        for tick in range(100):
            native.write("wFrameCounter", tick)
            native.run("updateInteractions")
            disabled = bool(native.read("wDisabledObjects"))
            if locked and not disabled:
                releases.append(tick)
            locked = disabled
            assert held(native, FLIPPERS) == (initial_owned or expected_grant is not None and tick >= expected_grant)
            if native.read("wTextIsActive"):
                index = text_id(native)
                events.append((tick, index))
                if directory is not None and (ages or scenario == "first-gift"):
                    if index == ACQUISITION_TEXT:
                        snapshot = BytesIO()
                        native.emulator.save_state(snapshot)
                        native.run("updateInteractions")
                        drop, = actor_slots(native, 0x60, 0x31)
                        offset = [native.memory[1, drop + i] - native.memory[1, 0xd000 + i] for i in (0x0d, 0x0b)]
                        assert offset == [0, -14] and native.read("wcc50") == 0x81
                        save(directory, game, "treasure-31.orti", b"ORTI\x01\x31" + capture_sprite(native, drop))
                        native.run("linkState04")
                        native.run("loadLinkAndCompanionAnimationFrame")
                        save(directory, game, "flippers-hold.orlp", b"ORLP\x01" + capture_sprite(native, 0xd000))
                        snapshot.seek(0)
                        native.emulator.load_state(snapshot)
                    save(directory, game, f"flippers-text-{index:04x}.ordg", capture_text(native, index))
                native.write("wTextIsActive", 0)
            if held(native, FLIPPERS) and native.read("wLinkForceState"):
                # The isolated interaction updates don't run Link's release from the hold pose.
                native.write("wLinkForceState", 0)
        assert events == expected_events, (game, scenario, events)
        assert releases == ([expected_release] if expected_release is not None else []), (game, scenario, releases)
        expected_flags = 0x20 if ages else (0x40 if scenario in ("no-plaque", "first-gift", "seen-intro") else 0)
        assert native.memory[flags] & 0x60 == expected_flags
        if scenario in ("first-gift", "seen-intro"):
            assert held(native, PLAQUE), "the Diver does not consume the plaque"
        if ages:
            native.run("parseObjectData")
            for _ in range(3):
                native.run("updateInteractions")
            assert not actor_slots(native, 0x6b, 0x0c), "collected Flippers did not stay gone"
        print(f"{game} ${room:04x} {scenario}: {events}, unlocks {releases}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    opts = parser.parse_args()
    if opts.art_directory is not None:
        opts.art_directory.mkdir(parents=True, exist_ok=True)
    for case in (("pickup",) if opts.game == "ages" else
                 ("no-essence", "no-plaque", "first-gift", "seen-intro", "already-owned")):
        verify(opts.game, opts.rom, opts.art_directory, case)
