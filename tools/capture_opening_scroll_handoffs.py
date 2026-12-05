"""Measure camera preparation and input handoff in ordinary opening-room scrolls."""
from dataclasses import dataclass, field
import argparse
from hashlib import md5
from pathlib import Path
import struct

from capture_prologue import location
from native_lookup import NativeLookup, PINS
from native_startup import NativeStartup
from trace_camp_conversations import verify as camp
from trace_meadow_conversations import verify as meadow


@dataclass
class Scroll:
    source: int
    destination: int
    direction: int
    camera: list[int] = field(default_factory=list)
    arrival: int | None = None
    volume_restore: int | None = None

    def timing(self, aftermath):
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
                0xff if self.volume_restore is None else self.volume_restore)


def capture(game, core, rom):
    receipts = {}
    crossed = set()
    volume_offset = NativeLookup(game, rom, PINS[game]).labels["wMusicVolume"][1] & 0x1fff

    class Probe(NativeStartup):
        previous_address = None
        mode = None
        scroll = None
        previous_volume = 3

        def tick(self, *buttons):
            super().tick(*buttons)
            ram = self.memory()
            group, room, *_ = location(ram, game)[0]
            current, direction = ram[0xd00], ram[0xd02] & 3
            if (self.mode == 1 and current == 8 and group == 0 and self.previous_address is not None
                    and self.previous_address[0] == 0):
                previous = self.previous_address[1]
                neighbor = previous + (-16, 1, 16, -1)[direction]
                if room == neighbor:
                    self.scroll = Scroll(previous, room, direction)
            if self.scroll is not None:
                if self.scroll.arrival is None:
                    if current == 8:
                        io = self.state_sections("hram")["hram"]
                        if self.previous_volume < 3 and ram[volume_offset] == 3:
                            if self.scroll.volume_restore is not None:
                                raise ValueError("A scroll restored the native music volume twice.")
                            self.scroll.volume_restore = len(self.scroll.camera)
                        self.scroll.camera.append(io[0x143 if self.scroll.direction & 1 else 0x142])
                    elif current == 1:
                        self.scroll.arrival = len(self.scroll.camera)
                        self.scroll.camera.append(0)
                    else:
                        raise ValueError("An ordinary scroll did not return to native scrolling mode 1.")
                else:
                    self.scroll.camera.append(0)
                if self.scroll.arrival is not None and ram[0x2ef] == 1:
                    row = self.scroll.timing(len(self.scroll.camera) - self.scroll.arrival - 1)
                    edge = row[:3]
                    visit = int(edge in crossed)
                    if receipts.setdefault((*edge, visit), row[3:]) != row[3:]:
                        raise ValueError("A repeat opening transfer has conflicting native timing.")
                    crossed.add(edge)
                    self.scroll = None
            self.mode, self.previous_address = current, (group, room)
            self.previous_volume = ram[volume_offset]

    with Probe(core, rom) as native:
        (meadow if game == "ages" else camp)(native, revisit=True)
    if not receipts:
        raise ValueError(f"{game}: expected an original scroll during the opening.")
    rows = [key + timing for key, timing in sorted(receipts.items())
            if not key[-1] or timing != receipts[(*key[:3], 0)]]
    for source, target, direction, visit, setup, finish, release, volume in rows:
        print(f"{game} ${source:02x} → ${target:02x} ({direction}, visit={visit}): setup={setup}, settle={finish}, resume={release}, music restore={volume if volume != 0xff else '-'}")
    return b"ORHT" + bytes((3, 1 if game == "ages" else 2, len(rows))) + b"".join(struct.pack("<8B", *row) for row in rows)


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
