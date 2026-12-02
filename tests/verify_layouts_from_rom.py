"""Check an entire generated layout pack against an independently decoded ROM.

Sources: loadRoomLayout in code/bank0.s and roomLayoutGroupTable. Supply the
pinned locally built ROM and its sibling WLA symbol file. No assets are written.
"""

import argparse
from collections import Counter
import hashlib
from pathlib import Path
import re
import sys

SUPPORTED = {
    "ages": (1, 6, "c4639cc61c049e5a085526bb6cac03bb"),
    "seasons": (2, 7, "d109f98637a19c57af16c5e5396a8d51"),
}


def read_layouts(rom_bytes, symbols, group_count):
    rom = memoryview(rom_bytes)

    def word(offset):
        return rom[offset] | (rom[offset + 1] << 8)

    def pointer(offset):
        return rom[offset] * 0x4000 + (word(offset + 1) & 0x3FFF)

    matches = re.findall(r"^([0-9a-f]{2}):([0-9a-f]{4}) roomLayoutGroupTable$", symbols, re.M | re.I)
    if len(matches) != 1:
        raise ValueError("Expected exactly one roomLayoutGroupTable symbol.")
    bank, address = (int(value, 16) for value in matches[0])
    table_base = bank * 0x4000 + (address & 0x3FFF)

    for group in range(group_count):
        entry = table_base + group * 8
        small = rom[entry]
        if small != (group < group_count - 2):
            raise ValueError(f"Unexpected layout kind for group ${group:02x}.")
        dictionary = pointer(entry + 1)
        payload = pointer(entry + 4)
        offsets = dictionary if small else dictionary + 0x1000

        for index in range(256):
            offset = word(offsets + index * 2)
            result = bytearray()

            if small:
                mode = offset >> 14
                cursor = payload + (offset & 0x3FFF)
                if mode == 0:
                    result.extend(rom[cursor:cursor + 80])
                elif mode in (1, 2):
                    for _ in range(10 // mode):
                        flags = rom[cursor] if mode == 1 else word(cursor)
                        cursor += mode
                        repeated = rom[cursor] if flags else 0
                        cursor += bool(flags)
                        for bit in range(mode * 8):
                            if flags & (1 << bit):
                                result.append(repeated)
                            else:
                                result.append(rom[cursor])
                                cursor += 1
                else:
                    raise ValueError(f"Unsupported small compression mode at ${group:02x}{index:02x}.")
            else:
                mode = 3
                cursor = payload + offset - 0x200
                while len(result) < 176:
                    flags = rom[cursor]
                    cursor += 1
                    for bit in range(8):
                        if flags & (1 << bit):
                            reference = word(cursor)
                            cursor += 2
                            start = dictionary + (reference & 0xFFF)
                            size = min((reference >> 12) + 3, 176 - len(result))
                            result.extend(rom[start:start + size])
                        else:
                            result.append(rom[cursor])
                            cursor += 1
                        if len(result) == 176:
                            break

            yield group, index, mode, result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("game", choices=SUPPORTED)
    parser.add_argument("rom", type=Path)
    parser.add_argument("pack", type=Path)
    args = parser.parse_args()
    identity, groups, md5 = SUPPORTED[args.game]
    rom = args.rom.read_bytes()
    if len(rom) != 0x100000 or hashlib.md5(rom, usedforsecurity=False).hexdigest() != md5:
        raise ValueError(f"{args.game}: ROM does not match the pinned build.")
    pack = args.pack.read_bytes()
    header = b"ORLY" + bytes([1, identity])
    if not pack.startswith(header):
        raise ValueError(f"{args.game}: pack header mismatch.")

    cursor = len(header)
    counts = Counter()
    for group, index, mode, result in read_layouts(rom, args.rom.with_suffix(".sym").read_text(), groups):
        expected_length = 176 if mode == 3 else 80
        if len(result) != expected_length or pack[cursor:cursor + expected_length] != result:
            raise ValueError(f"{args.game}: layout ${group:02x}{index:02x} differs from ROM.")
        cursor += expected_length
        counts[mode] += 1
    if cursor != len(pack):
        raise ValueError(f"{args.game}: pack has unexpected trailing bytes.")
    print(f"{args.game}: all {sum(counts.values())} physical layouts match the pinned ROM, modes={dict(sorted(counts.items()))}")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (OSError, ValueError, IndexError) as error:
        sys.exit(str(error))
