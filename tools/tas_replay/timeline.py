"""Join native update events to their LCD sample intervals without guessing delays."""
from collections import deque
import gzip
import json
import time
import zlib
from itertools import chain, islice
from slot_transport import SlotDeltaDecoder


def update_trace_exists(path):
    return path.is_file() or path.with_suffix(path.suffix + ".gz").is_file()


def read_updates(path, *, start_index=0):
    """Read verified update indices; only a display window may skip earlier rows."""
    if type(start_index) is not int or start_index < 0:
        raise ValueError(f"{path.name}: invalid starting update index")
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
        rows = file
        if start_index:
            first = next(islice(file, start_index, None), None)
            if first is None:
                return
            row = json.loads(first)
            data = row.get("state", row).get("object_slots")
            if isinstance(data, dict) and "delta_from" in data:
                # A delta must reconstruct from its actual prior observation.
                # This is presentation seeking only, never a gameplay checkpoint.
                yield from islice(read_updates(path), start_index, None)
                return
            rows = chain((first,), file)
        yield from validated_updates(rows, path, start_index)


def validated_updates(rows, path, start_index=0):
    """The same strict index, input and delta validation for files and live streams."""
    previous_sample = -1
    slots = SlotDeltaDecoder()
    for index, line in enumerate(rows, start=start_index):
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
        snapshot = row.get("state", row)
        if "object_slots" in snapshot:
            snapshot["object_slots"] = slots.decode(snapshot["object_slots"], index)
        yield row


def read_streaming_updates(path, running):
    """Consume complete gzip rows as the clone writes them, never partial rows.

    The caller owns the child lifetime. A temporary end of file is not a
    completed capture while the child is writing. Verify the gzip trailer
    and final newline even for a failed/partial gameplay run.
    """
    while not path.is_file():
        if not running():
            raise ValueError(f"{path.name}: clone capture was never created")
        time.sleep(0.01)

    def lines():
        decoder = zlib.decompressobj(wbits=16 + zlib.MAX_WBITS)
        pending = b""
        with path.open("rb") as source:
            while True:
                block = source.read(256 * 1024)
                if not block:
                    if running():
                        time.sleep(0.01)
                        continue
                    # The child can close between our EOF read and poll.
                    # Consume any final flushed bytes before checking the trailer.
                    block = source.read(256 * 1024)
                    if not block:
                        break
                try:
                    data = decoder.decompress(block)
                except zlib.error as error:
                    raise ValueError(f"{path.name}: corrupt gzip update trace") from error
                if decoder.unused_data:
                    raise ValueError(f"{path.name}: unexpected bytes after gzip stream")
                if data:
                    pieces = (pending + data).split(b"\n")
                    pending = pieces.pop()
                    yield from pieces
        if not decoder.eof or pending:
            raise ValueError(f"{path.name}: incomplete gzip update trace")

    yield from validated_updates(lines(), path)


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
        for line in picture_plan_rows(row, due):
            output.write(line + "\n")
    for change in timeline.finish(last_sample):
        output.write(tail_plan_row(change) + "\n")


def picture_plan_rows(picture, due):
    # A display-only row retains the physical poll for pre-input graphics waits.
    if not due:
        return [f"{picture.get('raw_held', 0)}\t{picture.get('raw_pressed', 0)}\t0\t1"]
    return [f"{change['held']}\t{change['pressed']}\t1\t{int(i == len(due) - 1)}"
            for i, change in enumerate(due)]


def tail_plan_row(change):
    return f"{change['held']}\t{change['pressed']}\t1\t0"


class NativeCapturePlan:
    """Emit the same capture plan as the offline timeline directly from native events."""

    def __init__(self, output):
        self.output = output
        self.pending = deque()
        self.timeline = Timeline(self._pending_updates())
        self.last_picture = -1
        self.last_update = -1

    @property
    def count(self):
        return self.timeline.count

    def _pending_updates(self):
        # Timeline consumes exactly the promised count at each paint. It
        # therefore resumes this generator only after more events arrive.
        # At finish(), the generator drains the remaining unpainted tail.
        while self.pending:
            yield self.pending.popleft()

    def update(self, row):
        if row["update"] != self.count + len(self.pending):
            raise ValueError("Native capture plan has a missing or out-of-order update")
        if type(row["samples"]) is not int or row["samples"] <= self.last_update:
            raise ValueError("Native capture plan has nonincreasing update timestamps")
        self.last_update = row["samples"]
        # Never retain the comparatively large gameplay and object snapshots.
        self.pending.append({key: row[key] for key in ("update", "samples", "held", "pressed")})

    def picture(self, row):
        if row["update_count"] != self.count + len(self.pending):
            raise ValueError("Native capture plan paint does not match pending update count")
        samples = row["samples"]
        if self.pending and self.pending[-1]["samples"] > samples:
            raise ValueError("Native capture plan update follows its assigned LCD sample")
        if samples <= self.last_picture:
            raise ValueError("Native capture plan has nonincreasing paint timestamps")
        due = list(self.timeline.advance_to(row["update_count"], samples))
        for line in picture_plan_rows(row, due):
            self.output.write(line + "\n")
        self.last_picture = samples

    def finish(self):
        for row in self.timeline.finish(self.last_picture):
            self.output.write(tail_plan_row(row) + "\n")
