"""Verify original input-only Grotto and Dancing Dragon torch puzzle routes."""

import argparse
from hashlib import sha256
from pathlib import Path

from native_lookup import NativeLookup, PINS
from verify_dungeon_treasure import load_room


def initialize_link(native, start, facing, equipment, riding=False):
    x, y = start
    for offset, value in ((0, 3 if riding else 1), (4, 1), (8, facing), (11, y), (13, x),
                          (0x1a, 0xc1), (0x24, 0xc0 if riding else 0x80), (0x26, 6), (0x27, 6), (0x29, 1)):
        native.memory[1, 0xd000 + offset] = value
    for label, value in (("wInventoryA", equipment), ("wNumEmberSeeds", 5),
                         ("wShooterSelectedSeeds", 0), ("wDisabledObjects", 0), ("wLinkHealth", 12)):
        native.write(label, value)
    native.run("animateLinkStanding")


def replay(native):
    previous = 0

    def inputs(tick, keys):
        nonlocal previous
        pressed = keys & ~previous
        previous = keys
        for label, value in (("wFrameCounter", tick & 255), ("wKeysPressed", keys),
                             ("wKeysJustPressed", pressed), ("wGameKeysJustPressed", pressed)):
            native.write(label, value)

    return inputs


def ages_route(native):
    load_room(native, "ages", 0x0455)
    initialize_link(native, (200, 120), 3, 0x0f)
    memory = native.memory
    layout = native.labels["wRoomLayout"][1]
    inputs = replay(native)
    steps = ((0x20, 28), (0, 45), (0x10, 6), (0x80, 16)) * 2 + (
        (0x20, 28), (0, 45), (0x10, 6), (0x61, 3), (0, 80), (0x40, 32),
        (0x20, 16), (0x40, 4), (0xa1, 3), (0, 99))
    route = bytes(key for key, frames in steps for _ in range(frames))
    for tick, key in enumerate(route):
        inputs(tick, key)
        # Isolate the puzzle from the room enemy roster, leaving blocks, hazards,
        # projectiles, parts and scripts to the native routines in engine order.
        for routine in ("updateSpecialObjects", "updateItems", "updateParts", "updateInteractions",
                        "loadLinkAndCompanionAnimationFrame", "updateItemsPost",
                        "checkEnemyAndPartCollisionsIfTextInactive", "updateChangedTileQueue", "updateCamera"):
            native.run(routine)
        for block, pushed in ((0x7b, 24), (0x8b, 119), (0x9b, 214)):
            assert memory[layout + block] == (0x1b if tick < pushed else 0xa0), (tick, block)
        for torch, lit in ((0x98, 301), (0x96, 443)):
            assert memory[layout + torch] == (8 if tick < lit else 9), (tick, torch)
        assert memory[layout + 0x4c] == (0xa3 if tick < 461 else 0xf1), tick
        assert native.read("wNumEmberSeeds") == (5 if tick < 272 else 4 if tick < 407 else 3), tick
        assert native.read("wLinkHealth") == 12, tick
    return route


