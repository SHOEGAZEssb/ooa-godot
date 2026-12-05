"""Measure the shared Impa/Rosa path queue in both pinned original ROMs."""
import argparse
from pathlib import Path
import struct

from capture_opening_story import capture_follower_walk, store
from capture_room_load_patch import overworld_load
from native_lookup import NativeLookup, PINS


def capture(native):
    memory = native.memory
    leader, follower = 0xd000, 0xd240
    rows = bytearray()

    def place(x, y, facing):
        memory[1, leader + 0x0d] = x
        memory[1, leader + 0x0b] = y
        memory[1, leader + 0x08] = facing

    def append(op, x, y, facing):
        rows.extend((op, x, y, facing, memory[1, follower + 0x0d],
                     memory[1, follower + 0x0b], memory[1, follower + 0x08]))

    place(72, 72, 0)
    memory[1, follower + 0x08] = 0
    native.write("hActiveObjectType", 0x40)
    native.write("hActiveObject", 0xd2)
    native.run("makeActiveObjectFollowLink")
    append(0, 72, 72, 0)
    assert rows[-3:] == bytes((72, 72, 0))

    def observe(x, y, facing):
        place(x, y, facing)
        native.run("checkUpdateFollowingLinkObject")
        append(1, x, y, facing)

    for x in range(71, 46, -1):
        observe(x, 72, 3)
    for _ in range(20):
        observe(47, 72, 3)
    observe(47, 72, 0)
    for y in range(71, 55, -1):
        observe(47, y, 0)

    landings = ((20, 118), (9, 64), (72, 6), (150, 88))
    steps = ((0, -1), (1, 0), (0, 1), (-1, 0))
    for direction, ((x, y), (dx, dy)) in enumerate(zip(landings, steps)):
        place(x, y, direction)
        native.write("wScreenTransitionDirection", direction)
        native.run("resetFollowingLinkObjectPosition")
        append(2 + direction, x, y, direction)
        for i in range(21):
            observe(x + dx * i, y + dy * i, direction)
    # Feed the path consumer the original fixed-point scroll steps.  The shared
    # ring emits an older integer coordinate, including direction changes, not
    # the current leader displacement.  The handoff itself remains a reset.
    bank, address = native.labels["transitionUpdateScrollAndLinkPosition@linkSpeeds"]
    offset = address + (bank - 1) * 0x4000
    speeds = list(struct.iter_unpack("<hh", native.rom[offset:offset+16]))
    for direction, ((x, y), (dx, dy)) in enumerate(zip(
            ((20, 6), (154, 72), (72, 122), (6, 88)), steps)):
        step_y, step_x = speeds[direction]
        updates = 40 if dx else 32
        # Keep a whole queue of ordinary walking before entering the scroll.
        place(x - 24 * dx, y - 24 * dy, direction)
        memory[1, follower + 0x08] = direction
        native.run("makeActiveObjectFollowLink")
        append(6, x - 24 * dx, y - 24 * dy, direction)
        for offset in range(23, -1, -1):
            observe(x - offset * dx, y - offset * dy, direction)
        for tick in range(1, updates + 1):
            xx = (((x << 8) + tick * step_x) >> 8) & 255
            yy = (((y << 8) + tick * step_y) >> 8) & 255
            observe(xx, yy, direction)
    print(f"{native.name}: {len(rows) // 7} original shared follower updates.")
    return b"ORFT\x02" + struct.pack("<BH", 1 if native.name == "ages" else 2, len(rows) // 7) + rows


def verify_follower_priority(native):
    # Both ordinary follower scripts use this native priority routine.
    # Check its inclusive threshold, unsigned wrapping, and height guard.
    native.write("wLinkObjectIndex", 0xd0)
    native.write("hActiveObjectType", 0x40)
    memory = native.memory
    cases = (
        (64, 64, 0, 2), (64, 75, 0, 2), (64, 76, 0, 1),
        (253, 5, 0, 2), (253, 8, 0, 2), (253, 9, 0, 1),
        (64, 90, 1, 3), (64, 90, 16, 3), (64, 90, 17, 1), (64, 90, 0xff, 1),
    )
    for link_y, follower_y, height, expected in cases:
        memory[1, 0xd00b] = link_y
        memory[1, 0xd24b] = follower_y
        memory[1, 0xd24f] = height
        native.run("objectSetPriorityRelativeToLink_withTerrainEffects", object_page=0xd2)
        assert memory[1, 0xd25a] == 0xc0 | expected, (native.name, link_y, follower_y, height)
    print(f"{native.name}: {len(cases)} native follower priority cases.")


def capture_animation(native):
    ages = native.name == "ages"
    group, room = (0, 0x6a) if ages else (1, 0x77)
    overworld_load(native, group, room, 0, 0)
    if ages:
        native.write("wcc05", 1)
    for routine in ("loadCommonGraphics", "initializeRoomBoundaryAndLoadAnimations", "initializeRoom"):
        native.run(routine)
    native.write("wDisabledObjects", 0)
    native.run("updateInteractions")
    memory = native.memory
    slot, = (p for p in range(0xd240, 0xdf41, 0x100) if memory[1, p] and memory[1, p + 1] == 0x31)
    page = slot >> 8
    tracker = 0x37 if ages else 0x30

    def animation_state():
        return bytes(memory[1, slot + 0x1d:slot + 0x24])

    timelines = []
    for facing in range(4):
        native.run("interactionSetAnimation", object_page=page, argument=facing)
        frames = []
        while animation_state() not in frames:
            if len(frames) == 255:
                raise ValueError("The original follower animation did not loop.")
            frames.append(animation_state())
            native.run("interactionAnimate", object_page=page)
        timelines.append((frames, frames.index(animation_state())))

    def set_leader(x, y, facing):
        memory[1, 0xd00d], memory[1, 0xd00b], memory[1, 0xd008] = x, y, facing

    set_leader(72, 72, 0)
    native.write("hActiveObjectType", 0x40)
    native.write("hActiveObject", page)
    start = "impaSubid0@beginFollowingLink" if ages else "interactionCode31@subid1@state0"
    tick = "impaSubid0@substate1" if ages else "interactionCode31@subid1@state1"
    native.run(start, object_page=page)
    assert native.read("wFollowingLinkObject") == page
    assert (memory[1, slot + 0x0d], memory[1, slot + 0x0b], memory[1, slot + 8]) == (72, 72, 0)
    route = ([(72, y, 0) for y in range(71, 43, -1)] + [(72, 44, 0)] * 12
             + [(x, 44, 1) for x in range(73, 98)] + [(97, 44, 2)] * 5
             + [(97, y, 2) for y in range(45, 76)] + [(97, 75, 2)] * 12)
    loops = b"".join(bytes((len(frames), again)) for frames, again in timelines)
    trace = bytearray()
    for x, y, facing in route:
        set_leader(x, y, facing)
        # Native room updates run the interaction before the Link path consumer.
        native.run(tick, object_page=page)
        drawn_facing = memory[1, slot + tracker + 2]
        phase = timelines[drawn_facing][0].index(animation_state())
        native.run("checkUpdateFollowingLinkObject")
        trace.extend((x, y, facing, memory[1, slot + 0x0d], memory[1, slot + 0x0b],
                      memory[1, slot + 8], drawn_facing, phase))
    print(f"{native.name}: {len(route)} original follower appearance updates.")
    return b"ORFM\x01" + struct.pack("<BH", 1 if ages else 2, len(route)) + loops + trace


def capture_rosa(native, assets):
    # The Subrosian room spawns the ordinary date interaction. Run its
    # actual subid-1 initialization to verify the native follower admission.
    group, room = 1, 0x77
    overworld_load(native, group, room, 0, 0)
    for routine in ("loadCommonGraphics", "initializeRoomBoundaryAndLoadAnimations", "initializeRoom"):
        native.run(routine)
    native.write("wDisabledObjects", 0)
    native.run("updateInteractions")
    memory = native.memory
    slot, = (p for p in range(0xd240, 0xdf41, 0x100)
             if memory[1, p] and bytes(memory[1, p + 1:p + 3]) == b"\x31\x00")
    y, x = memory[1, slot + 0x0b], memory[1, slot + 0x0d]
    assert (x, y) == (0x48, 0x48)
    memory[1, 0xd00b], memory[1, 0xd00d], memory[1, 0xd008] = y, x, 0
    memory[1, slot + 0x02] = 1
    memory[1, slot + 0x04] = 0
    native.run("updateInteractions")
    assert native.read("wFollowingLinkObject") == slot >> 8
    capture_follower_walk(native, slot, x, y, assets, group, room)
    print("seasons: the original Rosa date actor uses the captured shared trail.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("assets", type=Path)
    args = parser.parse_args()
    args.assets.mkdir(parents=True, exist_ok=True)
    with NativeLookup(args.game, args.rom, PINS[args.game]) as native:
        store(args.assets, f"{args.game}.orft", capture(native))
    with NativeLookup(args.game, args.rom, PINS[args.game]) as native:
        verify_follower_priority(native)
    with NativeLookup(args.game, args.rom, PINS[args.game]) as native:
        store(args.assets, f"{args.game}.orfm", capture_animation(native))
    if args.game == "seasons":
        with NativeLookup(args.game, args.rom, PINS[args.game]) as rosa:
            capture_rosa(rosa, args.assets)
