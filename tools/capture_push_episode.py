"""Compile the native story stone and its actor cues for the shared scene runner."""
import argparse
from pathlib import Path
import struct

from capture_opening_story import store_dialogue, store
from capture_room_load_patch import isolated_actor_sprite, overworld_load
from native_lookup import NativeLookup, PINS

YIELD = 11
ANIMATE_ACTOR, HOP_HOLDING_POSE = 7, 8
REQUIRE_SIGNAL, WAIT, TEXT, END, MOTION, EFFECT = 12, 2, 3, 4, 10, 15
PLAY_SOUND, CONTROL_LOCK, FACE_PLAYER, PUSH_STARTED, PUSH_LEFT, BRANCH_SIGNAL = 2, 9, 14, 64, 128, 20


def capture(native, rom, assets):
    def original(bank, first, last):
        base = (bank - 1) * 0x4000
        return native.rom[base + first:base + last]

    trigger = original(8, 0x5fac, 0x5fc8)
    bank, address = native.labels["impaPreventLinkFromLeavingStoneScreen"]
    leave = original(bank, address, address + 0x24)
    assert leave.hex() == "210bd07e0676b83807fa81c4e680200d2e0d7e0696b8d8fa81c4e610c870010a01c37218"
    south, east = leave[5], leave[20]
    leave_text = int.from_bytes(leave[31:33], "little")
    bank, address = native.labels["impaScript_waitForRockToBeMoved"]
    idle = original(bank, address, address + 3)
    assert idle[0] == 0x97  # rungenericnpc
    idle_text = int.from_bytes(idle[1:], "big")
    bank, address = native.labels["genericNpcScript"]
    assert original(bank, address, address + 3) == bytes.fromhex("eb9e9d")  # initcollisions (6/6), checkabutton, showloadedtext
    room_source = original(0x12, 0x5bc8, 0x5bd2)
    init = original(8, 0x6427, 0x6448)
    press = original(8, 0x6481, 0x64c7)
    slide = original(8, 0x6452, 0x6481)
    settle = original(8, 0x64c7, 0x64fc)
    actor_push = original(6, 0x74d6, 0x74ec)
    startled = original(8, 0x5bdf, 0x5c4e)
    first = original(8, 0x5c4e, 0x5c68)
    approach = original(8, 0x5c68, 0x5c92)
    second = original(8, 0x5c92, 0x5cd1)
    move = original(0x0c, 0x51cd, 0x51f1)
    player = original(6, 0x7281, 0x72b5)
    assert room_source[:3] == b"\xf2\x34\x00"
    assert trigger[:4].hex() == "fa30ccfe" and trigger[17] == trigger[23] == 0xfe
    assert init[12:15].hex() == "2e6636" and init[16:18].hex() == "2c36"
    assert slide[10:13].hex() == "2e5036" and slide[13] == 0x0a and slide[14:17].hex() == "2e4636"
    assert press[-8:-5].hex() == "cc3e14" and press[11] == press[18] == 0xfe
    assert startled[22] == 0x36 and startled[33] == 1 and startled[98] == 0x20
    # Standing states call animate-and-decrement; airborne states skip animation.
    assert startled[93:97] == first[:4] == second[:4] == second[15:19] == bytes.fromhex("cdc85fc0")
    assert second[33:37] == bytes.fromhex("cdcc23c0")
    assert first[6] == 1 and second[6] == second[42] == 1
    assert first[19:22] == b"\x2e\x50\x36" and approach[9:16] == bytes.fromhex("3e02e08b013838")
    assert player[13] == 0x48 and player[29] == 0x38
    assert move == bytes.fromhex("d5d0cf038f02f3980106f68f0189188b148c21f6980107f68c21f6980108f691d0cf0400")
    room, x, y = trigger[4], room_source[4], room_source[3]
    left, right = settle[32], settle[36]
    assert startled[28] == 0x3e and startled[30:33] == bytes.fromhex("cd980c")
    assert slide[-5] == settle[-10] == settle[-5] == 0x3e
    assert slide[-3:] == settle[-3:] == bytes.fromhex("c3980c") and settle[-8:-5] == bytes.fromhex("cd980c")
    displacement_audio = bytes((slide[-4], settle[-9], settle[-4]))
    # The cutscene uses the same horizontal push sprites with its own clock.
    assert actor_push[7:17] == bytes.fromhex("06162e097efe08280206")
    bank, address = native.labels["specialObject08AnimationDataPointers"]
    modes = original(bank, address + 2 * 0x15, address + 2 * 0x17)
    animations = [original(bank, start, start + 11) for start in struct.unpack("<HH", modes)]
    assert animations[0] == bytes.fromhex("026700069300066700fff9")
    assert animations[1] == bytes.fromhex("026500069100066500fff9")
    bank, address = native.labels["linkCutscene6@substate1"]
    rest = original(bank, address, address + 14)
    assert rest.hex() == "fad0cffe07c0cdef233e02c30a2b"
    # Both original on-foot routes measure release from the start of pressure handoff.
    player_animation = struct.pack("<BBBHH", animations[0][0] - 1, animations[0][3], rest[10], 236, 266)

    # The pusher advances by SPEED_80 before contact with the SPEED_40 body.
    assert actor_push[3:7] == bytes.fromhex("2e103614") and settle[19:22] == bytes.fromhex("2e4d70")
    body = struct.pack("<BBBBBBBHBBBH", x, y, init[18], init[15], 0x30, press[-6],
                       slide[17], 0x40, press[12] - 1, 4, press[19], 0x80)

    word = lambda op, operand: struct.pack("<BH", op, operand)
    effect = lambda value: struct.pack("<BBH", EFFECT, CONTROL_LOCK, value)
    lines = (int.from_bytes(first[7:9], "little"), int.from_bytes(second[43:45], "little"),
             0x0106, 0x0107, 0x0108, 0x0109)
    # Records bind generic room motions to the original script's waits/locations.
    motions = (
        (HOP_HOLDING_POSE, 0, startled[98], int.from_bytes(startled[34:36], "little", signed=True)),
        (6, approach[14], approach[15], first[22]),
        (HOP_HOLDING_POSE, 0, second[20], int.from_bytes(second[7:9], "little", signed=True)),
        (2, player[29], player[13], 0x100),
        (3, 0x21, 0, -0x80),  # twice, at the exact source controls and speed
        (3, 0x21, 0, -0x80),
        (4, 4, 0, 0x40),  # slide; the left variant starts moving the observer south after four updates
        (5, 5, 0, 0x40),  # finish the concurrent 65-update move
        (3, 0x21, 0, 0x100),
        (5, 0x11, 0, -0x100),
        (5, 0x20, 0, -0x80),
        (ANIMATE_ACTOR, startled[23], 0, 0),
        (ANIMATE_ACTOR, startled[109], 0, 0),
        (ANIMATE_ACTOR, second[5], 0, 0),
        (ANIMATE_ACTOR, second[5], 0, 0),
    )
    # Both original hop states spend a setup update before their first vertical step.
    commands = [
        struct.pack("<BBH", EFFECT, PLAY_SOUND, startled[29]), bytes((YIELD,)), word(MOTION, 11),
        word(MOTION, 0), word(MOTION, 12), word(TEXT, lines[0]),
        word(WAIT, first[5]), word(MOTION, 1), word(MOTION, 13), bytes((YIELD,)), word(MOTION, 14), word(MOTION, 2),
        word(WAIT, second[31]), word(TEXT, lines[1]), word(WAIT, second[38]), word(MOTION, 3),
        word(WAIT, 78), word(TEXT, lines[2]), word(WAIT, 30), word(MOTION, 4),
        word(WAIT, 30), word(TEXT, lines[3]), word(WAIT, 30), word(MOTION, 5),
        word(WAIT, 30), word(TEXT, lines[4]), word(WAIT, 30), effect(0),
        bytes((REQUIRE_SIGNAL, PUSH_STARTED)), effect(1), word(MOTION, 6),
    ]
    # The left-facing push gives the observer the alternate route around
    # the stone; both branches rejoin the ordinary follower system.
    jump = lambda target: bytes((7, target))
    branch_left = lambda target: bytes((BRANCH_SIGNAL, PUSH_LEFT, target))
    start = len(commands)
    commands += [branch_left(start + 3), word(WAIT, 5), jump(start + 4), word(MOTION, 7),
                 word(WAIT, 120), word(MOTION, 8), word(WAIT, 8)]
    start = len(commands)
    commands += [branch_left(start + 2), jump(start + 4), word(MOTION, 9), word(WAIT, 8),
                 word(WAIT, 30), word(TEXT, lines[-1]), word(WAIT, 30), word(MOTION, 10),
                 struct.pack("<BBH", EFFECT, FACE_PLAYER, 2),
                 bytes((5, 13, 0)), effect(0), bytes((END,))]

    overworld_load(native, 0, room, 0, 0)
    native.write("wcc05", 1)
    for routine in ("loadCommonGraphics", "initializeRoomBoundaryAndLoadAnimations", "initializeRoom"):
        native.run(routine)
    native.write("wDisabledObjects", 0)
    native.run("updateInteractions")
    memory = native.memory
    slot, = (p for p in range(0xd240, 0xdf41, 0x100) if memory[1, p] and memory[1, p + 1] == 0x34)
    assert (memory[1, slot + 0x0d], memory[1, slot + 0x0b]) == (x, y)
    art = isolated_actor_sprite(native, slot, x, y)
    data = (bytes((0, room, trigger[24], trigger[18])) + body + bytes((left, right)) + displacement_audio
            + struct.pack("<BBH", east, south, leave_text) + struct.pack("<BBH", 6, 6, idle_text)
            + player_animation + bytes((len(commands),)) + b"".join(commands))
    data += bytes((len(motions),)) + b"".join(struct.pack("<BBBhB", *motion, approach[10] if motion[0] == 6 else 0) for motion in motions)
    store(assets, "ages.orpo", b"ORPO\x09\x01" + data + art)
    for index, text in enumerate(lines):
        store_dialogue("ages", rom, assets, f"ages-text-{text:04x}", text, 79 if index < 2 else 72)
    store_dialogue("ages", rom, assets, f"ages-text-{leave_text:04x}", leave_text, south, follows_player=True, timed_input=True)
    store_dialogue("ages", rom, assets, f"ages-text-{idle_text:04x}", idle_text, 68, follows_player=True, timed_input=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("rom", type=Path)
    parser.add_argument("assets", type=Path)
    args = parser.parse_args()
    args.assets.mkdir(parents=True, exist_ok=True)
    with NativeLookup("ages", args.rom, PINS["ages"]) as original:
        capture(original, args.rom, args.assets)
