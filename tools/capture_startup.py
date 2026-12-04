"""Generate private logo, attract movie and title packs from the pinned original ROMs."""
import argparse
from hashlib import md5, sha256
from pathlib import Path
import struct
import wave
import zlib

from native_lookup import PINS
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

    def write(self, directory, game, index):
        name = f"{game}-startup-{index}"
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


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--gambatte", type=Path, required=True)
    parser.add_argument("--assets", type=Path, required=True)
    args = parser.parse_args()
    capture(args.game, args.gambatte, args.rom, args.assets)
