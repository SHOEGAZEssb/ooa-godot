"""Generate private logo, attract movie and title packs from the pinned original ROMs."""
import argparse
from hashlib import md5, sha256
from pathlib import Path
import struct
import wave
import zlib

from capture_music_voices import HARDWARE_VOICES, NoteStarts, encode_voices, reconstruction_error, route_voice
from capture_world_audio import save, state_key
from capture_selector_audio import NativeAudioCapture
from native_lookup import NativeLookup, PINS
from native_startup import NativeStartup

# First intro update, first title update, first reset after the title attract timer.
BOUNDARIES = {
    "ages": (255, 4767, 7210),
    "seasons": (255, 4776, 7220),
}


class ClipCapture:
    def __init__(self):
        self.prior = None
        self.frames = 0
        self.video_hash = sha256()
        self.audio = bytearray()
        self.compressor = zlib.compressobj(5)
        self.compressed = bytearray()

    def tick(self, screen, pcm):
        self.frames += 1
        self.video_hash.update(screen)
        self.audio.extend(pcm)
        encoded = b"\0" if self.prior == screen else b"\1" + screen
        self.compressed.extend(self.compressor.compress(encoded))
        self.prior = screen

    def write(self, directory, game, index, *, repeat_logo=False):
        name = f"{game}-startup-{'repeat-logo' if repeat_logo else index}"
        visual = directory / f"{name}.orsv"
        temp = visual.with_suffix(".tmp")
        header = struct.pack("<4sBBBBHHI", b"ORSV", 1, 1 if game == "ages" else 2, index, 2,
                             NativeStartup.WIDTH, NativeStartup.HEIGHT, self.frames)
        temp.write_bytes(header + self.compressed + self.compressor.flush())
        temp.replace(visual)
        sound = directory / f"{name}.wav"
        temp = sound.with_suffix(".tmp")
        with wave.open(str(temp), "wb") as track:
            track.setnchannels(2)
            track.setsampwidth(2)
            track.setframerate(32768)
            track.writeframes(self.audio)
        temp.replace(sound)
        print(f"{name}: {self.frames} frames, {len(self.audio) // 4} stereo samples, video sha256={self.video_hash.hexdigest()}")


TITLE_AUTO_FADE_UPDATES = 32
TITLE_AUDIO_TAIL_UPDATES = 8