def seasons_route(native):
    def run(*labels):
        for label in labels:
            native.run(label, argument=0)

    read, write, memory = native.read, native.write, native.memory
    load_room(native, "seasons", 0x0465)
    run("initializeDungeonStuff", "parseStaticObjects")
    initialize_link(native, (72, 152), 3, 0x13, riding=True)
    write("wSlingshotLevel", 1)
    run("resetCamera")
    write("wScreenTransitionState", 2)
    write("wEnteredWarpPosition", 0xff)
    inputs = replay(native)
    approach = bytes([0x40] * 16 + [0x20] * 34 + [0] * 52)
    for tick, key in enumerate(approach):
        inputs(tick, key)
        run("updateAllObjects", "checkEnemyAndPartCollisionsIfTextInactive", "screenTransitionState2", "func_60e9")
        assert bool(read("wScrollMode") & 4) == (tick == 101), tick
    assert read("wScreenTransitionDirection") == 3

    run("getNextActiveRoom", "func_49c9", "setObjectsEnabledTo2", "loadScreenMusic", "loadTilesetData")
    assert read("wActiveRoom") == 0x64
    write("wLoadingRoom", 0x64)
    write("wScrollMode", 8)
    run("loadTilesetAndRoomLayout", "loadRoomCollisions", "generateVramTilesWithRoomChanges", "initializeRoom")
    for tick in range(56):
        memory[0xffa3] = 0
        if read("wPaletteThread_mode") > 0x0e:
            write("wPaletteThread_mode", 0)
        run(f"screenTransitionState{read('wScreenTransitionState')}")
        assert read("wScreenTransitionState") == (2 if tick == 55 else 5), tick
    assert (memory[1, 0xd10d], memory[1, 0xd10b]) == (231, 136)

    inputs = replay(native)
    layout = native.labels["wRoomLayout"][1]
    flags = native.labels["wGroup4RoomFlags"][1] + 0x64
    launch = {125: (0x81, 138, 101, 16), 143: (0x41, 120, 91, 0), 189: (0x41, 74, 92, 0)}
    arrival = bytearray()
    for tick in range(232):
        shot = launch.get(tick)
        key = shot[0] if shot else 0
        arrival.append(key)
        inputs(tick, key)
        run("updateAllObjects", "checkEnemyAndPartCollisionsIfTextInactive", "screenTransitionState2", "func_60e9")
        assert read("wLinkObjectIndex") == 0xd1, tick
        for torch, lit in ((0x88, 135), (0x37, 154), (0x34, 200)):
            assert memory[layout + torch] == (8 if tick < lit else 9), (tick, torch)
        assert memory[layout + 0x95] == (0xa3 if tick < 227 else 0xf1), tick
        assert memory[flags] & 0x80 == (0 if tick < 201 else 0x80), tick
        assert read("wNumEmberSeeds") == (5 if tick < 125 else 4 if tick < 143 else 3 if tick < 189 else 2), tick
        if shot:
            seed, = [slot for slot in range(0xd700, 0xdc00, 0x100)
                     if memory[1, slot] and memory[1, slot + 1] == 0x20]
            assert tuple(memory[1, seed + offset] for offset in (13, 11, 9)) == shot[1:], tick
    return approach + bytes(56) + arrival


def ages_mounted_shot(native):
    load_room(native, "ages", 0x0478)
    native.run("initializeDungeonStuff")
    native.run("parseStaticObjects")
    initialize_link(native, (120, 152), 0, 0x0f, riding=True)
    inputs = replay(native)
    memory = native.memory
    for tick in range(1, 58):
        inputs(tick - 1, 0x40 if tick <= 34 else 0x11 if 40 <= tick <= 42 else 0)
        for routine in ("updateSpecialObjects", "updateInteractions", "updateItems",
                        "loadLinkAndCompanionAnimationFrame"):
            native.run(routine)
        if tick >= 35:
            assert native.read("wLinkObjectIndex") == 0xd1, tick
            native.run("func_410d")
            assert (memory[1, 0xd10d], memory[1, 0xd10b], memory[1, 0xd108]) == (155 - tick, 136, 3), tick
        assert native.read("wNumEmberSeeds") == (5 if tick < 43 else 4), tick
        if tick >= 43:
            seed, = [slot for slot in range(0xd700, 0xdc00, 0x100)
                     if memory[1, slot] and memory[1, slot + 1] == 0x20]
            assert tuple(memory[1, seed + offset] for offset in (4, 13, 11, 9)) == (
                1, 125 + 3 * (tick - 43), 133, 8), tick


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--replay-input", type=Path)
    args = parser.parse_args()
    with NativeLookup(args.game, args.rom, PINS[args.game]) as original:
        route = ages_route(original) if args.game == "ages" else seasons_route(original)
    if args.game == "ages":
        with NativeLookup(args.game, args.rom, PINS[args.game]) as original:
            ages_mounted_shot(original)
        print("Ages mounted Seed Shooter launch and independent cart direction match.")
    # Native A is mapped to B in the preview fixture. The D-pad bits are identical.
    encoded = bytes((keys & 0xf0) | (2 if keys & 1 else 0) for keys in route)
    if args.replay_input:
        args.replay_input.write_bytes(encoded)
    print(f"{args.game}: verified {len(route)} input updates, SHA256={sha256(encoded).hexdigest()}")
