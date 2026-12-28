"""Lossless known-field coverage, independent of the actual ROM values."""
import gzip
import json
import struct

from slot_state import COVERAGE_FIELDS, COVERAGE_ALL, POOLS, SLOT_COUNT

ADDRESSES = tuple(address for addresses in POOLS.values() for address in addresses)
ROW = struct.Struct("<" + "I" * SLOT_COUNT)
IDENTITY_KEYS = ("game", "frames", "updates", "rom_sha256", "movie_sha256", "boot")


def identity(reference, bios_sha256, plan_sha256):
    return {"schema": 1, "fields": list(COVERAGE_FIELDS), "addresses": list(ADDRESSES),
            "reference": {key: reference[key] for key in IDENTITY_KEYS},
            "bios_sha256": bios_sha256, "plan_sha256": plan_sha256}


class CoverageWriter:
    """One bit per comparable field per physical slot on every native update."""

    def __init__(self, path, reference, bios_sha256, plan_sha256):
        self.path = path
        self.header = identity(reference, bios_sha256, plan_sha256)
        self.index = 0
        self._pending = bytearray()
        self._previous_masks = None
        self._previous_raw = None
        self._previous_immutable = None

    def __enter__(self):
        self.stream = gzip.open(self.path, "wb", compresslevel=1)
        self.stream.write(json.dumps(self.header, separators=(",", ":"), sort_keys=True).encode("ascii") + b"\n")
        return self

    def write(self, index, masks):
        if index != self.index:
            raise ValueError(f"coverage: expected update {self.index}, received {index}")
        # A summary can retain the same immutable tuple on an unchanged
        # update. Never skip packing based on equality of different objects:
        # struct.pack also checks every value's type and range.
        if type(masks) is tuple and masks is self._previous_masks:
            if self._previous_immutable is None:
                # Validate immutability lazily, only on the first repeated
                # object. A mutable __index__ value must be packed again.
                self._previous_immutable = all(type(value) is int for value in masks)
            raw = self._previous_raw if self._previous_immutable else ROW.pack(*masks)
        else:
            raw = ROW.pack(*masks)
            self._previous_masks = masks if type(masks) is tuple else None
            self._previous_raw = raw
            self._previous_immutable = None
        self._pending.extend(raw)
        if len(self._pending) >= 64 * 1024:
            self.stream.write(self._pending)
            self._pending.clear()
        self.index += 1

    def __exit__(self, *_):
        try:
            if self._pending:
                self.stream.write(self._pending)
        finally:
            self.stream.close()


def read_header(stream):
    header = json.loads(stream.readline(8192))
    if (not isinstance(header, dict) or header.get("schema") != 1 or header.get("fields") != list(COVERAGE_FIELDS)
            or header.get("addresses") != list(ADDRESSES)):
        raise ValueError("coverage schema or physical slot order mismatch")
    return header


def check_masks(candidate_path, baseline_path=None, *, reference, bios_sha256, plan_sha256):
    expected = identity(reference, bios_sha256, plan_sha256)
    count = reference["updates"]
    with gzip.open(candidate_path, "rb") as candidate:
        if read_header(candidate) != expected:
            raise ValueError("candidate coverage identity mismatch")
        if baseline_path is None:
            return check_rows(candidate, count)
        else:
            with gzip.open(baseline_path, "rb") as baseline:
                if read_header(baseline) != expected:
                    raise ValueError("baseline coverage identity mismatch")
                return check_rows(candidate, count, baseline)


def check_rows(candidate, count, baseline=None):
    known = occupancy = 0
    # equal consecutive raw masks have the same valid bit counts, while the
    # baseline and update-count checks still run for every row.
    previous_raw = None
    # Read bounded 64 KiB blocks rather than invoking gzip.read for each row.
    for first in range(0, count, 256):
        rows = min(count - first, 256)
        block = candidate.read(rows * ROW.size)
        required_block = baseline.read(rows * ROW.size) if baseline is not None else None
        for offset in range(0, rows * ROW.size, ROW.size):
            update = first + offset // ROW.size
            raw = block[offset:offset + ROW.size]
            if len(raw) != ROW.size:
                raise ValueError(f"candidate coverage truncated at update {update}")
            if raw != previous_raw:
                actual = ROW.unpack(raw)
                if any(mask & ~COVERAGE_ALL or mask and not mask & 1 for mask in actual):
                    raise ValueError(f"invalid candidate coverage bits at update {update}")
                row_known = sum(mask.bit_count() for mask in actual)
                row_occupancy = sum(mask & 1 for mask in actual)
                previous_raw = raw
            known += row_known
            occupancy += row_occupancy
            if baseline is None:
                continue
            required_raw = required_block[offset:offset + ROW.size]
            if len(required_raw) != ROW.size:
                raise ValueError(f"baseline coverage truncated at update {update}")
            if required_raw == raw:
                continue
            for address, expected, observed in zip(ADDRESSES, ROW.unpack(required_raw), actual):
                lost = expected & ~observed
                if lost:
                    fields = [name for index, name in enumerate(COVERAGE_FIELDS) if lost & (1 << index)]
                    raise ValueError(f"coverage regression at update {update}, slot 0x{address:04X}: {', '.join(fields)}")
    if candidate.read(1) or baseline is not None and baseline.read(1):
        raise ValueError("coverage contains trailing updates")
    if not known:
        raise ValueError("coverage contains no comparable slot fields")
    return occupancy, known - occupancy
