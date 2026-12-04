"""Verify the original ordinary heart refill purchase, decline, and insufficient funds."""

import argparse
from io import BytesIO
from pathlib import Path

from capture_treasure_presentation import capture_textbox_stills
from native_sprite_capture import capture_sprites
from native_lookup import NativeLookup, PINS
from verify_dungeon_treasure import load_room

ROOMS = {"ages": 0x025E, "seasons": 0x01A6}


def verify(game, rom, balance, buy, art=None):
    room = ROOMS[game]
    with NativeLookup(game, rom, PINS[game]) as native:
        read, write, memory = native.read, native.write, native.memory
        load_room(native, game, room)
        write("wInShop", 2)
        if game == "seasons":
            # The normal Seasons shop needs Link to have the sword.
            native.emulator.register_file.C = 1
            native.run("giveTreasure", argument=5)
        write("wLinkHealth", 4)
        write("wNumRupees", ((balance // 10) << 4) | balance % 10)
        wallet = native.labels["wNumRupees"][1]
        memory[wallet + 1] = 0

        for offset, value in ((0, 1), (4, 1), (8, 0), (11, 0x38), (13, 0x80), (0x1a, 0xc1),
                              (0x24, 0xc0), (0x26, 6), (0x27, 6), (0x29, 1)):
            memory[1, 0xD000 + offset] = value
        native.run("animateLinkStanding")

        def actor(obj, subtype):
            row, = (slot for slot in range(0xd040, 0xe000, 0x100) if memory[1, slot]
                    and bytes(memory[1, slot + 1:slot + 3]) == bytes((obj, subtype)))
            return row

        for _ in range(3):
            native.run("updateInteractions")
        keeper, heart = actor(0x46, 0), actor(0x47, 1)
        assert tuple(memory[1, heart + field] for field in (4, 11, 13)) == (1, 0x28, 0x80)

        native.run("loadCommonGraphics")
        for _ in range(3):
            native.run("updateAllObjects")
        if art is not None and "actors" not in art:
            art["actors"] = b"".join(capture_sprites(native, (slot,), size=32) for slot in (keeper, heart))

        # Verify the original A/B grab query against the real placed shelf.
        write("wGameKeysJustPressed", 1)
        native.run("checkShopInput", argument=0)
        assert read("wLinkGrabState") == 0x83, (game, "shelf unavailable")
        write("wGameKeysJustPressed", 0)

        # Stage the completed lift; the original counter interaction and
        # conversation, including affordability and award, run untouched.
        write("wLinkGrabState", 1)
        write("wLinkGrabState2", 8)
        held = native.labels["w1Link.relatedObj2"][1]
        memory[1, held:held + 2] = list(heart.to_bytes(2, "little"))
        memory[1, heart + 4:heart + 6] = [2, 1]
        x, y = (0x88, 0x62) if game == "ages" else (0x44, 0x48)
        memory[1, 0xd000 + 11], memory[1, 0xd000 + 13] = y, x
        memory[1, 0xd008] = 0 if game == "ages" else 3
        write("wGameKeysJustPressed", 1)
        native.run("linkInteractWithAButtonSensitiveObjects")
        write("wGameKeysJustPressed", 0)
        native.run("updateInteractions")
        assert memory[1, keeper + 4] == 2, (game, "counter interaction did not start")

        texts = []
        balance_changes = []
        previous = memory[wallet]
        for tick in range(1, 24):
            native.run("updateInteractions")
            if memory[wallet] != previous:
                balance_changes.append(tick)
                previous = memory[wallet]
            if read("wTextIsActive"):
                text = read("wTextIndexH") << 8 | read("wTextIndexL")
                texts.append(text)
                if art is not None and text in (0x1202, 0x1206, 0x044c) and text not in art:
                    checkpoint = BytesIO()
                    native.emulator.save_state(checkpoint)
                    try:
                        art[text] = capture_textbox_stills(native, text, choice=text == 0x1202)
                    finally:
                        checkpoint.seek(0)
                        native.emulator.load_state(checkpoint)
                write("wSelectedTextOption", 0 if buy else 1)
                write("wTextIsActive", 0)

        success = buy and balance >= 10
        result = balance - 10 if success else balance
        assert memory[wallet] == ((result // 10) << 4) | result % 10
        assert read("wLinkHealth") == (12 if success else 4)
        assert bool(memory[1, heart]) != success
        assert texts[0] == 0x1202 and (0x1206 in texts) == (buy and balance < 10)
        assert (0x044c in texts) == success
        assert balance_changes == ([9] if success else [])
        print(f"{game} ${room:04x}: {balance} rupees, confirm={buy}, balance {result}, health {read('wLinkHealth')}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art-directory", type=Path)
    args = parser.parse_args()
    artwork = {} if args.art_directory is not None else None
    for funds, buy in ((15, True), (15, False), (5, True)):
        verify(args.game, args.rom, funds, buy, artwork)
    if artwork is not None:
        args.art_directory.mkdir(parents=True, exist_ok=True)
        target = args.art_directory / f"{args.game}-ordinary-shop.orhq"
        temporary = target.with_suffix(".tmp")
        temporary.write_bytes(b"ORHQ\x02" + b"".join(artwork[key] for key in ("actors", 0x1202, 0x1206, 0x044c)))
        temporary.replace(target)
