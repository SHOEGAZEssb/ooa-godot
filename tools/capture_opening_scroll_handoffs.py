"""Measure camera, input, and music handoffs in ordinary opening-room scrolls."""
from dataclasses import dataclass, field
import argparse
from hashlib import md5
from pathlib import Path

from capture_prologue import EXPECTED_START, location
from capture_selector_audio import NativeAudioCapture
from capture_stage_audio import FIRST_EFFECT, LiveSoundQueue
from native_lookup import NativeLookup, PINS
from trace_camp_conversations import verify as camp
from trace_meadow_conversations import verify as meadow


@dataclass
class Scroll:
    source: int
    destination: int
    direction: int
    camera: list[int] = field(default_factory=list)
    positions: list[tuple[int, int]] = field(default_factory=list)
    visible_link: list[set[tuple[int, int]]] = field(default_factory=list)
    arrival: int | None = None
    release: int | None = None
    music_cue: tuple[int, int, int] | None = None
    arrival_delay: int = 0
    follower_resume: int | None = None

    def actor_lead(self, setup, steps, sign, extent):
        axis = 0 if self.direction & 1 else 1
        velocity = 0x60 if axis == 0 else 0x80
        origin = self.positions[0]
        first_step = next(age for age, position in enumerate(self.positions) if position != origin)
        lead = setup + 1 - first_step
        if lead not in (0, 1):
            raise ValueError("The opening actor and viewport advanced on unexpected updates.")
        for age, position in enumerate(self.positions):
            updates = min(steps, max(0, age - first_step + 1))
            delta = sign * (updates * velocity - (extent << 8 if age == self.arrival else 0))
            expected = list(origin)
            expected[axis] = (expected[axis] + delta) & 0xffff
            if position != tuple(expected):
                raise ValueError("Unexpected fixed-point Link position during the opening scroll.")
            if age == self.arrival or self.camera[age] == self.camera[0]:
                continue
            # The displayed OAM belongs to the same update as the displayed
            # camera, not to the subsequent coordinates already in work RAM.
            drawn = self.positions[age - lead]
            pixel = [drawn[0] >> 8, (drawn[1] >> 8) + 24]
            pixel[axis] -= self.camera[age] - self.camera[0]
            if tuple(value & 255 for value in pixel) not in self.visible_link[age]:
                raise ValueError("The opening Link sprite was not published with the visible camera.")
        return lead

    def timing(self):
        aftermath = self.release - self.arrival
        up_or_down = not self.direction & 1
        sign = 1 if self.direction in (1, 2) else -1
        extent = 128 if up_or_down else 160
        steps = extent // 4
        start = next(index for index, value in enumerate(self.camera) if value != self.camera[0]) - 1
        if start < 0:
            raise ValueError("The opening scroll did not hold its starting camera.")
        stop = self.arrival
        finish = stop - start - steps
        expected = [((self.camera[0] + max(0, min(index - start, steps)) * 4 * sign) & 255)
                    for index in range(stop)]
        if not 0 <= finish <= 16 or not 0 <= aftermath <= 32 or self.camera[:stop] != expected:
            raise ValueError(f"Unexpected native opening camera or handoff for ${self.source:02x} → ${self.destination:02x}.")
        return (self.source, self.destination, self.direction, start, finish, aftermath,
                *(self.music_cue or (0xff, 3, 0)), self.arrival_delay,
                0xff if self.follower_resume is None else self.follower_resume,
                self.actor_lead(start, steps, sign, extent))


