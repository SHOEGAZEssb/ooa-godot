"""Measure the original Game Boy behavior for repeated textbox sound commands."""
import argparse
from hashlib import md5
import math
from pathlib import Path
import struct

from capture_selector_audio import enqueue
from capture_world_audio import silent_checkpoint
from native_lookup import PINS
from native_startup import NativeStartup


def verify(game, rom, core):
    if md5(rom.read_bytes(), usedforsecurity=False).hexdigest() != PINS[game]:
        raise ValueError("The ROM does not match the pinned build.")
    with NativeStartup(core, rom) as native:
        checkpoint = silent_checkpoint(native, game)

        def render(commands):
            assert native.core.retro_unserialize(checkpoint, len(checkpoint))
            for _ in range(90):
                native.tick()
            pcm, starts, priorities = [], [], []
            for frame in range(48):
                if frame in commands:
                    starts.append(len(pcm))
                    enqueue(native, game, 0x66)
                native.tick()
                pcm.extend(value for value, in struct.iter_unpack("<h", native.audio))
                ram = native.memory()
                priorities.append(tuple(ram[0x6d + slot] for slot in (2, 3, 5, 7)))
            return pcm, starts, priorities

        isolated, _, _ = render({0})
        native_repeat, starts, priorities = render(set(range(0, 32, 4)))
        assert priorities[:32] == ([(1, 0, 0, 0)] * 3 + [(0, 0, 0, 0)]) * 8

    length = min(len(isolated), len(native_repeat))
    additive = [0] * length
    retriggered = [0] * length
    for i, start in enumerate(starts):
        end = starts[i + 1] if i + 1 < len(starts) else length
        for offset in range(length - start):
            sample = isolated[offset]
            additive[start + offset] += sample
            if start + offset < end:
                retriggered[start + offset] = sample

    def rms(samples):
        return math.sqrt(sum(x * x for x in samples) / len(samples))

    def peak(samples):
        return max(map(abs, samples))

    # Compare only the intended cue train (not the silent padding after it).
    stimulus = slice(0, starts[-1] + starts[1])
    original, add, replace = (signal[stimulus] for signal in (native_repeat, additive, retriggered))
    assert peak(replace) == peak(original) < peak(add), (game, peak(original), peak(add), peak(replace))
    assert abs(rms(replace) - rms(original)) < abs(rms(add) - rms(original)), (game, rms(original), rms(add), rms(replace))
    print(f"{game}: repeated native cue owns square voice once; peaks ROM={peak(original)}, additive={peak(add)}, retrigger={peak(replace)}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("core", type=Path)
    args = parser.parse_args()
    verify(args.game, args.rom, args.core)
