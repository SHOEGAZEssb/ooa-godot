"""Join native update events to their LCD sample intervals without guessing delays."""
import json


def read_updates(path):
    previous_sample = -1
    with path.open(encoding="utf-8") as file:
        for index, line in enumerate(file):
            row = json.loads(line)
            if row["update"] != index:
                raise ValueError(f"{path.name}: expected logical update {index}, got {row['update']}")
            if "samples" in row:
                if type(row["samples"]) is not int or row["samples"] <= previous_sample:
                    raise ValueError(f"{path.name}: nonincreasing update timestamp at {index}")
                previous_sample = row["samples"]
            for key in ("held", "pressed"):
                if type(row[key]) is not int or not 0 <= row[key] <= 255:
                    raise ValueError(f"{path.name}: invalid {key} at update {index}")
            yield row


class Timeline:
    """Consumes the monotonically increasing reference update counts."""

    def __init__(self, source):
        self._source = iter(source)
        self.count = 0

    def advance_to(self, count, samples):
        if type(count) is not int or count < self.count:
            raise ValueError(f"Native update count moved backward: {self.count} -> {count}")
        for _ in range(self.count, count):
            change = next(self._source, None)
            if change is None:
                raise ValueError(f"Missing native logical update {self.count}")
            if change["samples"] > samples:
                raise ValueError(f"Native logical update {self.count} follows its assigned LCD sample")
            self.count += 1
            yield change

    def finish(self, samples):
        # A movie can end after input has been consumed but before another
        # complete LCD frame. Replay the logic without inventing a picture.
        for tail in self._source:
            # The core can paint then hit a marker at the same quantized sample.
            if tail["samples"] < samples:
                raise ValueError(f"Unpaired native logical update {tail['update']} at {tail['samples']}")
            self.count += 1
            yield tail


def write_capture_plan(lcd_rows, timeline, output):
    last_sample = -1
    for row in lcd_rows:
        last_sample = row["samples"]
        due = list(timeline.advance_to(row["update_count"], last_sample))
        if not due:
            output.write("0\t0\t0\t1\n")
        for index, change in enumerate(due):
            take_image = int(index == len(due) - 1)
            output.write(f"{change['held']}\t{change['pressed']}\t1\t{take_image}\n")
    for change in timeline.finish(last_sample):
        output.write(f"{change['held']}\t{change['pressed']}\t1\t0\n")
