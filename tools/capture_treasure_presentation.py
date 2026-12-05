"""Capture treasure presentation straight from the original ROM."""
import argparse
from hashlib import sha256
from io import BytesIO
from pathlib import Path
import struct
import zlib

from native_lookup import NativeLookup, PINS
import native_sound_queue as sound

LEFT, WIDTH, HEIGHT = 8, 144, 40
MAX_TEXT_UPDATES = 8192
MAX_SHORTCUT_UPDATES = 128


def mark_player_placed(data):
    """Keep the original image with the player's world-derived placement rule."""
    if data[:4] != b"ORDG" or data[4] not in (2, 3) or data[6] not in (8, 80):
        raise ValueError("An ordinary world textbox must use the upper or lower field position.")
    return data[:6] + bytes((data[6] | 0x80,)) + data[7:]


def capture_textbox(native, text, observe=None, *, field_height=128, timed_input=False, scene_audio=()):
    return _capture(native, text, observe, field_height=field_height, timed_input=timed_input,
                    scene_audio=scene_audio)


def capture_textbox_audio(native, text, *, field_height=128, timed_input=False):
    """Measure only native audio and gates; skip the expensive PPU screenshots."""
    return _capture(native, text, None, field_height=field_height, audio_only=True, timed_input=timed_input)


def capture_textbox_stills(native, text, *, choice=False, field_height=128):
    """Capture a written single-page message, or the two cursor positions of a yes/no prompt."""
    return _capture(native, text, None, stills="choice" if choice else "notice", field_height=field_height)


def capture_choice_options(native, text, paths, *, field_height=128):
    """Capture a choice's animated introduction and every supplied native cursor path."""
    return _capture(native, text, None, choose=True, field_height=field_height, option_paths=paths)


def capture_choice_textbox(native, text):
    """Capture the original intro and both choice cursor positions."""
    return _capture(native, text, None, choose=True)


