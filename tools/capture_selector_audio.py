"""Capture the selector's two native sounds using the unmodified ROM audio driver."""
import argparse
import ctypes as c
from hashlib import md5
from io import BytesIO
from pathlib import Path
import struct
import wave

from capture_opening_story import store
from native_lookup import PINS
from native_startup import NativeStartup

# Match playSound and timerInterrupt in bank0.s. This offline probe posts an
# audio command to their queue; it does not patch program code or game saves.
QUEUE_TAIL = {"ages": 0x1B5, "seasons": 0x1B3}
SOUNDS = {"move": 0x84, "confirm": 0x56}


class MemoryDescriptor(c.Structure):
    _fields_ = [("flags", c.c_uint64), ("pointer", c.c_void_p), ("offset", c.c_size_t),
                ("start", c.c_size_t), ("select", c.c_size_t), ("disconnect", c.c_size_t),
                ("length", c.c_size_t), ("space", c.c_char_p)]


class MemoryMap(c.Structure):
    _fields_ = [("descriptors", c.POINTER(MemoryDescriptor)), ("count", c.c_uint)]


class NativeAudioCapture(NativeStartup):
    """Post commands without reloading state and disturbing the resampler."""

    def _environment(self, command, argument):
        if command == (36 | 0x10000):  # SET_MEMORY_MAPS
            mapping = c.cast(argument, c.POINTER(MemoryMap)).contents
            self.audio_ram = {}
            for descriptor in mapping.descriptors[:mapping.count]:
                if (descriptor.start in (0xff80, 0xc000) and descriptor.pointer and
                        descriptor.select == descriptor.disconnect == 0):
                    self.audio_ram[descriptor.start] = (c.c_ubyte * descriptor.length).from_address(
                        descriptor.pointer + descriptor.offset)
            return True
        return super()._environment(command, argument)

    def post(self, game, *commands):
        ram = getattr(self, "audio_ram", {})
        hram, wram = ram.get(0xff80), ram.get(0xc000)
        index = QUEUE_TAIL[game] - 0x180
        if hram is None or wram is None or len(hram) <= index or len(wram) < 0xb0:
            raise RuntimeError("The capture core did not expose HRAM and WRAM.")
        tail = hram[index]
        if hram[index - 1] != tail or not 0xa0 <= tail <= 0xaf or len(commands) >= 16:
            raise RuntimeError("Expected an idle native audio command queue.")
        for command in commands:
            wram[tail] = command
            tail = (tail + 1) & 0xaf
        hram[index] = tail

    def warm_up(self, game):
        for tick in range(1, 5240):
            self.tick(*("start",) if tick == 5200 else ())
        self.post(game, 0xf0, 0xf1)
        for _ in range(60):
            self.tick()
        if max(abs(sample) for sample, in struct.iter_unpack("<h", self.audio)) >= 8:
            raise RuntimeError("The native music driver did not settle to silence.")


def enqueue(native, game, *commands):
    size = native.core.retro_serialize_size()
    buffer = c.create_string_buffer(size)
    if not native.core.retro_serialize(buffer, size):
        raise RuntimeError("Could not read Gambatte state.")
    state = bytearray(buffer.raw)
    if state[:2] != b"\0\x01":
        raise ValueError("Unsupported Gambatte capture state version.")
    offset = 5 + int.from_bytes(state[2:5], "big")
    sections = {}
    while offset < len(state):
        end = state.index(0, offset)
        length = int.from_bytes(state[end + 1:end + 4], "big")
        sections[bytes(state[offset:end])] = (end + 4, length)
        offset = end + 4 + length
    hram, hram_size = sections[b"hram"]
    wram, wram_size = sections[b"wram"]
    tail_index = hram + QUEUE_TAIL[game]
    assert hram_size == 0x200 and wram_size >= 0x2000
    tail = state[tail_index]
    assert tail == state[tail_index - 1] and 0xA0 <= tail <= 0xAF
    for command in commands:
        state[wram + tail] = command
        tail = (tail + 1) & 0xAF
    state[tail_index] = tail
    native.core.retro_unserialize.argtypes = [c.c_void_p, c.c_size_t]
    native.core.retro_unserialize.restype = c.c_bool
    if not native.core.retro_unserialize(c.create_string_buffer(bytes(state)), size):
        raise RuntimeError("Could not post a sound to the original driver.")


def capture(core, rom, game, command):
    with NativeStartup(core, rom) as native:
        # The file menu has initialized the audio driver. Stop its music and
        # wait for the mixer to settle before isolating the requested effect.
        for tick in range(1, 5240):
            native.tick(*("start",) if tick == 5200 else ())
        enqueue(native, game, 0xF0, 0xF1)
        for _ in range(60):
            native.tick()
        assert max(abs(sample) for sample, in struct.iter_unpack("<h", native.audio)) < 8, "capture is not silent"
        enqueue(native, game, command)
        raw = bytearray()
        for _ in range(60):
            native.tick()
            raw += native.audio

    stereo = list(struct.iter_unpack("<hh", raw))
    active = [index for index, frame in enumerate(stereo) if max(abs(x) for x in frame) >= 8]
    if not active or max(abs(x) for frame in stereo for x in frame) < 128 or active[-1] >= len(stereo) - 128:
        raise ValueError(f"{game}: incomplete audio capture for ${command:02x}.")
    output = BytesIO()
    with wave.open(output, "wb") as file:
        file.setparams((2, 2, 32768, 0, "NONE", "not compressed"))
        file.writeframes(raw[max(0, active[0] - 16) * 4:(active[-1] + 129) * 4])
    return output.getvalue()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=QUEUE_TAIL)
    parser.add_argument("rom", type=Path)
    parser.add_argument("core", type=Path)
    parser.add_argument("assets", type=Path)
    args = parser.parse_args()
    if md5(args.rom.read_bytes(), usedforsecurity=False).hexdigest() != PINS[args.game]:
        raise ValueError("The ROM does not match the pinned build.")
    for name, sound in SOUNDS.items():
        wav = capture(args.core, args.rom, args.game, sound)
        store(args.assets, f"{args.game}-selector-{name}.wav", wav)
        print(f"{args.game}: native selector {name} ${sound:02x}, {len(wav)} bytes")