def capture(game, core, rom):
    receipts = {}
    crossed = set()
    labels = NativeLookup(game, rom, PINS[game]).labels
    volume_offset = labels["wMusicVolume"][1] & 0x1fff
    follower_offset = labels["wFollowingLinkObject"][1] & 0x1fff

    class Probe(NativeAudioCapture):
        queue = None
        previous_address = None
        mode = None
        scroll = None
        previous_volume = 3
        previous_follower = None

        def tick(self, *buttons):
            super().tick(*buttons)
            ram = self.memory()
            position, *_ = location(ram, game)
            # Do not interpret uninitialized audio buffers from the boot and title screens.
            if self.queue is None and position == EXPECTED_START[game] and ram[0x2ef] == 1:
                self.queue = LiveSoundQueue(self, game)
            scores = [command for command in self.queue.read(ram) if command < FIRST_EFFECT] if self.queue else []
            volume = ram[volume_offset]
            follower = None
            if self.queue is not None and ram[follower_offset - 1] == 0x40 and 0xd2 <= ram[follower_offset] <= 0xdf:
                slot = (ram[follower_offset] - 0xc0) * 0x100 + 0x40
                follower = ram[slot + 0x1d:slot + 0x24]
            group, room, x, y, _ = position
            current, direction = ram[0xd00], ram[0xd02] & 3
            if (self.mode == 1 and current == 8 and group == 0 and self.previous_address is not None
                    and self.previous_address[0] == 0):
                previous = self.previous_address[1]
                neighbor = previous + (-16, 1, 16, -1)[direction]
                if room == neighbor:
                    self.scroll = Scroll(previous, room, direction)
            if self.scroll is not None:
                if self.scroll.arrival is None:
                    self.scroll.positions.append(((x << 8) | ram[0x100c], (y << 8) | ram[0x100a]))
                    if current == 8:
                        io = self.state_sections("hram")["hram"]
                        self.scroll.visible_link.append({(io[i + 1], io[i]) for i in range(0, 160, 4)
                                                         if 0x70 <= io[i + 2] <= 0x77})
                        if volume != self.previous_volume or scores:
                            if self.scroll.music_cue is not None or len(scores) > 1:
                                raise ValueError("A scroll issued multiple music changes.")
                            self.scroll.music_cue = len(self.scroll.camera), volume, scores[0] if scores else 0
                        camera = io[0x143 if self.scroll.direction & 1 else 0x142]
                        # Read the first advancing follower pose while the camera is still held.
                        # The entry update itself still belongs to the normal room.
                        if (self.scroll.camera and camera == self.scroll.camera[0] and self.scroll.follower_resume is None
                                and follower is not None and self.previous_follower is not None
                                and follower != self.previous_follower):
                            self.scroll.follower_resume = len(self.scroll.camera)
                        self.scroll.camera.append(camera)
                    elif current == 1:
                        self.scroll.arrival = len(self.scroll.camera)
                        self.scroll.camera.append(0)
                    else:
                        raise ValueError("An ordinary scroll did not return to native scrolling mode 1.")
                else:
                    age = len(self.scroll.camera) - self.scroll.arrival
                    self.scroll.camera.append(0)
                    # Allow two updates to observe the arriving emitter independently of input release.
                    if not self.scroll.arrival_delay and age <= 2 and (scores or volume < 3 and self.previous_volume == 3):
                        self.scroll.arrival_delay = age
                if self.scroll.arrival is not None and self.scroll.release is None and ram[0x2ef] == 1:
                    self.scroll.release = len(self.scroll.camera) - 1
                if self.scroll.release is not None and len(self.scroll.camera) > self.scroll.arrival + 2:
                    row = self.scroll.timing()
                    edge = row[:3]
                    visit = int(edge in crossed)
                    if receipts.setdefault((*edge, visit), row[3:]) != row[3:]:
                        raise ValueError("A repeat opening transfer has conflicting native timing.")
                    crossed.add(edge)
                    self.scroll = None
            self.mode, self.previous_address = current, (group, room)
            self.previous_volume = volume
            self.previous_follower = follower

    with Probe(core, rom) as native:
        (meadow if game == "ages" else camp)(native, revisit=True)
    if not receipts:
        raise ValueError(f"{game}: expected an original scroll during the opening.")
    rows = [key + timing for key, timing in sorted(receipts.items())
            if not key[-1] or timing != receipts[(*key[:3], 0)]]
    for source, target, direction, visit, setup, finish, release, update, volume, track, delay, follower, lead in rows:
        music = "-" if update == 0xff else f"+{update}: volume={volume}, track=${track:02x}"
        print(f"{game} ${source:02x} → ${target:02x} ({direction}, visit={visit}): setup={setup}, settle={finish}, "
              f"resume={release}, music={music}, arrival emitter +{delay}, "
              f"follower={follower if follower != 0xff else '-'}, actor lead={lead}")
    return b"ORHT" + bytes((6, 1 if game == "ages" else 2, len(rows))) + b"".join(bytes(row) for row in rows)


if __name__ == "__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("game", choices=tuple(PINS))
    cli.add_argument("rom", type=Path)
    cli.add_argument("assets", type=Path)
    cli.add_argument("--gambatte", type=Path, required=True)
    args = cli.parse_args()
    if md5(args.rom.read_bytes(), usedforsecurity=False).hexdigest() != PINS[args.game]:
        raise ValueError("Expected the pinned original ROM.")
    payload = capture(args.game, args.gambatte, args.rom)
    args.assets.mkdir(parents=True, exist_ok=True)
    target = args.assets / f"{args.game}.orht"
    temporary = target.with_suffix(".orht.tmp")
    temporary.write_bytes(payload)
    temporary.replace(target)
