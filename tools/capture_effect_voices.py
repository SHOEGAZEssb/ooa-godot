"""Export the independent native tracks of compound gameplay sound effects."""
import argparse
from pathlib import Path
import struct
import zlib

from capture_music_voices import reconstruction_error, route_voice
from capture_selector_audio import NativeAudioCapture
from capture_world_audio import (EFFECT_CHANNELS, EFFECT_CAPTURE_UPDATES, default_effects, effect_channels, save, scripted_commands)
from native_lookup import NativeLookup, PINS


def record(game, rom, core, cue, observe=()):
    with NativeAudioCapture(core, rom) as native:
        native.warm_up(game)
        native.post(game, cue)
        samples = bytearray()
        occupancy = [[] for _ in observe]
        for _ in range(EFFECT_CAPTURE_UPDATES):
            native.tick()
            samples.extend(native.audio)
            if observe:
                wram = native.memory()
                for track, (channel, _) in zip(occupancy, observe, strict=True):
                    track.append(wram[0x6d + channel])
        return bytes(samples), occupancy


def encode(game_id, command, mix, channels, stems, counts):
    peak, rms = reconstruction_error(mix, stems + [bytes(len(mix))] * (4 - len(channels)))
    if peak > 128 or rms > 4:
        raise ValueError(f"Native effect ${command:02x} voices do not reconstruct the mix (peak {peak}, RMS {rms:.2f}).")
    audible = [index for index, frame in enumerate(struct.iter_unpack("<hh", mix)) if max(abs(x) for x in frame) >= 8]
    if not audible or audible[-1] + 128 >= len(mix) // 4:
        raise ValueError(f"Incomplete capture for native effect ${command:02x}.")
    begin, end = max(0, audible[0] - 16), audible[-1] + 129
    pack = b"ORFX\x01" + bytes((game_id, command, len(channels)))
    for (channel, priority), voice, timeline in zip(channels, stems, counts, strict=True):
        release = timeline.index(0)
        if release == 0 or timeline[:release] != [priority] * release or any(timeline[release:]):
            raise ValueError(f"Unexpected channel ownership in effect ${command:02x}.")
        # The driver services the new command before releasing a channel.
        clip = struct.pack("<4sBBBiiBBB", b"ORAU", 2, game_id, command, -1, end - begin, channel, priority, release + 1)
        clip += zlib.compress(voice[begin * 4:end * 4], 6)
        pack += struct.pack("<I", len(clip)) + clip
    return pack, peak


def build(game, rom, core, directory, cues):
    lookup = NativeLookup(game, rom, PINS[game])
    game_id = 1 if game == "ages" else 2
    directory.mkdir(parents=True, exist_ok=True)
    if not cues:
        cues = sorted(set(default_effects(game)) | {cue for cue in scripted_commands(game, directory) if 0x4c <= cue < 0xf0})
    for cue in cues:
        if not 0x4c <= cue < 0xf0:
            raise ValueError(f"${cue:02x} is not a sound-effect command.")
        channels = effect_channels(lookup, cue)
        identities = {channel for channel, _ in channels}
        if len(identities) < 2 or not identities.issubset(EFFECT_CHANNELS) or len(identities) != len(channels):
            continue
        mix, counts = record(game, rom, core, cue, channels)
        stems = []
        for channel, _ in channels:
            with route_voice(lookup, 1 << EFFECT_CHANNELS.index(channel)) as routed:
                voice, _ = record(game, routed, core, cue)
                stems.append(voice)
        pack, peak = encode(game_id, cue, mix, channels, stems, counts)
        save(directory / f"{game}-effect-{cue:02x}.orfx", pack)
        print(f"{game}: ${cue:02x} has {len(channels)} aligned effects, reconstruction error {peak}", flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("core", type=Path)
    parser.add_argument("directory", type=Path)
    parser.add_argument("cues", nargs="*", type=lambda value: int(value, 16))
    args = parser.parse_args()
    build(args.game, args.rom, args.core, args.directory, args.cues)
