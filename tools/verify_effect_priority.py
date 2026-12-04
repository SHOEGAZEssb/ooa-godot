"""Verify overlapping effect ownership and suppression in the original audio driver."""
import argparse
from hashlib import md5
from pathlib import Path

from capture_selector_audio import enqueue
from capture_world_audio import EFFECT_CHANNELS, silent_checkpoint
from native_lookup import PINS
from native_startup import NativeStartup


def verify(game, rom, core):
    if md5(rom.read_bytes(), usedforsecurity=False).hexdigest() != PINS[game]:
        raise ValueError("The ROM does not match the pinned build.")
    with NativeStartup(core, rom) as native:
        checkpoint = silent_checkpoint(native, game)

        def render(commands):
            assert native.core.retro_unserialize(checkpoint, len(checkpoint))
            pcm, voices = [], []
            for frame in range(75):
                if frame in commands:
                    enqueue(native, game, *commands[frame])
                native.tick()
                pcm.append(bytes(native.audio))
                ram = native.memory()
                voices.append(tuple(ram[0x6d + slot] for slot in EFFECT_CHANNELS))
            return pcm, voices

        text, page, sword, bomb = 0x66, 0x89, 0x74, 0x6f
        # A no-op enqueue runs the same savestate round trip as a real
        # command, so the emulator's resampling state is treated equally.
        assert render({0: [page], 1: []}) == render({0: [page], 1: [text]})
        _, on_page_release = render({0: [page], 17: [text]})
        assert on_page_release == [(5, 0, 0, 0)] * 17 + [(0, 0, 0, 0)] * 58
        _, after_page = render({0: [page], 18: [text]})
        assert after_page[16:22] == [(5, 0, 0, 0), (0, 0, 0, 0)] + [(1, 0, 0, 0)] * 3 + [(0, 0, 0, 0)]
        _, interrupt_text = render({0: [text], 1: [page]})
        assert interrupt_text[:3] == [(1, 0, 0, 0), (5, 0, 0, 0), (5, 0, 0, 0)]
        _, during_bomb = render({0: [bomb], 1: [sword]})
        assert during_bomb == [(0, 0, 0, 11)] * 55 + [(0, 0, 0, 0)] * 20
        _, interrupt_sword = render({0: [sword], 1: [bomb]})
        assert interrupt_sword[:3] == [(0, 0, 0, 1), (0, 0, 0, 11), (0, 0, 0, 11)]
        _, separate = render({0: [text], 1: [sword]})
        assert separate[:4] == [(1, 0, 0, 0), (1, 0, 0, 1), (1, 0, 0, 1), (0, 0, 0, 1)]
        print(f"{game}: overlapping text/page and sword/explosion follow channel priority; square and noise coexist")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("core", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, args.core)
