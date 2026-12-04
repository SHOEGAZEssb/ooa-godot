"""Verify the first native on-foot route and its story gate in a fresh file."""
import argparse
from hashlib import md5
from pathlib import Path

from capture_file_menu import INPUT
from capture_prologue import EXPECTED_START, location, text_gate
from native_lookup import PINS
from native_startup import NativeStartup


def verify(game, rom, core):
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
    args = parser.parse_args()
    verify(args.game, args.rom, args.gambatte)
