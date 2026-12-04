"""Generate shared status-bar artwork from the pinned games' actual PPU output."""
import argparse
import ctypes as c
from pathlib import Path
import struct
import zlib

from capture_file_menu import INPUT
from capture_opening_story import store
from capture_prologue import EXPECTED_START, location, text_gate
from native_lookup import NativeLookup, PINS
from native_startup import NativeStartup

W, H = 160, 16
SIZE = W * H * 2
ITEMS = (1, 3, 5, 6, 0x0f, 0x13, 0x15, 0x16, 0x17, 0x19)
LEVELS = {1: "wShieldLevel", 5: "wSwordLevel", 6: "wBoomerangLevel",
          0x13: "wSlingshotLevel", 0x16: "wBraceletLevel", 0x17: "wFeatherLevel"}
SEED_ITEMS = (0x0f, 0x13, 0x19)
SEEDS = {0: "wNumEmberSeeds", 2: "wNumPegasusSeeds", 3: "wNumGaleSeeds", 4: "wNumMysterySeeds"}


def crop(raw, x, y, width, height):
    return b"".join(raw[(row * W + x) * 2:(row * W + x + width) * 2]
                    for row in range(y, y + height))


def physical_start(native, game):
    for frame in range(1, 6236):
        native.tick(*([INPUT[frame]] if frame in INPUT else []))
    wait = 0
    for _ in range(8000):
        before = native.memory()
        if (location(before, game)[0] == EXPECTED_START[game] and before[0x2ef] == 1
                and before[0xba0] == 0 and before[0x4ab] == 0):
            for _ in range(20):
                native.tick()
            return
        wait = wait + 1 if text_gate(before) else 0
        native.tick(*(("a",) if wait == 32 else ()))
    raise ValueError(f"{game}: could not reach the native status bar")


def capture(game, rom, core):
    symbols = NativeLookup(game, rom, PINS[game]).labels
    with NativeStartup(core, rom) as native:
        physical_start(native, game)
        state = c.create_string_buffer(native.core.retro_serialize_size())
        assert native.core.retro_serialize(state, len(state))
        rewind = native.core.retro_unserialize
        rewind.argtypes = [c.c_void_p, c.c_size_t]
        rewind.restype = c.c_bool
        initial = native.screen[:SIZE]

        def sample(capacity=12, health=12, money=0, b=0, a=0, level=1, seed=0, stock=0):
            assert rewind(state, len(state))
            wram = native.core.retro_get_memory_data(2)

            def write(label, *values):
                if label in symbols:
                    c.memmove(wram + symbols[label][1] - 0xc000, bytes(values), len(values))

            bcd = (money // 10 % 10 << 4) + money % 10
            write("wNumRupees", bcd, money // 100)
            write("wDisplayedRupees", bcd, money // 100)
            write("wLinkMaxHealth", capacity)
            write("wLinkHealth", health)
            write("wDisplayedHearts", health)
            write("wInventoryB", b)
            write("wInventoryA", a)
            for item in (b, a):
                if not item:
                    continue
                write("wObtainedTreasureFlags", *([255] * 16))
                if item in LEVELS:
                    write(LEVELS[item], level)
                count = (stock // 10 << 4) + stock % 10
                if item == 3:
                    write("wNumBombs", count)
                if item in SEED_ITEMS:
                    write(SEEDS[seed], count)
                    write("wSatchelSelectedSeeds" if item == 0x19 else "wShooterSelectedSeeds", seed)
                    write("wSeedSatchelLevel", 1)
            write("wStatusBarNeedsRefresh", 0x1f)
            for _ in range(8):
                native.tick()
            return native.screen[:SIZE]

        normal = sample()
        assert normal == initial, f"{game}: base HUD differs from natural opening"
        digits = b"".join(crop(sample(money=ddd * 111), 80, 8, 8, 8) for ddd in range(10))
        heart_digits = b"".join(crop(sample(health=4 + hp), 112, 0, 8, 8) for hp in range(5))
        blank = crop(normal, 152, 8, 8, 8)
        layouts = []
        patches = []
        entries = 0
        for compact, capacity in enumerate((12, 60)):
            base = sample(capacity=capacity)
            layouts.append(base)
            records = 0
            for button in (0, 1):
                for item in ITEMS:
                    if game == "ages" and item == 0x13 or game == "seasons" and item == 0x0f:
                        continue
                    for level in range(1, 4 if item == 5 else 3 if item in LEVELS else 2):
                        for seed in SEEDS if item in SEED_ITEMS else (0,):
                            def equipped(stock=0):
                                return sample(capacity=capacity, b=item if button == 0 else 0,
                                              a=item if button == 1 else 0, level=level, seed=seed, stock=stock)

                            variation = equipped()
                            touched = [i for i in range(W * H) if variation[i * 2:i * 2 + 2] != base[i * 2:i * 2 + 2]]
                            if not touched:
                                continue
                            x, y = min(i % W for i in touched), min(i // W for i in touched)
                            width = max(i % W for i in touched) - x + 1
                            height = max(i // W for i in touched) - y + 1
                            patches.append(bytes((compact, button, item, level, seed, x, y, width, height)) +
                                           crop(variation, x, y, width, height))
                            if item == 3 or item in SEED_ITEMS:
                                count_x = 16 if button == 0 else 56 - compact * 8
                                patches.append(b"".join(crop(equipped(digit * 11), count_x, 8, 16, 8)
                                                        for digit in range(10)))
                            records += 1
            entries += records
            if records < 18:
                raise ValueError(f"{game}: too few original HUD item patches")
        both = sample(b=5, a=1, money=123, health=10)
        fixture = normal + both + sample(capacity=60, b=5, a=1, money=456, health=38)
        fixture += sample(b=3, a=0x19, stock=47, seed=3, money=987)
        return b"".join(layouts) + blank + digits + heart_digits + b"".join(patches), entries, fixture


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("core", type=Path)
    parser.add_argument("assets", type=Path)
    args = parser.parse_args()
    data, entries, fixtures = capture(args.game, args.rom, args.core)
    game_id = 1 if args.game == "ages" else 2
    store(args.assets, f"{args.game}-hud.orhb", struct.pack("<4sBBH", b"ORHB", 2, game_id, entries) + zlib.compress(data, 9))
    store(args.assets, f"{args.game}-hud-test.orht", b"ORHT\x01" + bytes([game_id]) + zlib.compress(fixtures, 9))
    print(f"{args.game}: original HUD and {entries} item patches")
