"""Verify ordinary opening dialogue placement from an on-foot approach to an NPC."""
import argparse
from pathlib import Path

from capture_prologue import location
from native_lookup import NativeLookup, PINS
from native_startup import NativeStartup
from trace_camp_conversations import enter as walk_to_camp
from trace_meadow_conversations import walk_to_meadow


def verify(game, rom, core):
    textbox = NativeLookup(game, rom, PINS[game]).labels["wTextboxPosition"][1] & 0x1fff
    ages = game == "ages"
    expected_room, expected_line, player_x = (0x39, 0x2510, 91) if ages else (0x98, 0x0c02, 103)
    for player_y, expected_position in ((71, 2), (72, 0)):
        with NativeStartup(core, rom) as native:
            (walk_to_meadow if ages else walk_to_camp)(native)

            def move(direction, target):
                component = 2 if direction in ("left", "right") else 3
                sign = 1 if direction in ("right", "down") else -1
                for _ in range(150):
                    where = location(native.memory(), game)[0]
                    if sign * (where[component] - target) >= 0:
                        return
                    native.tick(direction)
                raise RuntimeError(f"Unable to walk {direction} to {target}.")

            if ages:
                move("down", player_y)
                move("right", player_x)
            else:
                move("right", 56)
                move("up", 48)
                move("right", 102)
                move("down", player_y)
                native.tick("right")
            native.tick()
            assert location(native.memory(), game)[0][:4] == (0, expected_room, player_x, player_y)
            native.tick("a")
            for _ in range(120):
                ram = native.memory()
                if ram[0xba0]:
                    assert int.from_bytes(ram[0xba2:0xba4], "little") - 0x400 == expected_line
                    for _ in range(8):
                        native.tick()
                    assert native.memory()[textbox] == expected_position
                    print(f"{game}: room ${expected_room:02x} text ${expected_line:04x} y={player_y} native position={expected_position}")
                    break
                native.tick()
            else:
                raise RuntimeError("The opening NPC did not respond.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("core", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, args.core)