def title_audio(core, rom, game, notes=None):
    _, title, reset = BOUNDARIES[game]
    fade = reset - TITLE_AUTO_FADE_UPDATES
    pcm = bytearray()
    prefix_bytes = None
    with NativeAudioCapture(core, rom) as native:
        for tick in range(1, reset + TITLE_AUDIO_TAIL_UPDATES):
            if tick == fade - 1:
                # The stock title will fade automatically. Delay only the
                # capture's idle timer so a late Start has unfaded score data.
                ram = native.audio_ram[0xc000]
                if (ram[0xbb3], ram[0xbb4], ram[0x2e7]) != (2, 0, 1):
                    raise ValueError(f"{game}: unexpected native title timer state.")
                ram[0xbb3] = 64
            if tick == fade:
                prefix_bytes = len(pcm)
            native.tick()
            if tick < title:
                continue
            if notes is not None and native.read(0xc2e7) == 1:
                notes.observe(native, len(pcm) // 4, state_key(native))
            pcm.extend(native.audio)
    return bytes(pcm), prefix_bytes


def capture_title_voices(core, rom, game, original, directory):
    lookup = NativeLookup(game, rom, PINS[game])
    reference, prefix = title_audio(core, rom, game)
    if not 0 < prefix < len(original) < len(reference) or reference[:prefix] != original[:prefix]:
        raise ValueError(f"{game}: title score with tail does not match the unaffected original.")
    notes = NoteStarts(lookup)
    observed, observed_prefix = title_audio(core, rom, game, notes)
    if len(observed) != len(reference) or observed_prefix != prefix:
        raise ValueError(f"{game}: title note trace lost its native alignment.")
    voices = []
    for mask in HARDWARE_VOICES:
        with route_voice(lookup, mask) as routed:
            isolated, isolated_prefix = title_audio(core, routed, game)
            if isolated_prefix != prefix:
                raise ValueError(f"{game}: title voice lost its native alignment.")
            voices.append(isolated)
    peak, rms = reconstruction_error(reference, voices)
    if peak > 8 or rms > 2:
        raise ValueError(f"{game}: title voices differ from the original mix (peak {peak}, RMS {rms:.2f}).")
    game_id = 1 if game == "ages" else 2
    save(directory / f"{game}-title.orav", encode_voices(game_id, 1, -1, len(reference) // 4, voices, notes.positions))
    print(f"{game}: separated original title score, reconstruction peak {peak}, RMS {rms:.2f}.")


def capture_repeat_logo(game, core, rom, directory):
    """The warm attract restart omits the cold-boot initialization frames."""
    if md5(rom.read_bytes(), usedforsecurity=False).hexdigest() != PINS[game]:
        raise ValueError(f"{game}: ROM does not match the pinned build.")
    reset = BOUNDARIES[game][-1]
    clip = ClipCapture()
    with NativeStartup(core, rom) as original:
        for tick in range(1, reset + 256):
            original.tick()
            stage = original.read(0xc2e6)
            if tick < reset:
                continue
            if tick == reset and stage != 4:
                raise ValueError(f"{game}: missing native attract reset.")
            if stage == 2:
                break
            clip.tick(original.screen, original.audio)
    if clip.frames != 250:
        raise ValueError(f"{game}: expected 250 native warm logo updates, got {clip.frames}.")
    directory.mkdir(parents=True, exist_ok=True)
    clip.write(directory, game, 0, repeat_logo=True)


def capture(game, core, rom, directory):
    if md5(rom.read_bytes(), usedforsecurity=False).hexdigest() != PINS[game]:
        raise ValueError(f"{game}: ROM does not match the pinned build.")
    intro, title, reset = BOUNDARIES[game]
    clips = [ClipCapture() for _ in range(3)]
    with NativeStartup(core, rom) as original:
        for tick in range(1, reset + 1):
            original.tick()
            assert original.pixel_format == 2, "Build Gambatte with RGB565 support."
            if tick in (8, intro, title, reset):
                stage = {8: 1, intro: 2, title: 3, reset: 4}[tick]
                assert original.read(0xc2e6) == stage, (game, tick, stage)
            if tick == reset:
                break
            clips[0 if tick < intro else 1 if tick < title else 2].tick(original.screen, original.audio)

    # Prove the authentic Start gate on both sides of the logo/cinematic boundary.
    with NativeStartup(core, rom) as original:
        for tick in range(1, 601):
            original.tick(*("start",) if tick in (100, 600) else ())
            if tick == 100:
                assert original.read(0xc2e6) == 1, (game, "logo must not be skipped")
    # Rendering and input can fall on opposite sides of a menu update. Confirm
    # the subsequent native dispatch sees the cinematic Start and reaches title.
        for _ in range(4):
            if original.read(0xc2e6) == 3:
                break
            original.tick()
        assert original.read(0xc2e6) == 3, (game, "Start skips cinematic to title")

    directory.mkdir(parents=True, exist_ok=True)
    for index, clip in enumerate(clips):
        clip.write(directory, game, index)
    capture_title_voices(core, rom, game, clips[2].audio, directory)
    capture_repeat_logo(game, core, rom, directory)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--gambatte", type=Path, required=True)
    parser.add_argument("--assets", type=Path, required=True)
    parser.add_argument("--repeat-logo-only", action="store_true", help="Refresh only the logo after the title times out.")
    args = parser.parse_args()
    (capture_repeat_logo if args.repeat_logo_only else capture)(args.game, args.gambatte, args.rom, args.assets)
