"""Read commands emitted by an isolated native routine with the APU timer paused."""

from struct import pack


def reset(native):
    native.write("hMusicQueueHead", 0xa0)
    native.write("hMusicQueueTail", 0xa0)


def commands(native):
    end = 0xc0a0 + (native.read("hMusicQueueTail") & 15)
    return bytes(native.memory[0xc0a0:end]) if end > 0xc0a0 else b""


def pack_text_audio(updates):
    if any(len(row) > 15 or 0 in row for row in updates):
        raise ValueError("Invalid native textbox audio queue.")
    return b"ORDA" + b"".join(pack("<B", len(row)) + row for row in updates)
