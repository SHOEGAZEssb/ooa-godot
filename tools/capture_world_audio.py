"""Generate gameplay sound assets from numeric native driver commands, not room scripts."""

import argparse
import ctypes as c
from hashlib import md5
from pathlib import Path
import struct
import zlib

from capture_selector_audio import NativeAudioCapture, enqueue
from native_lookup import NativeLookup, PINS
from native_startup import NativeStartup
from prologue_audio import cue_ids as prologue_cue_ids

CHANNELS = (0, 1, 4, 6)
EFFECT_CHANNELS = (2, 3, 5, 7)
EFFECT_CAPTURE_UPDATES = 240
MIN_LOOP = 90
CONFIRM_LOOP = 120
DEFAULT_SOUNDS = (0x4c, 0x4d, 0x4e, 0x4f, 0x50, 0x51, 0x52, 0x53, 0x55, 0x56, 0x5b, 0x61, 0x66,
                  0x6b, 0x6c, 0x6f, 0x71, 0x72, 0x73, 0x74, 0x84, 0x87, 0x88, 0x89, 0x9c, 0xa3, 0xb2, 0xd2, 0xd3)


def default_effects(game):
    opening = (0x70, 0x98) if game == "seasons" else (0x67, 0x6a, 0x75, 0x78, 0x8d, 0x95, 0xab, 0xb8)
    return (*DEFAULT_SOUNDS, *opening)


def save(path, data):
    temporary = path.with_suffix(".tmp")
    temporary.write_bytes(data)
    temporary.replace(path)


def rooms(game, rom):
    native = NativeLookup(game, rom, PINS[game])
    bank, table = native.labels["musicAssignmentGroupTable"]
    offset = lambda address: bank * 0x4000 + address - 0x4000
    pointers = struct.unpack_from("<8H", native.rom, offset(table))
    for pointer in pointers:
        assert 0x4000 <= pointer <= 0x7f00
    result = b"".join(native.rom[offset(pointer):offset(pointer) + 256] for pointer in pointers)
    assert len(result) == 2048 and result and max(result) < 0x4c
    return result


def silent_checkpoint(native, game):
    for tick in range(1, 5240):
        native.tick(*("start",) if tick == 5200 else ())
    enqueue(native, game, 0xf0, 0xf1)
    for _ in range(60):
        native.tick()
    assert max(abs(value) for value, in struct.iter_unpack("<h", native.audio)) < 8
    state = c.create_string_buffer(native.core.retro_serialize_size())
    if not native.core.retro_serialize(state, len(state)):
        raise RuntimeError("Could not checkpoint the idle native audio driver.")
    return state


def state_key(native):
    h = native.state_sections("hram")["hram"]
    r = native.memory()
    return (bytes(h[0x1da + channel] for channel in CHANNELS) +
            bytes(h[0x1e2 + channel * 2 + byte] for channel in CHANNELS for byte in (0, 1)) +
            bytes(r[offset + channel] for offset in (0x6d, 0x75, 0x7d) for channel in CHANNELS))


