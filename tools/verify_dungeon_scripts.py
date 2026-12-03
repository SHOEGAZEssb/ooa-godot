"""Run the original common key-drop and chest-reveal object scripts in both ROMs."""
import argparse
from hashlib import sha256
from importlib.metadata import version
from pathlib import Path

from native_lookup import NativeLookup, PINS

ACTOR = 0xd240
FRAMES = 50
ROOMS = {
    "ages": {1: (0x1e, 0x38, 0x58), 2: (0x30, 0x78, 0x58)},
    "seasons": {1: (0x1b, 0x78, 0x58), 2: (0x14, 0x78, 0x58)},
}


def verify(game, source):
    trace = bytearray()
    with NativeLookup(game, source, PINS[game]) as native:
        native.run("getChestData")
        memory = native.memory
        sounds = []
        sound_entry = 0x0c98 if game == "ages" else 0x0c74
        native.emulator.hook_register(0, sound_entry,
                                      lambda _: sounds.append(native.emulator.register_file.A), None)
        for subtype, (room, x, y) in ROOMS[game].items():
            for case in range(3):
                # Isolate the same producer and coordinates that the room loader supplies.
                for slot in range(ACTOR, 0xe000, 0x100):
                    memory[1, slot:slot + 0x40] = [0] * 0x40
                native.write("wActiveGroup", 4)
                native.write("wActiveRoom", room)
                native.write("wLinkDeathTrigger", 0)
                memory[native.labels["wGroup4RoomFlags"][1] + room] = 0x20 if case == 1 else 0
                memory[1, ACTOR:ACTOR + 4] = [1, 0x12, subtype, 0]
                memory[1, ACTOR + 11] = y
                memory[1, ACTOR + 13] = x
                tile = native.labels["wRoomLayout"][1] + (x >> 4 | y & 0xf0)
                memory[tile] = 0
                for tick in range(FRAMES):
                    native.write("wNumEnemies", 2 if tick < 2 else 1 if tick < 4 else 0)
                    native.write("wScrollMode", 0 if case == 2 and tick < 3 else 1)
                    native.write("wTextIsActive", int(case == 2 and 5 <= tick <= 7))
                    native.write("hActiveObject", ACTOR >> 8)
                    native.write("hActiveObjectType", 0x40)
                    sounds.clear()
                    if memory[1, ACTOR]:
                        native.run("interactionCode12", object_page=ACTOR >> 8)
                    actor = memory[1, ACTOR:ACTOR + 0x40]
                    slots = [slot for slot in range(ACTOR + 0x100, 0xe000, 0x100) if memory[1, slot]]
                    puffs = sum(memory[1, slot + 1] == 5 for slot in slots)
                    keys = [slot for slot in slots if memory[1, slot + 1] == 0x60]
                    key = keys[0] if keys else None
                    key_info = tuple(memory[1, key + offset] for offset in (2, 3, 11, 13)) if key else (0, 0, 0, 0)
                    trace.extend((actor[0], actor[4], actor[0x26], actor[0x27], memory[tile], puffs,
                                  len(keys), *key_info, sounds.count(0x4d)))
    print(f"{game}: {len(trace) // 12} common dungeon script updates, SHA-256 {sha256(trace).hexdigest()}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("ages", type=Path)
    parser.add_argument("seasons", type=Path)
    args = parser.parse_args()
    if version("pyboy") != "2.9.0":
        raise RuntimeError("Install the pinned PyBoy 2.9.0 dependency.")
    for name in PINS:
        verify(name, getattr(args, name))
