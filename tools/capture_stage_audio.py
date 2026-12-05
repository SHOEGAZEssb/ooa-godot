"""Read native scene effects on the same updates as motion and palettes."""
import struct

from capture_selector_audio import QUEUE_TAIL

FIRST_EFFECT = 0x4c
CONTROL = 0xf0
APPLY_ROOM = 15
START_AUDIO_TRACK = 23
TEXT_EFFECTS = (0x66, 0x89)


class LiveSoundQueue:
    def __init__(self, replay, game):
        self.hram = replay.audio_ram[0xff80]
        self.index = QUEUE_TAIL[game] - 0x180
        self.previous = None

    def read(self, ram):
        tail = self.hram[self.index]
        prior, self.previous = self.previous, tail
        if prior is None:
            return bytes()
        if not (0xa0 <= prior <= 0xaf and 0xa0 <= tail <= 0xaf):
            raise ValueError("The native scene audio queue left its ring buffer.")
        commands = bytearray()
        while prior != tail:
            if ram[prior]:
                commands.append(ram[prior])
            prior = (prior + 1) & 0xaf
        return bytes(commands)


class StageAudioTrace:
    def __init__(self, replay, game, *, score_commands=()):
        self.queue = LiveSoundQueue(replay, game)
        self.cues = []
        self.score_commands = frozenset(score_commands)

    def frame(self, ram, beat=None, age=0):
        for command in self.queue.read(ram):
            effect = FIRST_EFFECT <= command < CONTROL and command not in TEXT_EFFECTS
            if beat is not None and (effect or command in self.score_commands):
                self.cues.append((beat, age, command))


def pack_stage_audio(cues):
    return b"ORSA" + struct.pack("<H", len(cues)) + b"".join(struct.pack("<BHB", *cue) for cue in cues)


def pack_audio_tracks(tracks):
    return b"ORTQ" + bytes((len(tracks),)) + b"".join(
        struct.pack("<H", len(track)) + b"".join(struct.pack("<HB", *cue) for cue in track)
        for track in tracks)
