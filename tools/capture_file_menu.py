"""Measure native file creation and capture source menu art for the shared frontend."""
import argparse
from hashlib import md5
from pathlib import Path
import struct
import zlib

from capture_music_voices import HARDWARE_VOICES, NoteStarts, encode_voices, reconstruction_error, route_voice
from capture_world_audio import save, state_key
from native_lookup import NativeLookup, PINS
from native_startup import NativeStartup

# First naturally reachable title after the full intro. All controls are physical
# joypad presses; there are no WRAM patches, including for the test save.
INPUT = {5200: "start", 5300: "a", 5350: "a", 5380: "a", 5400: "start", 5420: "a",
         5500: "a", 6200: "a"}
CAPTURES = {5280: "files", 5330: "new", 5370: "name", 5390: "name-one", 5460: "filled", 5550: "speed"}
MENU = 0xcbb3
SUBSTATE = 0xcbb4
CURSOR = 0xcbbc
PORTRAIT_CLOCK = 0xcbb6
OUTPUT = 0xcbbe


# All four channels in audio/common/mus/fileSelect.s repeat every 448
# music updates after the intro. Clip at a matching pair of live engine
# states, not by guessing a loop from PCM amplitude.
MUSIC_START = 5238
MUSIC_LOOP = 5710
MUSIC_PERIOD = 448
MUSIC_CHANNELS = (0, 1, 4, 6)


