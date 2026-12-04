"""Headless Gambatte libretro host for original startup timing and presentation.

Supply a locally built shared core and the pinned game ROM. The core is only
used by the offline import/verification tools, never by the Godot runtime.
"""

import ctypes as c
from pathlib import Path


class GameInfo(c.Structure):
    _fields_ = [("path", c.c_char_p), ("data", c.c_void_p), ("size", c.c_size_t), ("meta", c.c_char_p)]


class Variable(c.Structure):
    _fields_ = [("key", c.c_char_p), ("value", c.c_char_p)]


Environment = c.CFUNCTYPE(c.c_bool, c.c_uint, c.c_void_p)
Video = c.CFUNCTYPE(None, c.c_void_p, c.c_uint, c.c_uint, c.c_size_t)
Audio = c.CFUNCTYPE(None, c.c_int16, c.c_int16)
AudioBatch = c.CFUNCTYPE(c.c_size_t, c.c_void_p, c.c_size_t)
Poll = c.CFUNCTYPE(None)
Input = c.CFUNCTYPE(c.c_int16, c.c_uint, c.c_uint, c.c_uint, c.c_uint)


class NativeStartup:
    WIDTH = 160
    HEIGHT = 144

    BUTTONS = {"b": 0, "select": 2, "start": 3, "up": 4, "down": 5, "left": 6, "right": 7, "a": 8}

    def __init__(self, core: Path, rom: Path):
        self.core = c.CDLL(str(core.resolve()))
        self.data = rom.read_bytes()
        self.rom = GameInfo(str(rom.resolve()).encode(), c.cast(c.c_char_p(self.data), c.c_void_p),
                            len(self.data), None)
        self.screen = bytes(self.WIDTH * self.HEIGHT * 2)
        self.audio = bytearray()
        self.buttons = 0
        self.pixel_format = 0
        self._options = {b"gambatte_gb_hwmode": b"GBC", b"gambatte_gb_bootloader": b"disabled",
                         b"gambatte_gbc_color_correction": b"disabled",
                         b"gambatte_mix_frames": b"disabled"}
        self.callbacks = {
            "environment": Environment(self._environment),
            "video_refresh": Video(self._video),
            "audio_sample": Audio(lambda left, right: self.audio.extend(bytes((left & 255, (left >> 8) & 255,
                                                                                right & 255, (right >> 8) & 255)))),
            "audio_sample_batch": AudioBatch(self._audio_batch),
            "input_poll": Poll(lambda: None),
            "input_state": Input(self._input),
        }
        for name, callback in self.callbacks.items():
            set_callback = getattr(self.core, f"retro_set_{name}")
            set_callback.argtypes = [type(callback)]
            set_callback.restype = None
            set_callback(callback)
        self.core.retro_serialize_size.restype = c.c_size_t
        self.core.retro_serialize.argtypes = [c.c_void_p, c.c_size_t]
        self.core.retro_serialize.restype = c.c_bool
        self.core.retro_get_memory_data.argtypes = [c.c_uint]
        self.core.retro_get_memory_data.restype = c.c_void_p
        self.core.retro_get_memory_size.argtypes = [c.c_uint]
        self.core.retro_get_memory_size.restype = c.c_size_t
        self.core.retro_load_game.argtypes = [c.POINTER(GameInfo)]
        self.core.retro_load_game.restype = c.c_bool

    def __enter__(self):
        self.core.retro_init()
        if not self.core.retro_load_game(c.byref(self.rom)):
            self.core.retro_deinit()
            raise ValueError("Gambatte could not load the original Oracle ROM.")
        self.core.retro_set_controller_port_device(0, 1)
        return self

    def __exit__(self, *exc):
        self.core.retro_unload_game()
        self.core.retro_deinit()

    def _environment(self, command, argument):
        if command == 3:  # GET_CAN_DUPE
            c.cast(argument, c.POINTER(c.c_bool)).contents.value = True
            return True
        if command == 10:  # SET_PIXEL_FORMAT
            self.pixel_format = c.cast(argument, c.POINTER(c.c_int)).contents.value
            return self.pixel_format in (0, 1, 2)
        if command == 15:  # GET_VARIABLE
            variable = c.cast(argument, c.POINTER(Variable)).contents
            variable.value = self._options.get(variable.key)
            return variable.value is not None
        if command == 17:  # GET_VARIABLE_UPDATE
            c.cast(argument, c.POINTER(c.c_bool)).contents.value = False
            return True
        return False

    def _video(self, data, width, height, pitch):
        if not data:
            return
        if (width, height) != (self.WIDTH, self.HEIGHT):
            return
        stride = width * (4 if self.pixel_format == 1 else 2)
        self.screen = b"".join(c.string_at(data + row * pitch, stride) for row in range(height))

    def _audio_batch(self, data, frames):
        self.audio.extend(c.string_at(data, frames * 4))
        return frames

    def _input(self, port, device, index, button):
        return int(port == 0 and device == 1 and bool(self.buttons & (1 << button)))

    def tick(self, *buttons):
        self.buttons = sum(1 << self.BUTTONS[button] for button in buttons)
        self.audio.clear()
        self.core.retro_run()

    def memory(self, kind=2):
        return c.string_at(self.core.retro_get_memory_data(kind), self.core.retro_get_memory_size(kind))

    def state_sections(self, *requested):
        # Gambatte version 0.1: version, a BE24 snapshot length, then
        # NUL-delimited labels and BE24 record lengths. Read, never load,
        # this emulator instance's state to measure the palette at the PPU.
        buffer = c.create_string_buffer(self.core.retro_serialize_size())
        if not self.core.retro_serialize(buffer, len(buffer)):
            raise ValueError("Gambatte could not expose the current native state.")
        raw = buffer.raw
        if raw[:2] != b"\0\x01":
            raise ValueError("Unsupported Gambatte capture state version.")
        offset = 5 + int.from_bytes(raw[2:5], "big")
        wanted = {name.encode() for name in requested}
        sections = {}
        while offset < len(raw) and wanted:
            end = raw.index(b"\0", offset)
            label = raw[offset:end]
            size = int.from_bytes(raw[end + 1:end + 4], "big")
            start = end + 4
            offset = start + size
            if offset > len(raw):
                raise ValueError("Truncated Gambatte capture section.")
            if label in wanted:
                sections[label.decode()] = raw[start:offset]
                wanted.remove(label)
        if wanted:
            raise ValueError(f"Missing Gambatte capture sections: {wanted}.")
        return sections

    def read(self, address):
        if not 0xc000 <= address <= 0xdfff:
            raise ValueError(f"{address:04x} isn't Game Boy WRAM.")
        return self.memory()[address - 0xc000]
