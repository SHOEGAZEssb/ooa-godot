"""Extract the original newly-created-file opening, stopping at real input gates."""
import argparse
from hashlib import md5
from pathlib import Path
import struct
import wave
import zlib

from capture_file_menu import INPUT
from capture_startup import ClipCapture
from capture_selector_audio import NativeAudioCapture
from capture_stage_audio import LiveSoundQueue
from prologue_audio import encode as encode_audio
from capture_stage_background import StageBackground
from native_lookup import NativeLookup, PINS
from native_startup import NativeStartup

# First playable coordinates are assertions, not a way to jump ahead in the ROM.
EXPECTED_START = {"ages": (0, 0x8a, 72, 56, 2), "seasons": (0, 0x97, 72, 72, 2)}
GAME_ID = {"ages": 1, "seasons": 2}
# ORPR v1 media keeps 31 additional wait updates for cursor playback.
CAPTURED_WAIT_FRAMES = 31


def write_atomic(path, data):
    temporary = path.with_suffix(path.suffix + ".tmp")
    temporary.write_bytes(data)
    temporary.replace(path)


def location(ram, game):
    group, room, disabled = (0xc2d, 0xc30, 0xc8a) if game == "ages" else (0xc49, 0xc4c, 0xca4)
    return (ram[group], ram[room], ram[0x100d], ram[0x100b], ram[0x1008]), ram[room + 2], ram[disabled]


def text_gate(ram):
    # WRAM bank 7 ($d0c0) is the original textbox interpreter's display state.
    # $05 waits for A/B to scroll, and $0f waits to close an ordinary page.
    # Ignore timed and forced closes; no unmodified story input is sent there.
    return (ram[0xba0] not in (0, 0x80) and ram[0xba1] == 0 and ram[0x70c0] in (5, 15)
            and not ram[0x70c1] & 8 and ram[0x70eb] == 0)


def write_clip(directory, game, base, clip, index):
    visual = directory / f"{base}-{index}.orsv"
    header = struct.pack("<4sBBBBHHI", b"ORSV", 1, GAME_ID[game], index, 2,
                         NativeStartup.WIDTH, NativeStartup.HEIGHT, clip.frames)
    write_atomic(visual, header + clip.compressed + clip.compressor.flush())
    sound = directory / f"{base}-{index}.wav"
    temporary = sound.with_suffix(".wav.tmp")
    with wave.open(str(temporary), "wb") as track:
        track.setnchannels(2)
        track.setsampwidth(2)
        track.setframerate(32768)
        track.writeframes(clip.audio)
    temporary.replace(sound)