def capture_song(native, command, observe=None):
    raw = bytearray()
    states, samples, previous = [], [], {}
    for tick in range(11000):
        begin = len(raw) // 4
        native.tick()
        samples.append(len(raw) // 4)
        raw.extend(native.audio)
        state = state_key(native)
        states.append(state)
        if observe is not None:
            observe(native, begin, state)
        if tick < CONFIRM_LOOP:
            continue
        end = tick - CONFIRM_LOOP + 1
        visits = previous.setdefault(states[end], [])
        for start in visits:
            if end - start >= MIN_LOOP and states[start:start + CONFIRM_LOOP] == states[end:end + CONFIRM_LOOP]:
                captured = bytes(raw[:samples[end] * 4])
                if max(abs(value) for value, in struct.iter_unpack("<h", captured)) < 128:
                    raise RuntimeError(f"Native music command ${command:02x} emitted no music.")
                return samples[start], samples[end], captured
        visits.append(end)
    raise RuntimeError(f"Native score did not repeat for song ${command:02x}.")


def effect_channels(lookup, command):
    bank, table = lookup.labels["soundPointers"]
    base = (bank - 1) * 0x4000
    pointer, = struct.unpack_from("<H", lookup.rom, base + table + command * 3 + 1)
    if not 0x4000 <= pointer <= 0x7ffc:
        raise ValueError(f"Native sound ${command:02x} points outside the sound table bank.")
    address = base + pointer
    channels = []
    for _ in range(9):
        tag = lookup.rom[address]
        if tag == 0xff:
            return channels
        channels.append((tag & 15, (tag >> 4) + 1))
        address += 3
    raise ValueError(f"Native sound ${command:02x} has no channel table terminator.")


def effect_voice(lookup, command):
    channels = effect_channels(lookup, command)
    # Compound commands store channel ownership in the separate ORFX pack.
    # The mixed fallback can only claim a voice when there is exactly one.
    if len(channels) == 1 and channels[0][0] in EFFECT_CHANNELS:
        return channels[0]
    return None


def capture_effect(native, command, voice):
    raw = bytearray()
    occupied = []
    for _ in range(EFFECT_CAPTURE_UPDATES):
        native.tick()
        raw.extend(native.audio)
        if voice is not None:
            occupied.append(native.memory()[0x6d + voice[0]])
    active = [index for index, frame in enumerate(struct.iter_unpack("<hh", raw)) if max(abs(value) for value in frame) >= 8]
    if not active or active[-1] + 128 >= len(raw) // 4:
        raise RuntimeError(f"Native sound ${command:02x} was silent or did not finish.")
    pcm = bytes(raw[max(0, active[0] - 16) * 4:(active[-1] + 129) * 4])
    if voice is None:
        return len(pcm) // 4, pcm, b""
    channel, priority = voice
    release = occupied.index(0)
    if release == 0 or occupied[:release] != [priority] * release or any(occupied[release:]):
        raise RuntimeError(f"Unexpected native voice ownership for sound ${command:02x}.")
    # The queue is consumed before the channel can release on that update.
    return len(pcm) // 4, pcm, bytes((channel, priority, release + 1))


def scripted_commands(game, directory):
    """Include commands used in imported dialogue and the prologue."""
    result = prologue_cue_ids(game, directory)
    for path in directory.glob(f"{game}-*.ordg"):
        pack = path.read_bytes()
        if pack[:4] != b"ORDG" or pack[4] not in (2, 3):
            continue
        ticks, images = struct.unpack_from("<HH", pack, 10)
        named = pack[4] == 3
        data = zlib.decompress(pack[15 if named else 14:])
        offset = ticks * 5 + images * 144 * 40 * 3
        if named:
            for _ in range(images):
                offset += 1 + data[offset] * 6
        marker = data[offset:offset+4]
        if marker not in (b"ORDA", b"ORDM"):
            continue
        offset += 4
        variants = 1 << pack[14] if marker == b"ORDM" else 1
        for _ in range(ticks * variants):
            end = offset + 1 + data[offset]
            result.update(data[offset+1:end])
            offset = end
        input_marker = data[offset:offset+4]
        if input_marker in (b"ORDK", b"ORDN"):
            input_variants = variants if input_marker == b"ORDN" else 1
            if input_marker == b"ORDN" and marker != b"ORDM":
                raise ValueError(f"{path.name}: named textbox inputs require named audio.")
            entries, = struct.unpack_from("<H", data, offset + 4)
            offset += 6
            for _ in range(entries):
                _, _, updates = struct.unpack_from("<HHH", data, offset)
                offset += 6
                for _ in range(updates):
                    offset += 2  # shared image index
                    for _ in range(input_variants):
                        count = data[offset]
                        result.update(data[offset+1:offset+1+count])
                        offset += 1 + count
        if offset != len(data):
            raise ValueError(f"{path.name}: incomplete textbox audio capture.")
    return result


def gameplay_music_commands(game, table, text_cues):
    opening = {8, 0x0f, 0x1d, 0x1f, 0x2f} if game == "ages" else {8, 0x1c, 0x1f, 0x21}
    return sorted((set(table) | opening | {cue for cue in text_cues if cue < 0x4c}) - {0})


def build(game, rom, core, directory, songs, effects):
    if md5(rom.read_bytes(), usedforsecurity=False).hexdigest() != PINS[game]:
        raise ValueError("The ROM does not match the pinned build.")
    game_id = 1 if game == "ages" else 2
    table = rooms(game, rom)
    save(directory / f"{game}-room-music.ormu", b"ORMU\x01" + bytes((game_id,)) + table)
    if songs is None:
        cues = scripted_commands(game, directory)
        songs = gameplay_music_commands(game, table, cues)
        effects = set(effects) | {cue for cue in cues if 0x4c <= cue < 0xf0}
    lookup = NativeLookup(game, rom, PINS[game])
    def write_clip(command, loop, frames, pcm, voice=b""):
        pack = struct.pack("<4sBBBii", b"ORAU", 2 if voice else 1, game_id, command, loop, frames) + voice
        save(directory / f"{game}-sound-{command:02x}.orau", pack + zlib.compress(pcm, 6))
        print(f"{game}: ${command:02x} {frames} samples, loop {loop}", flush=True)

    if songs:
        with NativeStartup(core, rom) as native:
            checkpoint = silent_checkpoint(native, game)
            for command in sorted(set(songs)):
                if not native.core.retro_unserialize(checkpoint, len(checkpoint)):
                    raise RuntimeError("Could not reset the idle audio driver.")
                enqueue(native, game, command)
                write_clip(command, *capture_song(native, command))

    for command in sorted(set(effects)):
        # Fresh native mixer state and no savestate reload: otherwise a fake
        # click from the resampler reset is captured at the start of the clip.
        with NativeAudioCapture(core, rom) as native:
            native.warm_up(game)
            native.post(game, command)
            write_clip(command, -1, *capture_effect(native, command, effect_voice(lookup, command)))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("core", type=Path)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--songs", nargs="*", type=lambda value: int(value, 16))
    parser.add_argument("--effects", nargs="*", type=lambda value: int(value, 16))
    args = parser.parse_args()
    args.directory.mkdir(parents=True, exist_ok=True)
    effects = default_effects(args.game) if args.effects is None else args.effects
    build(args.game, args.rom, args.core, args.directory, args.songs, effects)
