"""Join native update events to their LCD sample intervals without guessing delays."""
import gzip
import json
from itertools import islice


def update_trace_exists(path):
    return path.is_file() or path.with_suffix(path.suffix + ".gz").is_file()


def read_updates(path, *, start_index=0):
    """Read verified update indices; only a display window may skip earlier rows."""
    if type(start_index) is not int or start_index < 0:
        raise ValueError(f"{path.name}: invalid starting update index")
    previous_sample = -1
    compressed = path.with_suffix(path.suffix + ".gz")
    if path.is_file() and compressed.is_file():
        raise ValueError(f"{path.name}: ambiguous plain and compressed update traces")
    if path.suffix == ".gz":
        source = gzip.open(path, "rt", encoding="utf-8")
    elif path.is_file():
        source = path.open(encoding="utf-8")
    else:
        source = gzip.open(compressed, "rt", encoding="utf-8")
    with source as file:
        for index, line in enumerate(islice(file, start_index, None), start=start_index):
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
