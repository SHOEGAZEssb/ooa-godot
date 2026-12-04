"""Capture native crystal part poses and trace the original Ages switch puzzle."""

import argparse
from pathlib import Path

from native_lookup import NativeLookup, PINS
from native_sprite_capture import capture_sprite


def verify(rom, room, art=None, final=False):
    with NativeLookup("ages", rom, PINS["ages"]) as native:
        native.run("getChestData")
        for label, value in (("wActiveGroup", 4), ("wActiveRoom", room & 255), ("wLoadedTilesetLayout", 255),
                             ("wLinkObjectIndex", 0xd0), ("wcc05", 2), ("wScrollMode", 1),
                             ("wSwordLevel", 1), ("wInventoryA", 5), ("wActiveRing", 0xff),
                             ("wLinkHealth", 12), ("wLinkMaxHealth", 12)):
            native.write(label, value)
        for label in ("loadScreenMusicAndSetRoomPack", "loadTilesetData", "loadTilesetAndRoomLayout",
                      "loadRoomCollisions", "initializeRoomBoundaryAndLoadAnimations", "loadCommonGraphics",
                      "refreshObjectGfx", "clearEnemies", "parseObjectData", "specialObjectSetOamVariables"):
            native.run(label, argument=0)
        memory = native.memory
        part, = [slot for slot in range(0xd0c0, 0xe000, 0x100)
                 if memory[1, slot] and memory[1, slot+1] == 0x24]
        mask, y, x = (memory[1, part + field] for field in (2, 11, 13))
        tile = y & 0xf0 | x >> 4
        layout = native.labels["wRoomLayout"][1] + tile
        collision = native.labels["wRoomCollisions"][1] + tile
        flags = native.labels["wGroup4RoomFlags"][1] + (room & 255)
        global_flags = native.labels["wGlobalFlags"][1]
        for field, value in (("enabled", 1), ("state", 1), ("collisionType", 0x80), ("collisionRadiusY", 6),
                             ("collisionRadiusX", 6), ("health", 1), ("direction", 1), ("visible", 0xc1),
                             ("yh", y), ("xh", x-17), ("invincibilityCounter", 127)):
            memory[1, native.labels["w1Link." + field][1]] = value
        native.run("animateLinkStanding")
        native.run("loadPaletteHeader", argument=0x0f)
        native.run("loadTilesetGraphics", argument=0)
        native.write("wSwitchState", 0xf0 ^ mask if final else 0)
        native.run("updateInteractions")
        native.run("updateParts")
        assert (memory[layout], memory[collision]) == (0x0a, 0x0f)
        assert tuple(memory[1, part+0x26:part+0x28]) == (4, 4)
        if art is not None:
            poses = capture_sprite(native, part)

        events = {}
        reads = (
            ("broken", lambda: not (memory[1, part+0x24] & 0x80)),
            ("locked", lambda: bool(native.read("wDisableWarpTiles"))),
            ("shake", lambda: bool(native.read("wScreenShakeCounterX"))),
            ("flag", lambda: bool(memory[flags] & 0x40)),
            ("unlocked", lambda: "locked" in events and not native.read("wDisableWarpTiles")),
            ("complete", lambda: bool(memory[global_flags+1] & 0x80)),
        )
        for tick in range(1, 379 if final else 224):
            native.write("wFrameCounter", (tick-1) & 255)
            native.write("wKeysPressed", int(tick == 1))
            for label in ("updateSpecialObjects", "updateInteractions", "updateItems", "updateParts",
                          "loadLinkAndCompanionAnimationFrame", "updateItemsPost",
                          "checkEnemyAndPartCollisionsIfTextInactive"):
                native.run(label)
            for event, read in reads:
                if read():
                    events.setdefault(event, tick)
            if native.read("wTextIsActive"):
                text = native.read("wTextIndexH") << 8 | native.read("wTextIndexL")
                events[f"text{text:04x}"] = tick
                # A fixture dismissal at the visible start isolates script logic;
                # the independent textbox capture verifies actual page gates.
                native.write("wTextIsActive", 0)
            if tick == 5 and art is not None:
                poses += capture_sprite(native, part)

        expected = dict(broken=5, locked=6, shake=37, text1600=219, flag=220, unlocked=377 if final else 222)
        if final:
            expected.update(text1601=376, complete=377)
        assert events == expected, (room, events)
        print(f"Ages ${room:04x} tile=${tile:02x} mask=${mask:02x}: {events}")
        if art is not None:
            art.mkdir(parents=True, exist_ok=True)
            out = art / "ages-breakable-switch.orca"
            temporary = out.with_suffix(".tmp")
            temporary.write_bytes(b"ORCA\x01\x04\x04" + poses)
            temporary.replace(out)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("rom", type=Path)
    parser.add_argument("--art", type=Path)
    args = parser.parse_args()
    for room in (0x045d, 0x045f, 0x0461, 0x0463):
        verify(args.rom, room, art=args.art if room == 0x045d else None)
    verify(args.rom, 0x0463, final=True)


if __name__ == "__main__":
    main()
