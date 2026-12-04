"""Replay original fixed heart piece collection and the native fourth-piece award."""

import argparse
import struct
from io import BytesIO
from pathlib import Path

from capture_treasure_presentation import capture_textbox
from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprites
from verify_dungeon_treasure import load_room

# Room and original producer coordinates; the room loader creates the item.
CASES = {"ages": (0x000D, 0x78, 0x38), "seasons": (0x002D, 0x38, 0x18)}
LINK = 0xD000


def defer_text_thread(native):
    def defer(_):
        registers = native.emulator.register_file
        sp = registers.SP
        registers.PC = native.memory[sp] | (native.memory[sp + 1] << 8)
        registers.SP = sp + 2
    native.emulator.hook_register(*native.labels["threadRestart"], defer, None)


def verify(game, rom, pieces, art_directory):
    room, x, y = CASES[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        load_room(native, game, room)
        defer_text_thread(native)
        labels, memory = native.labels, native.memory
        flag = labels[f"wGroup{room >> 8}RoomFlags"][1] + (room & 255)
        for label, value in (("wNumHeartPieces", pieces), ("wLinkHealth", 8)):
            native.write(label, value)
        for offset, value in ((0, 1), (4, 1), (8, 3), (11, y), (13, x + 12),
                              (0x1a, 0xc1), (0x24, 0x80), (0x26, 6), (0x27, 6), (0x29, 1)):
            memory[1, LINK + offset] = value
        native.run("animateLinkStanding")

        def rewards():
            return [slot for slot in range(0xd240, 0xe000, 0x100) if memory[1, slot] and memory[1, slot + 1] == 0x60]

        for _ in range(3):
            native.run("updateInteractions")
        drop, = rewards()
        assert (memory[1, drop + 13], memory[1, drop + 11]) == (x, y), (game, hex(drop), bytes(memory[1, drop:drop + 0x36]).hex(), native.read("wNumHeartPieces"), memory[flag])
        assert not memory[flag] & 0x20 and native.read("wNumHeartPieces") == pieces
        art = None
        if art_directory is not None and pieces == 0:
            art = capture_sprites(native, (drop,))

        memory[1, LINK + 13] = x + 11
        native.run("updateInteractions")
        assert memory[flag] & 0x20
        assert native.read("wNumHeartPieces") == pieces + 1
        assert (native.read("wLinkMaxHealth"), native.read("wLinkHealth")) == (12, 8)
        pickup_text = native.read("wTextIndexH") << 8 | native.read("wTextIndexL")

        if art is not None:
            snap = BytesIO()
            native.emulator.save_state(snap)
            for label in ("updateInteractions", "updateSpecialObjects", "loadLinkAndCompanionAnimationFrame"):
                native.run(label)
            held_y = (memory[1, drop + 11] - y) & 255
            held_x = (memory[1, drop + 13] - (x + 11)) & 255
            pose = capture_sprites(native, (LINK,))
            snap.seek(0)
            native.emulator.load_state(snap)
            write_pack(art_directory, f"{game}-heart-piece-ground.orhp", b"ORHP\x01" + bytes((held_x, held_y)) + art + pose)

        before = (pieces + 1, 12, 8)
        changes = []

        def observe(frame):
            nonlocal before
            current = tuple(native.read(label) for label in ("wNumHeartPieces", "wLinkMaxHealth", "wLinkHealth"))
            if current != before:
                changes.append((frame, current))
                before = current

        text = capture_textbox(native, pickup_text, observe)
        expected = [(pieces + 1, 12, 12)] if pieces < 3 else [(0, 12, 8), (0, 16, 16)]
        assert [state for _, state in changes] == expected, (game, pieces, changes)
        assert pickup_text == 0x0417
        # The producer sees the persistent flag before allocating a new drop.
        load_room(native, game, room)
        for _ in range(3):
            native.run("updateInteractions")
        assert not rewards() and memory[flag] & 0x20, (game, pieces, rewards(), memory[flag])
        print(f"{game} ${room:04x} prior pieces {pieces}, text ${pickup_text:04x}: {changes}")
        if art_directory is not None:
            write_pack(art_directory, f"{game}-heart-piece-{pieces + 1}.ordg", text)
        return tuple(frame for frame, _ in changes)


def write_pack(directory, name, data):
    directory.mkdir(parents=True, exist_ok=True)
    target = directory / name
    temp = target.with_suffix(target.suffix + ".tmp")
    temp.write_bytes(data)
    temp.replace(target)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    frames = [frame for pieces in range(4) for frame in verify(args.game, args.rom, pieces, args.art_directory)]
    if args.art_directory is not None:
        pack = b"ORHC\x01" + bytes((1 if args.game == "ages" else 2,)) + struct.pack("<5H", *frames)
        write_pack(args.art_directory, f"{args.game}-heart-piece.orhc", pack)