def record(game, core, rom, directory, speed, audio_only=False):
    base = f"{game}-prologue-{speed}"
    parts = [ClipCapture()]
    audio = [[]]
    lookup = NativeLookup(game, rom, PINS[game])
    volume_offset = lookup.labels["wMusicVolume"][1] & 0x1fff
    changes = {5530 + n * 24: "left" if speed < 2 else "right" for n in range(abs(speed - 2))}
    with NativeAudioCapture(core, rom) as native:
        # The file begins erased, and name and message speed are entered entirely through the joypad.
        for frame in range(1, 6236):
            key = changes.get(frame, INPUT.get(frame))
            native.tick(*([key] if key else []))
        assert native.read(0xc629) == speed
        queue = LiveSoundQueue(native, game)
        queue.read(native.memory())
        wait = 0
        # Probe physical control as soon as the engine enters normal play. Landing
        # must include the final transition after the prologue, not an earlier
        # cutscene state that happens to dispatch the normal room update.
        for frame in range(6236, 12500):
            before = native.memory()
            prior, _, disabled = location(before, game)
            if (prior == EXPECTED_START[game] and before[0x2ef] == 1 and not disabled & 0x81 and
                    before[0xba0] == 0 and before[0x4ab] == 0):
                handoff = native.screen
                field = None
                if game == "seasons" and speed == 2 and not audio_only:
                    # At handoff the last scanline uses the world tile map.
                    # Compose only that plane; transient OAM is not room art.
                    stage = StageBackground.from_native(native)
                    field = stage.render(stage.scx, stage.scy + 16, 160, 128)
                native.tick("right")
                after, _, _ = location(native.memory(), game)
                assert after[:4] == (*prior[:2], prior[2] + 1, prior[3]), (game, speed, frame, prior, after)
                break
            key = None
            if text_gate(before):
                wait += 1
                if wait == CAPTURED_WAIT_FRAMES + 1:
                    assert parts[-1].frames > 0
                    parts.append(ClipCapture())
                    audio.append([])
                    key = "a"
            else:
                wait = 0
            native.tick(*([key] if key else []))
            assert native.pixel_format == 2
            ram = native.memory()
            audio[-1].append((ram[volume_offset], queue.read(ram)))
            if audio_only:
                parts[-1].frames += 1
            else:
                parts[-1].tick(native.screen, native.audio)
        else:
            raise ValueError(f"{game}: did not reach the first controllable room: {prior}, flags {disabled:02x}, text {before[0xba0]:02x}/{before[0x70c0]:02x}, phase {before[0x2ef]:02x}, palette {before[0x4ab]:02x}, gates {len(parts) - 1}.")
    write_atomic(directory / f"{base}.orpa", encode_audio(game, speed, audio))
    if audio_only:
        print(f"{game}: prologue audio speed {speed + 1}, {[len(part) for part in audio]} updates", flush=True)
        return
    group, room, x, y, facing = prior
    _, variant, _ = location(before, game)
    # First 16 display lines are the native empty-inventory HUD (3 hearts, 000 rupees).
    hud = handoff[:NativeStartup.WIDTH * 16 * 2]
    write_atomic(directory / f"{base}.orpr",
                 struct.pack("<4sBBBBBBBBBB", b"ORPR", 1, GAME_ID[game], speed, len(parts), group, room, x, y,
                             facing, variant) + zlib.compress(hud, 8))
    if game == "seasons" and speed == 2 and not audio_only:
        # Bank 4 room-load rule $0e overlays the caravan before GLOBALFLAG_INTRO_DONE.
        # The wagon uses special VRAM tiles, replacing pixels without replacing
        # the underlying metatile IDs. Its four collision cells change as well.
        cells = (0x55, 0x56, 0x65, 0x66)
        assert not before[0x6cb] & 4 and all(before[0xe00 + cell] == 15 for cell in cells)
        rects = ((40, 0, 40, 24), (80, 80, 32, 32))
        header = struct.pack("<4sBBBBBBBB", b"ORVP", 1, GAME_ID[game], group, room, variant, 0x0a, len(rects), len(cells))
        pixels = bytearray()
        for left, top, width, height in rects:
            header += bytes((left, top, width, height))
            for row in range(top, top + height):
                start = (row * NativeStartup.WIDTH + left) * 2
                pixels.extend(field[start:start + width * 2])
        for cell in cells:
            header += bytes((cell, before[0xe00 + cell]))
        write_atomic(directory / f"{game}-room-vram-{group:02x}{room:02x}-{variant}.orvp",
                     header + zlib.compress(pixels, 8))
    for index, part in enumerate(parts):
        write_clip(directory, game, base, part, index)
    print(f"{game}: speed {speed + 1}, {len(parts) - 1} input gates, "
          f"room {group:02x}{room:02x} variant {variant}: X {x}->{after[2]}, Y {y}, frame {frame}; "
          f"clips {[part.frames for part in parts]}", flush=True)


def capture(game, core, rom, directory, audio_only=False):
    if md5(rom.read_bytes(), usedforsecurity=False).hexdigest() != PINS[game]:
        raise ValueError(f"{game}: ROM does not match the pinned build.")
    directory.mkdir(parents=True, exist_ok=True)
    for speed in range(5):
        record(game, core, rom, directory, speed, audio_only)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--gambatte", type=Path, required=True)
    parser.add_argument("--assets", type=Path, required=True)
    parser.add_argument("--audio-only", action="store_true", help="refresh only the audio command timelines")
    args = parser.parse_args()
    capture(args.game, args.gambatte, args.rom, args.assets, args.audio_only)
