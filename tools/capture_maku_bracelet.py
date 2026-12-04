"""Capture the original Ages Maku Road Power Bracelet lift in a pinned ROM fixture."""

import argparse
from io import BytesIO
from hashlib import md5, sha256
from importlib.metadata import version
from pathlib import Path
import re
import tempfile

from pyboy import PyBoy

ROM_MD5 = "c4639cc61c049e5a085526bb6cac03bb"
PROGRAM, LINK, STONE = 0xc2c0, 0xd000, 0x37
HUD, ANCHOR, SIZE = 16, 20, 40
MASK = bytes((248, 0, 248))
LIFT_INPUT = (1,) * 4 + (0x81,) * 24 + (0,) * 4


def capture(rom, symbols):
    labels = {name: (int(bank, 16), int(address, 16)) for bank, address, name in re.findall(
        r"^([0-9a-f]{2}):([0-9a-f]{4}) (\S+)$", symbols, re.M)}
    labels.update({name: (1, int(address, 16))
                   for address, name in re.findall(r"^0000([0-9a-f]{4}) (\S+)$", symbols, re.M)})
    emulator = PyBoy(str(rom), window="null", cgb=True,
                     sound_emulated=False, log_level="ERROR")
    memory = emulator.memory

    def write(name, value):
        memory[labels[name][1]] = value

    def read(name):
        return memory[labels[name][1]]

    def block(name, length):
        bank, start = labels[name]
        return bytes(memory[bank, start:start + length])

    def set_link(field, value):
        memory[1, labels["w1Link." + field][1]] = value

    def run(*routines, boot=False):
        code = [0xf3, 0x31, 0x10, 0xc1, 0xaf, 0xe0, 0x40, 0x3e, 1, 0xe0, 0x70]
        for routine, arg in routines:
            bank, address = labels[routine]
            code.extend((0x3e, bank or 1, 0xe0, 0x97, 0xea, 0, 0x20, 0x3e, arg, 0x16, 0xd0,
                         0xcd, address & 255, address >> 8))
        code.extend((0x18, 0xfe))
        memory[PROGRAM:PROGRAM + len(code)] = code
        if boot:
            def start(_):
                write("wLinkObjectIndex", 0xd0)
                write("wcc05", 1)
                write("wActiveGroup", 4)
                write("wActiveRoom", 3)
                write("wMakuTreeState", 4)
                write("wLoadedTilesetLayout", 0xff)
                memory[labels["wGlobalFlags"][1] + 2] = 4
                memory[labels["wGroup1RoomFlags"][1] + 0x48] = 1
                emulator.register_file.PC = PROGRAM
            emulator.hook_register(0, 0x100, start, None)
        else:
            emulator.register_file.PC = PROGRAM
        for _ in range(120):
            emulator.tick(1, False)
            if emulator.register_file.PC == PROGRAM + len(code) - 2:
                return
        raise RuntimeError(f"Native bracelet call did not return: {routines}")

    def color_palette(index_register, bytes_):
        memory[index_register] = 0x80
        for value in bytes_:
            memory[index_register + 1] = value

    def raster(top, left, height, width, lcdc):
        memory[0xff42] = 0
        memory[0xff43] = 0
        memory[0xff40] = lcdc
        emulator.tick(3, True)
        return emulator.screen.ndarray[top:top + height, left:left + width, :3].tobytes()

    def floor_patch():
        memory[0, 0x9800:0x9ac0] = list(block("w3VramTiles", 704))
        memory[1, 0x9800:0x9ac0] = list(block("w3VramAttributes", 704))
        color_palette(0xff68, block("w2TilesetBgPalettes", 64))
        return raster(48, 112, 16, 16, 0x81)

    def pose(x, y, actor=None):
        # Use the hardware sprite renderer. Isolate the two actors against a
        # transparent color and retain original OBJ priority and flip bits.
        oam = labels["wOam"][1]
        write("hOamTail", 0)
        write("hCameraX", 0)
        write("hCameraY", 0)
        memory[oam:oam + 160] = [0] * 160
        run(("drawAllSpritesUnconditionally", 0))
        sprites = list(memory[oam:oam + 160])
        if actor is not None:
            for i in range(0, read("hOamTail"), 4):
                link = sprites[i + 2] in (0x70, 0x72)
                if link != (actor == "link"):
                    sprites[i:i + 4] = [0] * 4
        memory[0, 0x97f0:0x9800] = [0] * 16
        memory[0, 0x9800:0x9c00] = [0x7f] * 1024
        memory[1, 0x9800:0x9c00] = [0] * 1024
        color_palette(0xff68, (0x1f, 0x7c))
        color_palette(0xff6a, block("w2TilesetSprPalettes", 64))
        memory[0xfe00:0xfea0] = sprites
        rgb = raster(y + HUD - ANCHOR, x - ANCHOR, SIZE, SIZE, 0x87)
        rgba = b"".join(bytes(4) if rgb[i:i + 3] == MASK else rgb[i:i + 3] + b"\xff"
                        for i in range(0, len(rgb), 3))
        if not any(rgba) or rgba[:4] != bytes(4):
            raise RuntimeError("The bracelet pose did not rasterize on the native transparent mask.")
        return rgba

    def step(keys, previous):
        write("wKeysPressed", keys)
        write("wKeysJustPressed", keys & ~previous)
        run(("updateSpecialObjects", 0), ("updateItems", 0))
        run(("updateInteractions", 0))
        if read("wLinkGrabState") & 0x80:
            run(("updateGrabbedObjectPosition", 0))
        run(("loadLinkAndCompanionAnimationFrame", 0), ("updateItemsPost", 0),
            ("updateChangedTileQueue", 0))

    def throws(boot_state):
        # The isolated room has flat flight paths and one solid wall in range.
        # Move through ordinary inputs before launch, without seeding item RAM.
        cases = (
            (0, 41, 0, 45, 0),      # no D-pad: drop
            (0x10, 41, 0, 45, 0),   # east
            (0x40, 41, 0, 45, 0),   # north
            (0x80, 41, 0, 45, 0),   # south
            (0x20, 28, 0, 36, 0),   # west: collision with the solid wall
            (0x20, 28, 0x10, 40, 0),  # west while previously facing east
            (0, 28, 0x10, 40, 0),   # east-facing drop
            (0, 28, 0x20, 40, 0),   # west-facing drop
            (0x10, 28, 0x20, 40, 0),  # east while previously facing west
            (0x10, 41, 0, 45, 16),  # keep moving through release and recovery
        )
        boot_state.seek(0)
        emulator.load_state(boot_state)
        metatiles = block("wRoomLayout", 192)
        samples, throw_link, debris = [], {}, []
        flight_stone = None
        for direction, stop, approach, toss, hold_direction in cases:
            boot_state.seek(0)
            emulator.load_state(boot_state)
            data = bytearray()
            previous = 0
            started = False
            for tick in range(toss + 49):
                if tick < 4:
                    keys = 1
                elif tick < stop:
                    keys = 0x81
                elif tick < toss - 2:
                    keys = approach
                elif tick == toss:
                    keys = 1 | direction
                else:
                    keys = direction if toss < tick < toss + hold_direction else 0
                step(keys, previous)
                previous = keys
                link = bytes(memory[1, LINK:LINK + 0x40])
                parent = block("w1ParentItem2", 0x40)
                item = block("w1ReservedItemC", 0x40)
                impact = bytes(memory[1, 0xd240:0xd280])
                throwing = parent[4] == 4
                flying = item[4] == 3 and item[0] != 0
                breaking = list(impact[1:3]) == [6, 0] and impact[0] != 0
                data.extend(bytes((keys, link[8], int(throwing))) + link[10:14] +
                            bytes((int(flying),)) + (item[10:16] if flying else bytes(6)) +
                            bytes((int(breaking),)) + (bytes((impact[13], impact[11])) if breaking else bytes(2)))
                if tick == toss and not (throwing and flying):
                    raise RuntimeError("The original Power Bracelet did not release its stone.")
                if tick == toss and flight_stone is None:
                    flight_stone = pose(item[13], item[11] + int.from_bytes(item[15:16], signed=True),
                                        actor="other")
                if tick == toss:
                    started = link[8] not in throw_link
                    if started:
                        throw_link[link[8]] = []
                if throwing and started:
                    throw_link[link[8]].append(pose(link[13], link[11], actor="link"))
                if breaking and direction == 0 and stop == 41:
                    debris.append(pose(impact[13], impact[11], actor="other"))
            if len(data) // 17 != toss + 49:
                raise RuntimeError("Invalid native throw sample size.")
            samples.append(bytes(data))
        if flight_stone is None or [len(throw_link.get(i, [])) for i in range(4)] != [9] * 4 or len(debris) != 17:
            raise RuntimeError(f"Native throw picture lengths differ: {list(map(len, throw_link.values()))}, {len(debris)}.")
        pixels = flight_stone + b"".join(frame for direction in range(4) for frame in throw_link[direction]) + b"".join(debris)
        trace = b"".join(bytes((len(data) // 17,)) + data for data in samples)
        print("Native throw state SHA-256:", sha256(trace).hexdigest())
        print("Native throw picture SHA-256:", sha256(pixels).hexdigest())
        return b"ORBT" + bytes((1, 4, 3, SIZE, ANCHOR, len(samples))) + metatiles + pixels + trace

    try:
        emulator.set_emulation_speed(0)
        run(("loadCommonGraphics", 0), ("loadPaletteHeader", 0x0f), ("loadScreenMusicAndSetRoomPack", 0),
            ("loadTilesetData", 0), ("loadTilesetGraphics", 0), ("loadDungeonLayout", 0),
            ("loadTilesetAndRoomLayout", 0), ("loadRoomCollisions", 0), ("generateVramTilesWithRoomChanges", 0),
            ("initializeRoomBoundaryAndLoadAnimations", 0), ("initializeRoom", 0), boot=True)
        for field, value in (("enabled", 1), ("state", 1), ("direction", 0), ("yh", 0x42), ("xh", 0x78),
                             ("collisionType", 0xc1), ("visible", 0x80),
                             ("collisionRadiusY", 6), ("collisionRadiusX", 6)):
            set_link(field, value)
        memory[1, LINK + 0x29] = 1
        write("wDisabledObjects", 0)
        write("wLinkHealth", 12)
        write("wLinkMaxHealth", 12)
        write("wActiveRing", 0xff)
        write("wInventoryA", 0x16)
        write("wScrollMode", 1)
        run(("specialObjectSetOamVariables", 0), ("animateLinkStanding", 0))
        tile = labels["wRoomLayout"][1] + STONE
        collision = labels["wRoomCollisions"][1] + STONE
        boot_state = BytesIO()
        emulator.save_state(boot_state)
        initial_floor = floor_patch()
        trace, poses = bytearray(), []
        floor = None
        previous = 0
        for tick, keys in enumerate(LIFT_INPUT):
            step(keys, previous)
            previous = keys
            grab = read("wLinkGrabState")
            x, y = memory[1, LINK + 0x0d], memory[1, LINK + 0x0b]
            z = block("w1ReservedItemC", 16)[15]
            expected_grab = 0 if tick == 0 else 0x41 if tick < 14 else 0xc2 if tick < 27 else 0x83
            expected_tile, expected_collision = (0x15, 0x0f) if tick < 14 else (0x4c, 0x00)
            if (grab, memory[tile], memory[collision]) != (expected_grab, expected_tile, expected_collision):
                raise RuntimeError(f"Original lift state did not match at tick {tick}.")
            trace.extend((keys, grab, memory[tile], memory[collision], x, y, z))
            if tick == 14:
                if read("wChangedTileQueueHead") != read("wChangedTileQueueTail"):
                    raise RuntimeError("Original changed-tile queue has not published the replacement.")
                floor = floor_patch()
            if 1 <= tick <= 26:
                poses.append(pose(x, y))
        if floor is None or floor == initial_floor:
            raise RuntimeError("Original replacement stone patch is missing.")
        # While holding the stone, the original uses the ordinary walk clock
        # but publishes raised-hand Link art and moves the stone with him.
        carry = []
        for direction in range(4):
            set_link("direction", direction)
            run(("animateLinkStanding", 0))
            seen = set()
            durations = []
            for _ in range(16):
                pointer = block("w1Link.animPointer", 2)
                if pointer in seen:
                    break
                seen.add(pointer)
                duration = block("w1Link.animCounter", 1)[0]
                durations.append(duration)
                run(("updateGrabbedObjectPosition", 0), ("loadLinkAndCompanionAnimationFrame", 0))
                carry.append(pose(x, y))
                expected_z = -14 if direction & 1 and len(durations) % 2 == 1 else -13
                if block("w1ReservedItemC", 16)[15] != expected_z & 0xff:
                    raise RuntimeError("The original carry height did not follow its walk frame.")
                for _ in range(duration):
                    run(("animateLinkWalking", 0))
            if durations != [2] + [6] * 12:
                raise RuntimeError(f"Native carry walk clock did not match Link's walk clock: {durations}.")

        # Re-run actual input with interruptions, an unsuccessful grab,
        # release during the hoist, and movement through the cleared tile.
        scenarios = [bytes(trace)]
        for inputs in ((1,) * 4 + (0x81,) * 5 + (1,) * 6 + (0x81,) * 24 + (0,) * 4,
                       (1,) * 4 + (0x81,) * 5 + (0x80,) * 6,
                       (0x81,) * 15,
                       (1,) * 4 + (0x81,) * 11 + (0,) * 14,
                       (1,) * 4 + (0x81,) * 24 + (0x40,) * 15):
            boot_state.seek(0)
            emulator.load_state(boot_state)
            data = bytearray()
            previous = 0
            for keys in inputs:
                step(keys, previous)
                previous = keys
                x, y = memory[1, LINK + 0x0d], memory[1, LINK + 0x0b]
                z = block("w1ReservedItemC", 16)[15]
                data.extend((keys, read("wLinkGrabState"), memory[tile], memory[collision], x, y, z))
            scenarios.append(bytes(data))
        traces = b"".join(bytes((len(data) // 7,)) + data for data in scenarios)
        print("Native lift state SHA-256:", sha256(traces).hexdigest())
        print("Native replacement RGB SHA-256:", sha256(floor).hexdigest())
        print("Native lift pose SHA-256:", sha256(b"".join(poses + carry)).hexdigest())
        return (b"ORBR" + bytes((1, 4, 3, STONE, SIZE, ANCHOR, len(poses), len(carry), len(scenarios)))
                + floor + b"".join(poses + carry) + traces), throws(boot_state)
    finally:
        emulator.stop(save=False)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ages", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    if version("pyboy") != "2.9.0":
        raise RuntimeError("Install the pinned PyBoy 2.9.0 dependency.")
    source = args.ages.read_bytes()
    if len(source) != 0x100000 or md5(source, usedforsecurity=False).hexdigest() != ROM_MD5:
        raise ValueError("Ages ROM does not match the pinned build.")
    symbols = args.ages.with_suffix(".sym").read_text(encoding="utf-8")
    with tempfile.TemporaryDirectory() as work:
        rom = Path(work) / "ages.gbc"
        rom.write_bytes(source)
        lift, throw = capture(rom, symbols)
    args.output.mkdir(parents=True, exist_ok=True)
    # The playable engine needs poses, not the reference inputs or original room snapshot.
    pose_bytes = SIZE * SIZE * 4
    lift_start = 13 + 16 * 16 * 3
    lift_end = lift_start + (lift[10] + lift[11]) * pose_bytes
    throw_start = 10 + 16 * 12
    throw_end = throw_start + (1 + 4 * 9 + 17) * pose_bytes
    artwork = b"ORBL" + bytes((1, SIZE, ANCHOR)) + lift[lift_start:lift_end] + throw[throw_start:throw_end]
    for name, pack in (("ages-maku-bracelet.orbr", lift), ("ages-maku-bracelet-throw.orbt", throw),
                       ("ages-bracelet-stone.orbl", artwork)):
        target = args.output / name
        temporary = target.with_suffix(".tmp")
        temporary.write_bytes(pack)
        temporary.replace(target)


if __name__ == "__main__":
    main()
