"""Isolated test harness for small lookup routines in the pinned Game Boy ROMs."""

from hashlib import md5
from pathlib import Path
import re
import tempfile

from pyboy import PyBoy


PINS = {
    "ages": "c4639cc61c049e5a085526bb6cac03bb",
    "seasons": "d109f98637a19c57af16c5e5396a8d51",
}

class NativeLookup:
    PROGRAM = 0xc2c0

    def __init__(self, name, source, expected_digest):
        self.name = name
        self.rom = source.read_bytes()
        if md5(self.rom, usedforsecurity=False).hexdigest() != expected_digest:
            raise ValueError(f"{name}: ROM does not match the pinned build.")
        symbols = source.with_suffix(".sym").read_text(encoding="utf-8")
        self.labels = {symbol: (int(bank, 16), int(address, 16)) for bank, address, symbol in re.findall(
            r"^([0-9a-f]{2}):([0-9a-f]{4}) (\S+)$", symbols, re.M)}
        self.labels.update({symbol: (0, int(address, 16)) for address, symbol in re.findall(
            r"^0000([0-9a-f]{4}) (\S+)$", symbols, re.M)})
        self.started = False

    def __enter__(self):
        self.temp = tempfile.TemporaryDirectory()
        path = Path(self.temp.name) / (self.name + ".gbc")
        path.write_bytes(self.rom)
        try:
            self.emulator = PyBoy(str(path), window="null", cgb=True, sound_emulated=False, log_level="ERROR")
            self.emulator.set_emulation_speed(0)
            self.memory = self.emulator.memory
            return self
        except BaseException:
            self.temp.cleanup()
            raise

    def __exit__(self, *exc):
        try:
            self.emulator.stop(save=False)
        finally:
            self.temp.cleanup()

    def read(self, label):
        return self.memory[self.labels[label][1]]

    def write(self, label, value):
        self.memory[self.labels[label][1]] = value

    def run(self, label, suffix=(), object_page=0xd0, argument=None, ram_bank=1):
        bank, address = self.labels[label]
        code = [0xf3, 0x31, 0x10, 0xc1, 0xaf, 0xe0, 0x40, 0x3e, ram_bank, 0xe0, 0x70]
        code.extend((0x3e, bank or 1, 0xe0, 0x97, 0xea, 0, 0x20, 0x16, object_page))
        if argument is not None:
            code.extend((0x3e, argument))
        code.extend((0xcd, address & 255, address >> 8, *suffix, 0x18, 0xfe))
        program = self.PROGRAM
        self.memory[program:program + len(code)] = code
        if not self.started:
            self.emulator.hook_register(0, 0x100, lambda _: setattr(self.emulator.register_file, "PC", program), None)
            self.started = True
        else:
            self.emulator.register_file.PC = program
        for _ in range(120):
            self.emulator.tick(1, False)
            if self.emulator.register_file.PC == program + len(code) - 2:
                return
        raise RuntimeError(f"{self.name}: {label} did not return to the test harness.")