def _capture(native, text, observe, stills=None, field_height=128, choose=False, option_paths=((), (0x10,)), audio_only=False, timed_input=False, scene_audio=()):
    memory, labels = native.memory, native.labels
    native.run("resetCamera")
    native.run("loadCommonGraphics")
    native.run("initTextbox")

    vram = labels["w7TextboxVramPos"][1]
    state_address = labels["w7TextDisplayState"][1]
    address = int.from_bytes(bytes(memory[7, vram:vram + 2]), "little")
    camera_x = native.read("hCameraX")
    camera_y = native.read("hCameraY")
    top = (((address - 0x9800) // 32) * 8 - camera_y) & 255
    if top + HEIGHT > field_height:
        raise RuntimeError(f"Native textbox rectangle lies outside the field: {top}")

    def pixels():
        bank, palette_at = labels["w2TilesetBgPalettes"]
        memory[0xff68] = 0x80
        for value in memory[bank, palette_at:palette_at + 64]:
            memory[0xff69] = value
        memory[0xff42] = camera_y
        memory[0xff43] = camera_x
        memory[0xff40] = 0x81
        native.emulator.tick(3, True)
        return native.emulator.screen.ndarray[top:top + HEIGHT, LEFT:LEFT + WIDTH, :3].tobytes()

    def at_stop(state):
        flags = memory[7, labels["w7d0c1"][1]]
        column = memory[7, labels["w7NextTextColumnToDisplay"][1]]
        line = labels["w7LineTextBuffer"][1]
        timed = flags & 0x20 or memory[7, labels["w7d0ea"][1]]
        return not timed and state in (2, 4, 10) and flags & 3 == 2 and (column == 16 or memory[7, line + column] == 0)

    frames, timeline, audio = [], [], []
    cursor = None
    def add_frame():
        if audio_only:
            return 0
        image = pixels()
        if image not in frames:
            frames.append(image)
        return frames.index(image)

    def text_gate():
        state = memory[7, state_address]
        requires_item = state == 15 and memory[7, labels["w7d0ef"][1]] & 0x80
        return (1 if state == 5 or at_stop(state) or requires_item else 2 if state == 15 else 0), requires_item

    state_keys = []
    departures = []
    shortcut_images = {}

    def advance_key(gate, image):
        # At an input stop the native character timer does not run. The same
        # visible stop can therefore be reached from normal or instant printing.
        columns = labels["w7NextTextColumnToDisplay"][1]
        flags = labels["w7d0c1"][1]
        status = labels["w7TextStatus"][1]
        pointer = labels["w7TextAddress"][1]
        return (image, gate, memory[7, state_address], memory[7, columns],
                memory[7, flags] & 0xfe, memory[7, status], memory[7, pointer], memory[7, pointer + 1])

    def capture_departure(index, gate, image):
        state_keys.append(advance_key(gate, None if audio_only else frames[image]))
        stage = memory[7, state_address]
        slowdown = memory[7, labels["w7TextSlowdownTimer"][1]]
        if gate or stage not in (2, 4, 10) or slowdown > 1:
            return

        checkpoint = BytesIO()
        native.emulator.save_state(checkpoint)
        try:
            branch = []
            for age in range(MAX_SHORTCUT_UPDATES):
                native.write("wKeysJustPressed", int(age == 0))
                sound.reset(native)
                native.run("updateTextbox")
                cues = sound.commands(native)
                branch_gate, _ = text_gate()
                picture = None
                if not audio_only:
                    image_bytes = pixels()
                    picture = shortcut_images.setdefault(image_bytes, image_bytes)
                branch.append((picture, cues))
                if branch_gate:
                    departures.append((index, advance_key(branch_gate, picture), branch))
                    break
        finally:
            checkpoint.seek(0)
            native.emulator.load_state(checkpoint)

    for _ in range(MAX_TEXT_UPDATES):
        before = memory[7, state_address]
        if (stills == "choice" or choose) and native.read("wTextDisplayMode") == 1 and before == 2:
            checkpoint = BytesIO()
            native.emulator.save_state(checkpoint)
            selections = []
            for presses in option_paths:
                checkpoint.seek(0)
                native.emulator.load_state(checkpoint)
                for pressed in presses:
                    native.write("wKeysJustPressed", pressed)
                    native.run("updateTextbox")
                selections.append(pixels())
            if len(set(selections)) != len(selections):
                raise RuntimeError(f"Native choice ${text:04x} did not move its cursor.")
            cursor = b"".join(selections)
            if stills == "choice":
                return cursor
            break
        if stills == "notice" and (before in (5, 15) or at_stop(before)):
            return pixels()
        native.write("wKeysJustPressed", int(before in (5, 15) or at_stop(before)))
        if before == 16:
            native.run("updateTextbox@standardTextState10")
            if native.read("wTextIsActive"):
                raise RuntimeError("The original textbox did not close.")
            break
        sound.reset(native)
        native.run("updateTextbox")
        audio.append(sound.commands(native))
        if observe is not None:
            observe(len(timeline))
        image = add_frame()
        gate, requires_item_button = text_gate()
        if timed_input:
            capture_departure(len(timeline), gate, image)
        arrow = image if requires_item_button else 0xffff
        if gate == 1 and not requires_item_button and not audio_only:
            checkpoint = BytesIO()
            native.emulator.save_state(checkpoint)
            native.write("wKeysJustPressed", 0)
            native.write("wFrameCounter", 0)
            native.run("updateTextbox")
            native.run("updateTextbox")
            arrow = add_frame()
            checkpoint.seek(0)
            native.emulator.load_state(checkpoint)
        timeline.append((image, gate, arrow))
    else:
        raise RuntimeError(f"Native textbox ${text:04x} exceeded {MAX_TEXT_UPDATES} updates.")
    if stills:
        raise RuntimeError(f"Native text ${text:04x} did not reach a {stills} gate.")
    shortcuts = {}
    if timed_input:
        # A first explicit stop is the only supported branch destination. The
        # alternate track may include automatic line changes, never another press.
        next_gate = {}
        target = None
        for index in reversed(range(len(timeline))):
            next_gate[index] = target
            if timeline[index][1]:
                target = index
        for source, key, branch in departures:
            target = next_gate[source]
            if target is not None and key == state_keys[target]:
                shortcuts[source] = target, branch
        if not shortcuts:
            raise RuntimeError(f"No supported native text shortcuts for ${text:04x}.")

    if audio_only:
        if not timed_input:
            return audio
        return audio, {source: (target, [cues for _, cues in branch])
                       for source, (target, branch) in shortcuts.items()}

    # Opening cues dispatched by the room script are not present when the
    # native textbox is run in isolation. Keep them on the same modal clock.
    for age, command in scene_audio:
        if not 0 <= age < len(audio) or (timed_input and age >= min(shortcuts)):
            raise ValueError("A scene cue lies outside the fixed textbox opening.")
        audio[age] += bytes((command,))

    encoded_shortcuts = b""
    if shortcuts:
        edges = bytearray()
        pictures = {frame: index for index, frame in enumerate(frames)}
        for source, (target, branch) in shortcuts.items():
            edges.extend(struct.pack("<HHH", source, target, len(branch)))
            for picture, cues in branch:
                if picture not in pictures:
                    pictures[picture] = len(frames)
                    frames.append(picture)
                edges.extend(struct.pack("<HB", pictures[picture], len(cues)))
                edges.extend(cues)
        encoded_shortcuts = b"ORDK" + struct.pack("<H", len(shortcuts)) + edges
        print(f"Native text ${text:04x}: {len(shortcuts)} timed input edges verified")
    expanded = (b"".join(struct.pack("<HBH", *row) for row in timeline) + b"".join(frames)
                + sound.pack_text_audio(audio) + encoded_shortcuts)
    print(f"Native text ${text:04x}: {len(timeline)} updates, {len(frames)} images, SHA256={sha256(expanded).hexdigest()}")
    pack = b"ORDG" + bytes((2, LEFT, top, WIDTH, HEIGHT, text & 255)) + struct.pack("<HH", len(timeline), len(frames)) + zlib.compress(expanded)
    if choose:
        if cursor is None:
            raise RuntimeError(f"Native choice ${text:04x} did not expose a cursor.")
        return pack, cursor
    return pack

if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=tuple(PINS))
    parser.add_argument("rom", type=Path)
    parser.add_argument("text", type=lambda arg: int(arg, 16))
    parser.add_argument("directory", type=Path)
    args = parser.parse_args()
    with NativeLookup(args.game, args.rom, PINS[args.game]) as native:
        # The item catalog stores display IDs, while tile hints use their script IDs.
        if 0x0400 <= args.text <= 0x04ff:
            script_group, display_id = 0, args.text
        elif 0x5100 <= args.text <= 0x51ff:
            script_group, display_id = 0x51, args.text + 0x0400
        else:
            parser.error("Expected item text $04xx or informative tile text $51xx.")
        native.run("getChestData")
        native.run("loadPaletteHeader", argument=0x0f)
        native.emulator.register_file.B = script_group
        native.emulator.register_file.C = args.text & 255
        native.run("showText")
        index = native.read("wTextIndexH") * 256 + native.read("wTextIndexL")
        if index != display_id:
            raise RuntimeError(f"The original rejected item text ${args.text:04x}: ${index:04x}.")
        box = capture_textbox(native, display_id)
        args.directory.mkdir(parents=True, exist_ok=True)
        target = args.directory / f"{args.game}-text-{args.text:04x}.ordg"
        temporary = target.with_suffix(".tmp")
        temporary.write_bytes(box)
        temporary.replace(target)
