"""Export synchronized stereo voices from the pinned game and a stock Gambatte core."""

import argparse
from array import array
from contextlib import contextmanager
from math import sqrt
from pathlib import Path
import struct
import sys
import tempfile
import zlib

from capture_selector_audio import enqueue
from capture_world_audio import CHANNELS, capture_song, gameplay_music_commands, rooms, save, silent_checkpoint, scripted_commands
from native_lookup import NativeLookup, PINS
from native_startup import NativeStartup

HARDWARE_VOICES = (1, 2, 4, 8)


class NoteStarts:
    """Track where a native score advances to a new note on each voice."""

    def __init__(self, lookup):
        self.rom = lookup.rom
        self.previous = [None] * 4
        self.positions = [[] for _ in range(4)]

    def observe(self, native, sample, state):
        ram = native.memory()
        for voice, slot in enumerate(CHANNELS):
            bank = state[voice]
            cursor, = struct.unpack_from("<H", state, 4 + voice * 2)
            previous = self.previous[voice]
            self.previous[voice] = (bank, cursor)
            if previous == self.previous[voice] or ram[0x6d + slot] == 0:
                continue
            # A newly allocated channel can point at the first ROM bank byte
            # before its first timed command has been consumed.
            if previous is None and cursor == 0x4000:
                continue
            # The address is immediately after the timed command and its
            # duration. Raw-frequency mode consumes one extra pitch byte.
            raw_pitch = slot < 6 and ram[0x39 + slot] != 0
            address = cursor - 2 - raw_pitch
            offset = (bank - 1) * 0x4000 + address
            if not (0x4000 <= address < 0x8000 and 0 <= offset < len(self.rom)):
                raise ValueError("The native music channel cursor left its score bank.")
            opcode = self.rom[offset]
            if opcode < 0xd0 and (raw_pitch or opcode not in (0x60, 0x61)):
                self.positions[voice].append(sample)


@contextmanager
def route_voice(lookup, mask):
    """Set the original mixer's pan register on a disposable capture-only ROM."""
    bank, address = lookup.labels["initSound"]
    start = (bank - 1) * 0x4000 + address
    expected = b"\x3e\xff\xe0\x25"
    routine = lookup.rom[start:start + 64]
    if bank == 0 or not 0x4000 <= address < 0x7fc0 or routine.count(expected) != 1:
        raise ValueError("The pinned sound initializer has no unique mixer routing write.")
    offset = start + routine.index(expected) + 1
    with tempfile.TemporaryDirectory() as working:
        path = Path(working) / f"{lookup.name}.gbc"
        path.write_bytes(lookup.rom[:offset] + bytes((mask | mask << 4,)) + lookup.rom[offset + 1:])
        yield path


def original_take(core, rom, game, cue, notes):
    with NativeStartup(core, rom) as native:
        silent_checkpoint(native, game)
        enqueue(native, game, cue)
        return capture_song(native, cue, observe=notes.observe)


def isolated_take(core, rom, game, cue, end):
    with NativeStartup(core, rom) as native:
        silent_checkpoint(native, game)
        enqueue(native, game, cue)
        samples = bytearray()
        while len(samples) < end * 4:
            native.tick()
            samples.extend(native.audio)
    return bytes(samples[:end * 4])


def reconstruction_error(mix, voices):
    decoded = []
    for pcm in (mix, *voices):
        samples = array("h")
        samples.frombytes(pcm)
        if sys.byteorder != "little":
            samples.byteswap()
        decoded.append(samples)
    # Resamplers round individual voices separately. A difference of a few
    # signed sample units is expected; a missing or misaligned voice is not.
    peak, squares = 0, 0
    for combined, a, b, c, d in zip(*decoded, strict=True):
        error = abs(combined - (a + b + c + d))
        peak = max(peak, error)
        squares += error * error
    return peak, sqrt(squares / len(decoded[0]))


def encode_voices(game_id, cue, start, end, voices, note_positions):
    pack = struct.pack("<4sBBBii", b"ORAV", 1, game_id, cue, start, end)
    for voice, starts in zip(voices, note_positions, strict=True):
        starts = [sample for sample in starts if sample < end]
        pack += struct.pack("<H", len(starts)) + struct.pack(f"<{len(starts)}I", *starts)
        compressed = zlib.compress(voice, 6)
        pack += struct.pack("<I", len(compressed)) + compressed
    return pack


def build(game, rom, core, directory, cues):
    lookup = NativeLookup(game, rom, PINS[game])
    game_id = 1 if game == "ages" else 2
    directory.mkdir(parents=True, exist_ok=True)
    all_songs = not cues
    if all_songs:
        cues = gameplay_music_commands(game, rooms(game, rom), scripted_commands(game, directory))
    for cue in cues:
        if not 0 < cue < 0x4c:
            raise ValueError(f"${cue:02x} is not a music command.")
        note_starts = NoteStarts(lookup)
        start, end, mixed = original_take(core, rom, game, cue, note_starts)
        voices = []
        for mask in HARDWARE_VOICES:
            with route_voice(lookup, mask) as routed:
                voices.append(isolated_take(core, routed, game, cue, end))
        peak, rms = reconstruction_error(mixed, voices)
        if peak > 128 or rms > 4:
            detail = f"{game} ${cue:02x}: separated voices differ from the original mix (peak {peak}, RMS {rms:.2f})."
            if not all_songs:
                raise ValueError(detail)
            print(f"{detail} Keeping this song on its combined recording.", flush=True)
            continue
        pack = encode_voices(game_id, cue, start, end, voices, note_starts.positions)
        save(directory / f"{game}-music-{cue:02x}.orav", pack)
        print(f"{game}: ${cue:02x} aligned native voices at {start}:{end}, peak error {peak}, RMS {rms:.2f}", flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("core", type=Path)
    parser.add_argument("directory", type=Path)
    parser.add_argument("cues", nargs="*", type=lambda value: int(value, 16),
                        help="Hex music commands; omit for all imported gameplay music.")
    args = parser.parse_args()
    build(args.game, args.rom, args.core, args.directory, args.cues)