def record_music(core, rom, notes=None):
    def music_state(ram):
        return tuple(ram[base + channel]
                     for base in (0x6d, 0x75, 0x7d) for channel in MUSIC_CHANNELS)

    audio = bytearray()
    states = {}
    loop_sample = None
    with NativeStartup(core, rom) as native:
        for tick in range(1, MUSIC_LOOP + 2 * MUSIC_PERIOD):
            native.tick(*("start",) if tick == 5200 else ())
            if MUSIC_LOOP <= tick:
                ram = native.memory()
                assert ram[MENU - 0xc000] == 1 and ram[SUBSTATE - 0xc000] == 1
                states[tick] = music_state(ram)
            if tick == MUSIC_LOOP:
                loop_sample = len(audio) // 4
            if MUSIC_START <= tick < MUSIC_LOOP + MUSIC_PERIOD:
                if notes is not None:
                    notes.observe(native, len(audio) // 4, state_key(native))
                audio.extend(native.audio)

    assert all(states[tick] == states[tick + MUSIC_PERIOD] for tick in range(MUSIC_LOOP, MUSIC_LOOP + MUSIC_PERIOD))
    assert loop_sample and 240000 < len(audio) // 4 - loop_sample < 252000
    return loop_sample, bytes(audio)


def capture_music(core, rom, game, assets):
    lookup = NativeLookup(game, rom, PINS[game])
    notes = NoteStarts(lookup)
    loop_sample, audio = record_music(core, rom)
    end = len(audio) // 4
    # Reading driver snapshots can change the emulator's resampling slightly.
    # Trace note boundaries separately from every PCM recording.
    observed_start, observed = record_music(core, rom, notes)
    if observed_start != loop_sample or len(observed) != len(audio):
        raise ValueError(f"{game}: file menu note trace lost its native alignment.")
    game_id = 1 if game == "ages" else 2
    voices = []
    for mask in HARDWARE_VOICES:
        with route_voice(lookup, mask) as routed:
            start, pcm = record_music(core, routed)
            if start != loop_sample or len(pcm) != len(audio):
                raise ValueError(f"{game}: file menu voice lost its native alignment.")
            voices.append(pcm)
    peak, rms = reconstruction_error(audio, voices)
    if peak > 128 or rms > 4:
        raise ValueError(f"{game}: file menu voices differ from the original mix (peak {peak}, RMS {rms:.2f}).")
    header = struct.pack("<4sBBII", b"ORMS", 1, game_id, loop_sample, end)
    save(assets / f"{game}-file-menu.orms", header + zlib.compress(audio, 6))
    save(assets / f"{game}-file-menu.orav", encode_voices(game_id, 0x11, loop_sample, end, voices, notes.positions))
    print(f"{game}: file select music repeats after {MUSIC_PERIOD} validated updates "
          f"(PCM samples {loop_sample}–{end}; reconstruction peak {peak}, RMS {rms:.2f})")


def verify_copy_acorn(quit_cursor, first_cursor, confirm_cursor):
    """Match the native Copy button using the sprite mask visible on two backgrounds."""
    def pixel(frame, x, y):
        index = 2 * (y * NativeStartup.WIDTH + x)
        return frame[index:index + 2]

    for y in range(16):
        for x in range(8):
            sprite = pixel(first_cursor, 8 + x, 52 + y)
            visible_on_black = sprite != pixel(quit_cursor, 8 + x, 52 + y)
            wood = pixel(quit_cursor, 34 + x, 122 + y)
            visible_on_wood = wood != pixel(first_cursor, 34 + x, 122 + y)
            expected = wood if visible_on_wood else sprite if visible_on_black else pixel(first_cursor, 90 + x, 122 + y)
            actual = pixel(confirm_cursor, 90 + x, 122 + y)
            assert actual == expected, (x, y, "Native Copy acorn pixels differ")


def capture_copy(core, rom, game):
    """Measure Copy's three stages and sample its native empty menu and cursor."""
    slots = (0x10, 0x560, 0xAB0, 0x1000, 0x1550, 0x1AA0)
    size = 0x550

    def button(native, name):
        native.tick(name)
        native.tick(name)
        for _ in range(22):
            native.tick()

    def expect(native, mode, stage, cursor, lower=None):
        state = native.memory()
        actual = state[0xBB3], state[0xBB4], state[0xBBC]
        assert actual == (mode, stage, cursor), (game, "Copy menu", actual, (mode, stage, cursor))
        if lower is not None:
            assert state[0xBBD] == lower, (game, "Copy action", state[0xBBD], lower)

    def open_copy(native):
        button(native, "up")
        expect(native, 1, 1, 3, 0)
        button(native, "a")
        expect(native, 3, 1, 3)
        button(native, "down")
        expect(native, 3, 1, 0)

    with NativeStartup(core, rom) as native:
        for tick in range(1, 5470):
            native.tick(*("start",) if tick == 5200 else ())
        button(native, "up")
        button(native, "a")
        expect(native, 3, 1, 3)
        quit_cursor = native.screen
        button(native, "down")
        expect(native, 3, 1, 0)
        first_cursor = native.screen
        empty = native.memory(0)
        button(native, "a")
        expect(native, 3, 1, 0)
        assert native.memory(0) == empty, "Copy must reject an empty source"

    with NativeStartup(core, rom) as native:
        for tick in range(1, 5470):
            native.tick(*([INPUT[tick]] if tick in INPUT else ()))
        # Create a second, differently named file to prove explicit overwrite.
        for key in ("down", "a", "a", "right", "a", "start", "a"):
            button(native, key)
        expect(native, 1, 1, 0)
        before = native.memory(0)
        name_offset = 0xc602 - 0xc5b0  # wLinkName - wFileStart
        assert before[slots[0] + name_offset] == ord("A") and before[slots[1] + name_offset] == ord("B")
        open_copy(native)
        button(native, "a")
        expect(native, 3, 2, 1)
        button(native, "up")
        expect(native, 3, 2, 3)  # wrap past source
        button(native, "a")
        expect(native, 3, 1, 0)
        button(native, "a")
        expect(native, 3, 2, 1)
        button(native, "a")
        expect(native, 3, 3, 1, 0)
        button(native, "b")
        expect(native, 3, 2, 1)
        button(native, "a")
        expect(native, 3, 3, 1, 0)
        button(native, "a")
        expect(native, 1, 1, 0)
        assert native.memory(0) == before, "Quitting Copy must leave both saves untouched"

        open_copy(native)
        button(native, "a")
        button(native, "a")
        expect(native, 3, 3, 1, 0)
        button(native, "right")
        expect(native, 3, 3, 1, 1)
        verify_copy_acorn(quit_cursor, first_cursor, native.screen)
        button(native, "a")
        expect(native, 1, 1, 0)
        expected = bytearray(before)
        expected[slots[1]:slots[1] + size] = before[slots[0]:slots[0] + size]
        expected[slots[4]:slots[4] + size] = before[slots[3]:slots[3] + size]
        assert native.memory(0) == bytes(expected), "Only the confirmed target and backup may change"
    print(f"{game}: native Copy rejects a blank source, skips the source slot, cancels cleanly and copies both target blocks")
    return quit_cursor, first_cursor


def capture_erase(core, rom, game):
    """Sample Erase art and verify the original confirmation, countdown, and storage."""
    def tap(native, *keys):
        for key in keys:
            native.tick(key)
            native.tick(key)
            for _ in range(22):
                native.tick()

    def state(native):
        r = native.memory()
        return r[0xBB3], r[0xBB4], r[0xBBC], r[0xBBD]

    def enter(native):
        tap(native, "up", "right", "a")
        assert state(native)[:3] == (4, 1, 3)

    with NativeStartup(core, rom) as native:
        for tick in range(1, 5470):
            native.tick(*("start",) if tick == 5200 else ())
        enter(native)
        quit_cursor = native.screen
        tap(native, "down")
        assert state(native)[:3] == (4, 1, 0)
        empty_cursor = native.screen

    with NativeStartup(core, rom) as native:
        for tick in range(1, 5470):
            native.tick(*([INPUT[tick]] if tick in INPUT else ()))
        # Retain another real file to verify that Erase is isolated to its chosen slot.
        tap(native, "down", "a", "a", "right", "a", "start", "a")
        assert state(native)[:3] == (1, 1, 0)
        before = native.memory(0)
        assert before[0x10 + 0x52] == ord("A") and before[0x560 + 0x52] == ord("B")
        enter(native)
        tap(native, "down")
        occupied = native.screen
        tap(native, "a")
        assert state(native) == (4, 2, 0, 0)
        tap(native, "b")
        assert state(native)[:3] == (4, 1, 0)
        tap(native, "a", "a")
        assert state(native)[:3] == (1, 1, 0)
        assert native.memory(0) == before

        enter(native)
        tap(native, "down", "a", "right")
        assert state(native) == (4, 2, 0, 1)
        native.tick("a")
        assert state(native)[:3] == (4, 3, 0)
        start = native.memory()[0xBB6]
        frames = {}
        for _ in range(120):
            ram = native.memory()
            if ram[0xBB3] != 4:
                break
            frames[ram[0x4782]] = native.screen
            assert native.memory(0) == before, "the native file was erased during the heart countdown"
            native.tick()
        else:
            raise ValueError(f"{game}: the native erase countdown did not finish")
        assert (native.memory()[0xBB6] - start) & 255 == 26
        assert set(frames) == set(range(13))
        expected = bytearray(before)
        for offset in (0x10, 0x1000):
            expected[offset:offset + 0x550] = bytes(0x550)
        assert native.memory(0) == expected, "native erase must clear only the confirmed file and backup"

    # Capture the five native fill levels from the rightmost heart, independent
    # of the name, cursor, character animation and other UI elements.
    hearts = bytearray(NativeStartup.WIDTH * NativeStartup.HEIGHT * 2)
    for count in range(5):
        original = frames[8 + count]
        for row in range(8):
            src = ((80 + row) * NativeStartup.WIDTH + 96) * 2
            dst = (row * NativeStartup.WIDTH + count * 8) * 2
            hearts[dst:dst + 16] = original[src:src + 16]
    print(f"{game}: native Erase preserves all slots until explicit confirmation and a 26-update countdown")
    return quit_cursor, empty_cursor, occupied, hearts


def verify_launch_palette(baseline, frame, age):
    """The native menu adds one five-bit color level each update, then holds white."""
    offset = max(0, min(age - 2, 31))
    for index, ((source,), (actual,)) in enumerate(zip(struct.iter_unpack("<H", baseline),
                                                       struct.iter_unpack("<H", frame))):
        y, x = divmod(index, NativeStartup.WIDTH)
        if 62 <= y < 78 and 81 <= x < 95:
            # The save portrait can animate independently while the palette fades.
            continue
        red = min(31, (source >> 11) + offset)
        green = min(31, ((source >> 6) & 31) + offset)
        blue = min(31, (source & 31) + offset)
        expected = (red << 11) | (green << 6) | blue
        assert actual == expected, ("native launch palette", age, x, y, actual, expected)


def portrait_pixels(frame):
    # The unlinked file's sprite pieces occupy native (80, 62) to (95, 77).
    stride = NativeStartup.WIDTH * 2
    return b"".join(frame[row * stride + 80 * 2:row * stride + 96 * 2] for row in range(62, 78))


def capture(core, rom, game, assets):
    if md5(rom.read_bytes(), usedforsecurity=False).hexdigest() != PINS[game]:
        raise ValueError(f"{game}: ROM does not match the pinned build.")
    pictures = {}
    portraits = {}
    launch_start = None
    with NativeStartup(core, rom) as native:
        for tick in range(1, 6237):
            native.tick(*([INPUT[tick]] if tick in INPUT else []))
            if 5437 <= tick <= 5498:
                # The framebuffer shows the preceding OAM publication.
                phase = ((native.read(PORTRAIT_CLOCK) - 1) & 16) >> 4
                portrait = portrait_pixels(native.screen)
                assert portraits.setdefault(phase, portrait) == portrait, (game, tick, "portrait phase")
            if tick == 6202:
                launch_start = native.screen
            if 6203 <= tick <= 6236 and launch_start is not None:
                verify_launch_palette(launch_start, native.screen, tick - 6200)
            if tick in CAPTURES:
                assert native.pixel_format == 2
                pictures[CAPTURES[tick]] = native.screen
            if tick in (5248, 5304, 5356, 5434, 5500, 6200):
                expected = {5248: (1, 1), 5304: (5, 1), 5356: (2, 1), 5434: (1, 1),
                            5500: (1, 2), 6200: (1, 3)}[tick]
                actual = native.read(MENU), native.read(SUBSTATE)
                assert actual == expected, (game, tick, actual)
            if tick == 5380:
                assert native.read(OUTPUT) == 1
            if tick == 5400:
                assert native.read(CURSOR) == 0x5a
            if tick == 5500:
                assert native.read(0xc602) == ord("A") and native.read(0xc629) == 2
        assert native.read(0xc2ee) == 2 and native.read(0xc2ef) == 13  # game-specific intro's initial dispatch
        saved = native.memory(0)
        assert saved and any(saved), f"{game}: the native file was not written"
    # Alternate cursor locations expose the pixels underneath the original cursors.
    # These are sampled from physical input variants, not edited ROM state.
    alternates = {
        "files-down": (5250, "down", 5280),
        "new-down": (5320, "down", 5330),
        "name-right": (5360, "right", 5370),
        "speed-right": (5530, "right", 5550),
        "file-actions": (5260, "up", 5280),
    }
    for label, (at, button, end) in alternates.items():
        with NativeStartup(core, rom) as native:
            for tick in range(1, end + 1):
                key = button if tick == at else INPUT.get(tick)
                native.tick(*([key] if key else []))
            if label == "file-actions":
                assert native.read(CURSOR) == 3, (game, "file action selection")
                portraits[2] = portrait_pixels(native.screen)
            else:
                pictures[label] = native.screen
    # Isolate graphics: keep source frames local, with cursor/name compositing left
    # to the engine instead of replaying the recorded menu choices.
    assets.mkdir(parents=True, exist_ok=True)
    pack = assets / f"{game}-file-menu.orfm"
    copy_frames = capture_copy(core, rom, game)
    erase_frames = capture_erase(core, rom, game)
    assert len(set(portraits.values())) == 3, (game, "native portrait samples")
    head = struct.pack("<4sBBH", b"ORFM", 4, 2, len(pictures) + len(copy_frames) + len(erase_frames))
    frames = (pictures[key] for key in (*CAPTURES.values(), *alternates) if key != "file-actions")
    compressed = zlib.compress(b"".join((*frames, *copy_frames, *erase_frames,
                                        *(portraits[index] for index in range(3)))), 8)
    temporary = pack.with_suffix(".tmp")
    temporary.write_bytes(head + compressed)
    temporary.replace(pack)
    capture_music(core, rom, game, assets)
    print(f"{game}: original new file named A saved, default message speed 3, source menu captures written")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("--gambatte", type=Path, required=True)
    parser.add_argument("--assets", type=Path, required=True)
    args = parser.parse_args()
    capture(args.gambatte, args.rom, args.game, args.assets)
