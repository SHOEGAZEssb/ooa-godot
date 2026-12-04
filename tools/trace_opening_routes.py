"""Verify the first native on-foot route and its story gate in a fresh file."""
import argparse
import struct
from hashlib import md5
from pathlib import Path

from capture_file_menu import INPUT
from capture_prologue import EXPECTED_START, location, text_gate
from native_lookup import PINS
from native_startup import NativeStartup


def verify_cast(native, assets):
    # The libretro framebuffer is the preceding update's OAM. Compare only
    # opaque sprite pixels in fully in-bounds samples, alongside current RAM.
    cast = [(72, 24), (56, 56), (88, 56)]
    tracks = []
    for x, y in cast:
        raw = (assets / f"ages-npc-006a-0000-{y:02x}{x:02x}.orna").read_bytes()
        assert raw[:5] == b"ORNA\x02"
        loop, count, poses = raw[9:12]
        idle, start = raw[12:12 + count], 12 + count
        masks = []
        for i in range(poses):
            rgba = raw[start + i * 2304:start + (i + 1) * 2304]
            masks.append([(j % 24, j // 24, (r >> 3, g >> 3, b >> 3))
                          for j, (r, g, b, a) in enumerate(struct.iter_unpack("4B", rgba)) if a])
        offset = start + poses * 2304 + 19 * 19 * 4
        spec = struct.Struct("<BBBHHbbBB")
        lead, cue, turn, run, leave, dx, dy, flee_loop, count = spec.unpack_from(raw, offset)
        tracks.append((masks, (idle, loop), (raw[offset + spec.size:][:count], flee_loop),
                       lead, cue, turn, run, leave, dx, dy))

    ram = native.memory()
    slots = {ram[i + 3]: i for i in range(0x1240, 0x1f41, 0x100) if ram[i] and ram[i + 1] == 0x32}
    assert sorted(slots) == [0, 1, 2]
    compared = 0
    for age in range(267):
        ram = native.memory()
        pix = struct.unpack("<23040H", native.screen)
        assert ram[0xfd0] == (age >= 133), age
        for role, slot in slots.items():
            masks, idle, flee, lead, cue, turn, run, leave, dx, dy = tracks[role]
            assert cue == 1
            elapsed = age - 133
            assert bool(ram[slot]) == (elapsed < leave), (age, role, "visibility")
            x, y = cast[role]
            if elapsed < leave:
                move = max(0, elapsed - run)
                assert (ram[slot + 13], ram[slot + 11]) == ((x + dx * move) & 255, (y + dy * move) & 255)
                expected_state = 0 if elapsed < 0 else 1 if elapsed < turn else 2 if elapsed < run else 3
                assert ram[slot + 5] == expected_state, (age, role, "state")
            if age == 0 or elapsed - 1 >= leave:
                continue
            before = elapsed - 1
            move = max(0, before - run)
            x, y = x + dx * move, y + dy * move
            if not (12 <= x <= 148 and 12 <= y <= 116):
                continue
            frames, loop = flee if before >= turn else idle
            tick = before - turn if before >= turn else age - 1 - 2 + lead
            pose = frames[tick if tick < len(frames) else loop + (tick - loop) % (len(frames) - loop)]
            for sx, sy, rgb in masks[pose]:
                value = pix[(y + 4 + sy) * 160 + x - 12 + sx]
                assert (value >> 11, (value >> 6) & 31, value & 31) == rgb, (age, role, "pose")
            compared += 1
        native.tick()
    print(f"Ages: original rescue matched cast visibility, motion and {compared} framebuffer sprite poses.")


def verify(game, rom, core, assets=None):
    if md5(rom.read_bytes(), usedforsecurity=False).hexdigest() != PINS[game]:
        raise ValueError(f"{game}: ROM does not match the pinned build.")
    ages = game == "ages"
    intro_flag = 0x6d1 if ages else 0x6cb
    with NativeStartup(core, rom) as native:
        wait = 0
        playable = None
        saw_prompt = False
        for tick in range(1, 9000):
            ram = native.memory()
            before, _, disabled = location(ram, game)
            if playable is None and (before == EXPECTED_START[game] and ram[0x2ef] == 1 and
                                     not disabled & 0x81 and ram[0xba0] == 0 and ram[0x4ab] == 0):
                playable = tick
            inputs = ()
            if tick < 6236:
                inputs = (INPUT[tick],) if tick in INPUT else ()
            elif playable is None:
                wait = wait + 1 if text_gate(ram) else 0
                inputs = ("a",) if wait == 32 else ()
            else:
                update = tick - playable
                if update == 4:
                    inputs = ("start", "select")
                if 5 <= update <= 24:
                    assert ram[0xbcb] == 0 and ram[intro_flag] & 4 == 0, (game, update, "early menu opens")
                if ages:
                    if 30 <= update < 251:
                        inputs = ("up",)
                    wait = wait + 1 if text_gate(ram) else 0
                    if wait == 32:
                        inputs = ("a",)
                    if update == 240:
                        assert before == (0, 0x7a, 72, 6, 0) and disabled & 1 and ram[0xba0], (update, before)
                        saw_prompt = True
                    if update == 390:
                        assert saw_prompt and before == (0, 0x6a, 72, 118, 0) and not disabled, (update, before)
                        print("ages: on foot 008a -> 007a; north edge Help! gates 006a, then scripted walk and scroll")
                        if assets is not None:
                            verify_cast(native, assets)
                        return
                else:
                    if 30 <= update < 184:
                        inputs = ("right",)
                    elif 184 <= update < 207:
                        inputs = ("up",)
                    elif update == 212:
                        assert ram[0xba0] == 0 and before == (0, 0x98, 23, 53, 0), (update, before)
                        inputs = ("a",)
                    if update == 213:
                        assert before[:2] == (0, 0x98) and ram[0xba0] == 1 and not disabled
                        print("seasons: on foot 0097 -> 0098; face the first member and press A to start troupe dialogue")
                        return
            native.tick(*inputs)
    raise RuntimeError(f"{game}: opening route never reached its first story gate")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--gambatte", type=Path, required=True)
    parser.add_argument("--assets", type=Path, help="compare generated Ages cast against the original framebuffer")
    args = parser.parse_args()
    verify(args.game, args.rom, args.gambatte, args.assets)
