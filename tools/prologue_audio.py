"""Read and write the per-frame native audio data for prologue playback."""
import struct

MAGIC = b"ORPA\x01"
GAMES = {"ages": 1, "seasons": 2}


def encode(game, speed, tracks):
    output = bytearray(MAGIC + bytes((GAMES[game], speed, len(tracks))))
    for track in tracks:
        output.extend(struct.pack("<H", len(track)))
        for volume, commands in track:
            if not 0 <= volume <= 3 or len(commands) > 15 or 0 in commands:
                raise ValueError("Invalid native prologue sound update.")
            output.extend(bytes((volume, len(commands))))
            output.extend(commands)
    return bytes(output)


def cue_ids(game, directory):
    result = set()
    for path in directory.glob(f"{game}-prologue-*.orpa"):
        pack = path.read_bytes()
        if len(pack) < 8 or pack[:6] != MAGIC + bytes((GAMES[game],)):
            raise ValueError(f"{path.name}: invalid prologue audio header.")
        offset = 8
        for _ in range(pack[7]):
            frames, = struct.unpack_from("<H", pack, offset)
            offset += 2
            for _ in range(frames):
                count = pack[offset + 1]
                end = offset + 2 + count
                result.update(pack[offset + 2:end])
                offset = end
        if offset != len(pack):
            raise ValueError(f"{path.name}: invalid prologue audio length.")
    return result
